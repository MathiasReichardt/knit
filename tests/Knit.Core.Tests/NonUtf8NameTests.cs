using System.Diagnostics;
using Knit.Core.Frontmatter;
using Knit.Data;

namespace Knit.Core.Tests;

/// <summary>
/// Linux allows any bytes in a name; .NET lists one that isn't UTF-8 with
/// U+FFFD, a name that opens nothing. Verify names it instead of failing.
/// </summary>
public class NonUtf8NameTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "knit-nonutf8-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    // .NET can't spell the name, so the shell makes it.
    private static void Sh(string script, string dir)
    {
        Directory.CreateDirectory(dir);
        var psi = new ProcessStartInfo("sh") { ArgumentList = { "-c", script, "sh", dir } };
        using var p = Process.Start(psi)!;
        p.WaitForExit();
        Assert.Equal(0, p.ExitCode);
    }

    private static void Touch(string dir, string prefix, string suffix) =>
        Sh($"printf 'x' > \"$1/{prefix}$(printf '\\377'){suffix}\"", dir);

    [Fact]
    public void Verify_names_a_file_whose_name_is_not_utf8()
    {
        if (!OperatingSystem.IsLinux()) return;
        var knit = Path.Combine(_root, ".knit");
        Touch(Path.Combine(knit, "items"), "bad", ".md");
        Touch(Path.Combine(knit, "kb", "docs"), "bad", ".md");
        Touch(Path.Combine(knit, "designs"), "bad", "-design.md");
        Sh("d=\"$1/bad$(printf '\\377')\"; mkdir \"$d\" && printf 'x' > \"$d/inner.md\"", Path.Combine(knit, "kb", "docs"));
        var yaml = new SimpleFrontmatterSerializer();
        var store = new ItemStore(_root, yaml);

        var invalid = RepoVerifier.ScanItemFiles(_root, yaml);
        var stray = RepoVerifier.ScanStrayFiles(_root);
        RepoVerifier.ScanLooseFiles(store, _root);
        RepoVerifier.Scan(store, _root);
        RepoVerifier.ScanTitles(store, _root, yaml);
        RepoVerifier.ScanDuplicateKbIds(_root, yaml);
        RepoVerifier.ScanIdentityDrift(_root, yaml);
        RepoVerifier.ScanProse(store, _root, null);
        RepoVerifier.ScanSourcePaths(_root, null, yaml);
        Assert.Empty(store.AllItems());

        var reasons = invalid.Select(f => (f.SourcePath, f.Reason)).Concat(stray.Select(f => (f.SourcePath, f.Reason)))
            .Where(f => f.Reason.Contains("not valid UTF-8"))
            .Select(f => Path.GetRelativePath(knit, f.SourcePath).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)
            .ToList();
        Assert.Equal(["designs/bad\uFFFD-design.md", "items/bad\uFFFD.md", "kb/docs/bad\uFFFD", "kb/docs/bad\uFFFD.md"], reasons);
    }
}
