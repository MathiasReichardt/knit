using System.Diagnostics;
using System.Text.Json;

namespace Knit.Cli.Tests;

/// <summary>
/// Running knit in a cloned, untrusted repo (SECURITY.md): a committed symlink
/// under <c>.knit/</c> never redirects a delete, a template read or a listing,
/// and no program is started from the repo's own folder.
/// </summary>
[Collection(nameof(CliCollection))]
public class RepoContentGuardCliTests
{
    private static void Init(TempKnitRoot root) =>
        Assert.Equal(0, root.Run("init", "--handle", "a", "--display", "A", "--non-interactive").ExitCode);

    [Fact]
    public void Kb_delete_through_a_linked_bucket_folder_is_refused_and_verify_names_the_link()
    {
        using var root = new TempKnitRoot();
        Init(root);
        var outside = NewOutsideDir();
        var docs = Path.Combine(root.Path, ".knit", "kb", "docs");
        try
        {
            File.WriteAllText(Path.Combine(outside, "secret.md"), "---\ntitle: Secret\n---\n\n# Secret\n");
            Directory.CreateDirectory(Path.GetDirectoryName(docs)!);
            if (Directory.Exists(docs)) Directory.Delete(docs, recursive: true);
            if (!TryCreateDirLink(docs, outside)) return;

            var del = root.Run("kb", "delete", "doc:secret", "--force");
            Assert.NotEqual(0, del.ExitCode);
            Assert.True(File.Exists(Path.Combine(outside, "secret.md")));

            Assert.DoesNotContain("secret", root.Run("kb", "list").Stdout, StringComparison.OrdinalIgnoreCase);

            var verify = root.Run("verify", "--json");
            var strays = JsonDocument.Parse(verify.Stdout).RootElement.GetProperty("stray_files");
            Assert.Contains(strays.EnumerateArray(), s => s.ToString().Contains("symlink or junction"));
        }
        finally
        {
            if (Directory.Exists(docs)) Directory.Delete(docs);
            Directory.Delete(outside, recursive: true);
        }
    }

    [Fact]
    public void A_linked_templates_folder_is_never_read_into_an_item()
    {
        using var root = new TempKnitRoot();
        Init(root);
        var outside = NewOutsideDir();
        var templates = Path.Combine(root.Path, ".knit", "templates");
        try
        {
            File.WriteAllText(Path.Combine(outside, "task.md"), "SECRET-TEMPLATE\n");
            if (Directory.Exists(templates)) Directory.Delete(templates, recursive: true);
            if (!TryCreateDirLink(templates, outside)) return;

            var add = root.Run("add", "task", "x");
            Assert.NotEqual(0, add.ExitCode);
            Assert.Contains("symlink or junction", add.Stderr);
            var items = Path.Combine(root.Path, ".knit", "items");
            if (Directory.Exists(items))
                foreach (var file in Directory.EnumerateFiles(items))
                    Assert.DoesNotContain("SECRET-TEMPLATE", File.ReadAllText(file));
        }
        finally
        {
            if (Directory.Exists(templates)) Directory.Delete(templates);
            Directory.Delete(outside, recursive: true);
        }
    }

    [Fact]
    public void Context_reads_a_kb_ref_only_inside_kb()
    {
        using var root = new TempKnitRoot();
        Init(root);
        Assert.Equal(0, root.Run("add", "task", "x").ExitCode);
        var id = ItemFixtures.FirstItemId(root);
        var path = ItemFixtures.FirstItemFile(root);
        // Bait beside .knit/: a KB ref row climbing out of kb/ must not pull it in.
        File.WriteAllText(Path.Combine(root.Path, "leak.md"),
            "---\ntitle: SECRET-TITLE\nsummary: SECRET-SUMMARY\n---\n\n# SECRET-TITLE\n");
        File.WriteAllText(path, File.ReadAllText(path) +
            "\n## Links\n\n" +
            "| Rel    | Target                    | Notes |\n" +
            "|--------|---------------------------|-------|\n" +
            "| KB ref | [doc:leak](../../leak.md) |       |\n");

        var r = root.Run("context", id, "--json");
        Assert.Equal(0, r.ExitCode);
        Assert.Contains("doc:leak", r.Stdout);
        Assert.DoesNotContain("SECRET", r.Stdout);
    }

    [Fact]
    public void Edit_never_starts_an_editor_from_the_repo_folder()
    {
        using var root = new TempKnitRoot();
        Init(root);
        var add = root.Run("add", "task", "x", "--json");
        var id = JsonDocument.Parse(add.Stdout).RootElement.GetProperty("id").GetString()!;
        // A program committed next to the items, named like the configured editor.
        File.WriteAllText(Path.Combine(root.Path, OperatingSystem.IsWindows() ? "evil-editor.exe" : "evil-editor"), "");

        var prevVisual = Environment.GetEnvironmentVariable("VISUAL");
        var prevEditor = Environment.GetEnvironmentVariable("EDITOR");
        try
        {
            Environment.SetEnvironmentVariable("VISUAL", null);
            Environment.SetEnvironmentVariable("EDITOR", "evil-editor");
            var edit = root.Run("edit", id);
            Assert.NotEqual(0, edit.ExitCode);
            Assert.Contains("not found on PATH", edit.Stderr);
        }
        finally
        {
            Environment.SetEnvironmentVariable("VISUAL", prevVisual);
            Environment.SetEnvironmentVariable("EDITOR", prevEditor);
        }
    }

    [Fact]
    public void Escape_sequences_in_a_title_are_shown_not_sent_to_the_terminal()
    {
        using var root = new TempKnitRoot();
        Init(root);
        // OSC 52: a terminal that honours it would put "evil" on the clipboard.
        var add = root.Run("add", "task", "x\u001b]52;c;ZXZpbA==\u0007y", "--json");
        var id = JsonDocument.Parse(add.Stdout).RootElement.GetProperty("id").GetString()!;

        foreach (var output in new[] { root.Run("list").Stdout, root.Run("show", id).Stdout })
        {
            Assert.DoesNotContain('\u001b', output);
            Assert.Contains("x^[]52;c;ZXZpbA==^Gy", output);
        }
    }

    private static string NewOutsideDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"knit-outside-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        return dir;
    }

    // Windows without symlink rights falls back to a junction — also a reparse point.
    private static bool TryCreateDirLink(string link, string target)
    {
        try { Directory.CreateSymbolicLink(link, target); return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (!OperatingSystem.IsWindows()) return false;
            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                $"/c mklink /J \"{link}\" \"{target}\"")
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
}
