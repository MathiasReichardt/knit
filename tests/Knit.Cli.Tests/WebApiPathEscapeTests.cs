using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using Knit.Core.Config;
using Knit.WebApi;
using Knit.WebApi.Contracts;
using Xunit;

namespace Knit.Cli.Tests;

/// <summary>
/// Every endpoint that builds a path from a route or body value stays inside
/// the Knit root (SECURITY.md). <c>%5C</c> decodes to <c>\</c>, a separator on
/// Windows only — the API refuses it on every OS.
/// </summary>
public class WebApiPathEscapeTests
{
    [Fact]
    public async Task Route_values_cannot_leave_the_repo()
    {
        var root = CreateRepo();
        try
        {
            await using var app = await Start(root);
            using var http = TestApi.Client(app.Port);

            // Bait outside .knit/ that an unchecked `..\` would read on Windows.
            File.WriteAllText(Path.Combine(root, "leak-design.md"), "# leak\n");
            File.WriteAllText(Path.Combine(root, "leak.md"), "# leak\n");

            string[] urls =
            [
                "/api/designs/..%5C..%5Cleak",
                "/api/designs/C:%5Cleak",
                "/api/kb/entry/doc/..%5C..%5C..%5Cleak",
                "/api/kb/entry/doc/C:%5Cleak",
                "/api/projects/acme/milestones/..%5C..%5C..%5Cleak",
            ];
            foreach (var url in urls)
                Assert.Equal(HttpStatusCode.BadRequest, (await http.GetAsync(url)).StatusCode);

            using var patch = new HttpRequestMessage(HttpMethod.Patch, "/api/designs/..%5C..%5Cleak")
            {
                Content = JsonContent.Create(new { body = "# owned\n" }),
            };
            patch.Headers.Add("If-Match", "*");
            Assert.Equal(HttpStatusCode.BadRequest, (await http.SendAsync(patch)).StatusCode);
            Assert.Equal("# leak\n", File.ReadAllText(Path.Combine(root, "leak-design.md")));
        }
        finally { TryDelete(root); }
    }

    [Fact]
    public async Task Body_values_cannot_leave_the_repo()
    {
        var root = CreateRepo();
        var outside = Path.Combine(Path.GetTempPath(), $"knit-outside-{Guid.NewGuid():N}");
        try
        {
            await using var app = await Start(root);
            using var http = TestApi.Client(app.Port);

            foreach (var cycle in new[] { "../../../escaped", @"..\..\..\escaped", outside })
            {
                var res = await PostJson(http, "/api/designs/storage/archive", new DesignArchiveRequestDto(cycle));
                Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
            }
            Assert.True(File.Exists(Path.Combine(root, ".knit", "designs", "storage-design.md")));
            Assert.False(File.Exists(Path.Combine(root, "escaped-design.md")));
            Assert.False(Directory.Exists(outside));

            var create = await PostJson(http, "/api/designs", new DesignCreateRequestDto("../../escaped", null));
            Assert.Equal(HttpStatusCode.BadRequest, create.StatusCode);
            Assert.False(File.Exists(Path.Combine(root, "escaped-design.md")));

            var rename = await PostJson(http, "/api/kb/rename", new KbRenameRequestDto("doc:../../../leak", "x"));
            Assert.Equal(HttpStatusCode.BadRequest, rename.StatusCode);

            // Relink rewrites the file it is given: only one under .knit/.
            var bait = Path.Combine(root, "leak.md");
            File.WriteAllText(bait, "[x](gone/manual.md)\n");
            foreach (var source in new[] { "leak.md", ".knit/../leak.md", bait })
            {
                var res = await PostJson(http, "/api/doctor/relink", new RelinkRequestDto(source, "gone/manual.md"));
                Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
            }
            Assert.Equal("[x](gone/manual.md)\n", File.ReadAllText(bait));
        }
        finally
        {
            TryDelete(root);
            TryDelete(outside);
        }
    }

    [Fact]
    public async Task Kb_entry_behind_a_symlink_is_refused()
    {
        var root = CreateRepo();
        var outside = Path.Combine(Path.GetTempPath(), $"knit-outside-{Guid.NewGuid():N}");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "secret.md"), "# secret\n");
        try
        {
            var docs = Path.Combine(root, ".knit", "kb", "docs");
            Directory.CreateDirectory(docs);
            if (!TryCreateDirLink(Path.Combine(docs, "linked"), outside)) return;

            await using var app = await Start(root);
            using var http = TestApi.Client(app.Port);
            var res = await http.GetAsync("/api/kb/entry/doc/linked/secret");
            Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        }
        finally
        {
            TryDelete(root);
            TryDelete(outside);
        }
    }

    // Buffered, so the request carries a Content-Length like the SPA's fetch.
    private static async Task<HttpResponseMessage> PostJson<T>(HttpClient http, string url, T body)
    {
        var content = JsonContent.Create(body);
        await content.LoadIntoBufferAsync();
        return await http.PostAsync(url, content);
    }

    private sealed class Host(Microsoft.AspNetCore.Builder.WebApplication app, int port) : IAsyncDisposable
    {
        public int Port => port;
        public async ValueTask DisposeAsync()
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }

    private static async Task<Host> Start(string root)
    {
        var port = GetFreePort();
        var app = WebApiBuilder.Build([], new WebApiOptions
        {
            RootPath = root,
            Port = port,
            OpenBrowser = false,
            EnableStaticFiles = false,
            EnableWatch = false,
            EnableSearch = false,
        });
        await app.StartAsync();
        return new Host(app, port);
    }

    private static string CreateRepo()
    {
        var root = Path.Combine(Path.GetTempPath(), $"knit-escape-{Guid.NewGuid():N}");
        var knitDir = Path.Combine(root, ".knit");
        Directory.CreateDirectory(Path.Combine(knitDir, "items"));
        ConfigLoader.Save(knitDir, new KnitConfig { Handle = "alice", Display = "Alice" });
        var designs = Path.Combine(knitDir, "designs");
        Directory.CreateDirectory(designs);
        File.WriteAllText(Path.Combine(designs, "storage-design.md"),
            "---\ntitle: Storage layer\nslug: storage\n---\n\n# Storage layer\n");
        return root;
    }

    // Windows without symlink rights falls back to a junction — also a reparse point.
    private static bool TryCreateDirLink(string link, string target)
    {
        try { Directory.CreateSymbolicLink(link, target); return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (!OperatingSystem.IsWindows()) return false;
            var psi = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            using var p = Process.Start(psi)!;
            p.WaitForExit();
            return p.ExitCode == 0 && Directory.Exists(link);
        }
    }

    private static int GetFreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var p = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return p;
    }

    private static void TryDelete(string path)
    {
        try { Directory.Delete(path, recursive: true); } catch { }
    }
}
