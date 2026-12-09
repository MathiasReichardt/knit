using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using Knit.WebApi;
using Knit.WebApi.Contracts;

namespace Knit.Cli.Tests;

/// <summary>
/// An item with a hand-written value knit can't parse is read-only in the web
/// UI: the DTO names the problem, so the SPA can say so before an edit fails.
/// </summary>
[Collection(nameof(CliCollection))]
public class WebApiFieldProblemsTests
{
    [Fact]
    public async Task The_item_dto_names_the_problem_and_a_patch_is_refused()
    {
        using var root = new TempKnitRoot();
        Assert.Equal(0, root.Run("init", "--handle", "a", "--display", "A", "--non-interactive").ExitCode);
        var add = root.Run("add", "task", "x", "--json");
        var id = JsonDocument.Parse(add.Stdout).RootElement.GetProperty("id").GetString()!;
        var file = ItemFixtures.FirstItemFile(root);
        File.WriteAllText(file, File.ReadAllText(file).Replace("\nstate:", "\npriority: urgent\nstate:"));
        var before = File.ReadAllBytes(file);

        var port = GetFreePort();
        var app = WebApiBuilder.Build([], new WebApiOptions
        {
            RootPath = root.Path,
            Port = port,
            OpenBrowser = false,
            EnableStaticFiles = false,
            EnableWatch = false,
        });
        await app.StartAsync();
        try
        {
            using var http = TestApi.Client(port);
            var opts = new JsonSerializerOptions(JsonSerializerDefaults.Web);

            var get = await http.GetAsync($"/api/items/{id}");
            var dto = await get.Content.ReadFromJsonAsync<ItemDto>(opts);
            Assert.Contains(dto!.FieldProblems!, p => p.StartsWith("priority: 'urgent'", StringComparison.Ordinal));

            var patch = new HttpRequestMessage(HttpMethod.Patch, $"/api/items/{id}")
            {
                Content = JsonContent.Create(new { title = "y" }),
            };
            patch.Headers.TryAddWithoutValidation("If-Match", get.Headers.ETag!.Tag);
            var refused = await http.SendAsync(patch);
            Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
            Assert.Equal(before, File.ReadAllBytes(file));
        }
        finally
        {
            await app.StopAsync();
            await app.DisposeAsync();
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
}
