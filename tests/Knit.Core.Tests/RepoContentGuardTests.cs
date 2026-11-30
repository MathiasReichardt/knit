using System.Diagnostics;
using Knit.Core.Config;
using Knit.Core.IO;
using Knit.Core.Paths;

namespace Knit.Core.Tests;

/// <summary>
/// Repo content is untrusted (SECURITY.md): a committed symlink under
/// <c>.knit/</c> must not redirect a read, write or listing, and a network path
/// from repo content must not be probed.
/// </summary>
public class RepoContentGuardTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "knit-guard-" + Guid.NewGuid().ToString("N"));
    private readonly string _outside = Path.Combine(Path.GetTempPath(), "knit-outside-" + Guid.NewGuid().ToString("N"));
    private string KnitDir => Path.Combine(_root, ".knit");

    public RepoContentGuardTests()
    {
        Directory.CreateDirectory(KnitDir);
        Directory.CreateDirectory(_outside);
        File.WriteAllText(Path.Combine(_outside, "secret.md"), "secret\n");
        Directory.CreateDirectory(Path.Combine(_outside, "nested"));
        File.WriteAllText(Path.Combine(_outside, "nested", "deep.md"), "deep\n");
    }

    public void Dispose()
    {
        // Remove the link first so a recursive delete can't reach the outside dir.
        foreach (var link in new[] { Path.Combine(KnitDir, "kb"), Path.Combine(KnitDir, "kb", "docs", "linked") })
            try { if (Directory.Exists(link)) Directory.Delete(link); } catch { /* not a link */ }
        try { Directory.Delete(_root, recursive: true); } catch { /* best-effort cleanup */ }
        try { Directory.Delete(_outside, recursive: true); } catch { /* best-effort cleanup */ }
    }

    [Theory]
    [InlineData(@"\\host\share\x.md", true)]
    [InlineData("//host/share/x.md", true)]
    [InlineData(@"\\?\C:\x.md", true)]
    [InlineData(@"\\.\pipe\x", true)]
    [InlineData(@"C:\x.md", false)]
    [InlineData("/etc/x", false)]
    [InlineData("rel/x.md", false)]
    public void Network_paths_are_recognised_on_windows(string path, bool onWindows)
    {
        Assert.Equal(OperatingSystem.IsWindows() && onWindows, NetworkPath.Is(path));
    }

    [Fact]
    public void Committed_network_mount_is_dropped_and_reported_unresolved()
    {
        if (!OperatingSystem.IsWindows()) return;
        File.WriteAllText(Path.Combine(KnitDir, ConfigLoader.FileName),
            """{ "mounts": { "share": "\\\\attacker\\s", "docs": "../docs" } }""");
        var mounts = ConfigLoader.Load(KnitDir).Mounts!;
        Assert.False(mounts.ContainsKey("share"));
        Assert.True(mounts.ContainsKey("docs"));
        Assert.False(MountResolver.Describe(_root, "share", @"\\attacker\s", MountSource.Repo).Resolves);
    }

    // A multi-GB .md, or a link to /dev/zero outside .knit/, would otherwise be read whole.
    [Fact]
    public void A_file_past_the_read_cap_is_refused_not_loaded()
    {
        var path = Path.Combine(_outside, "huge.md");
        File.WriteAllBytes(path, new byte[AtomicFile.MaxReadBytes + 1]);
        Assert.Throws<FileTooLargeException>(() => AtomicFile.ReadAllBytes(path));
    }

    // Windows PowerShell 5.1's `>` writes UTF-16; read as UTF-8 it became an
    // item with no id instead of a file named with its problem.
    [Theory]
    [InlineData(new byte[] { 0xFF, 0xFE })]
    [InlineData(new byte[] { 0xFE, 0xFF })]
    public void A_utf16_file_is_refused_with_how_to_fix_it(byte[] bom)
    {
        var path = Path.Combine(_outside, "utf16.md");
        File.WriteAllBytes(path, [.. bom, .. System.Text.Encoding.Unicode.GetBytes("---\nid: x\n---\n")]);
        var ex = Assert.Throws<NotUtf8FileException>(() => AtomicFile.ReadAllText(path));
        Assert.Contains("UTF-8", ex.Message);
        Assert.Contains(path, ex.Message);
    }

    // Decoded leniently, a Windows-1252 "é" became U+FFFD and the next write
    // persisted it — irreversible and unflagged.
    [Fact]
    public void A_file_in_a_legacy_code_page_is_refused_naming_the_line()
    {
        var path = Path.Combine(_outside, "cp1252.md");
        File.WriteAllBytes(path, [.. "---\nid: x\n---\n"u8, .. "caf"u8, 0xE9, .. "\n"u8]);
        var ex = Assert.Throws<NotUtf8FileException>(() => AtomicFile.ReadAllText(path));
        Assert.Contains("line 4", ex.Message);
        Assert.Contains(path, ex.Message);
    }

    // An SVG may declare another encoding and is never written back: no reason to refuse it.
    [Fact]
    public void A_read_only_file_in_a_legacy_code_page_or_utf16_still_reads()
    {
        var latin1 = Path.Combine(_outside, "latin1.svg");
        File.WriteAllBytes(latin1, [.. "<svg>caf"u8, 0xE9, .. "</svg>"u8]);
        Assert.StartsWith("<svg>caf", AtomicFile.ReadAllTextLenient(latin1));

        var utf16 = Path.Combine(_outside, "utf16.svg");
        File.WriteAllBytes(utf16, [0xFF, 0xFE, .. System.Text.Encoding.Unicode.GetBytes("<svg/>")]);
        Assert.Equal("<svg/>", AtomicFile.ReadAllTextLenient(utf16));
    }

    [Fact]
    public void Valid_utf8_with_a_bom_still_reads()
    {
        var path = Path.Combine(_outside, "bom.md");
        File.WriteAllBytes(path, [0xEF, 0xBB, 0xBF, .. "café"u8]);
        Assert.Equal("café", AtomicFile.ReadAllText(path));
    }

    [Fact]
    public void Linked_knit_subfolder_is_found_and_refused()
    {
        var kb = Path.Combine(KnitDir, "kb");
        if (!TryCreateDirLink(kb, _outside)) return;
        var through = Path.Combine(kb, "secret.md");

        Assert.Equal(kb, PathContainment.SymlinkInKnitTree(through));
        Assert.True(PathContainment.HasSymlinkBelow(kb, through));
        Assert.Throws<SymlinkRefusedException>(() => AtomicFile.ReadAllText(through));
        Assert.Throws<SymlinkRefusedException>(() => AtomicFile.WriteAllText(Path.Combine(kb, "new.md"), "x"));
        Assert.False(File.Exists(Path.Combine(_outside, "new.md")));
        Assert.Empty(KnitDirectory.EnumerateFiles(kb, "*.md", recursive: true));
    }

    [Fact]
    public void Linked_folder_inside_a_listing_is_left_out()
    {
        var docs = Path.Combine(KnitDir, "kb", "docs");
        Directory.CreateDirectory(docs);
        File.WriteAllText(Path.Combine(docs, "real.md"), "real\n");
        if (!TryCreateDirLink(Path.Combine(docs, "linked"), _outside)) return;

        var listed = KnitDirectory.EnumerateFiles(Path.Combine(KnitDir, "kb"), "*.md", recursive: true)
            .Select(Path.GetFileName).ToList();
        Assert.Equal(["real.md"], listed);
    }

    [Fact]
    public void An_upper_case_md_extension_is_listed_on_every_os()
    {
        File.WriteAllText(Path.Combine(KnitDir, "notes.MD"), "x\n");
        Assert.Equal(["notes.MD"], KnitDirectory.EnumerateFiles(KnitDir, "*.md").Select(Path.GetFileName));
    }

    [Fact]
    public void Links_above_the_knit_folder_are_not_judged()
    {
        var linkedRepo = Path.Combine(_outside, "repo-link");
        if (!TryCreateDirLink(linkedRepo, _root)) return;
        try
        {
            var file = Path.Combine(linkedRepo, ".knit", "x.md");
            Assert.Null(PathContainment.SymlinkInKnitTree(file));
            AtomicFile.WriteAllText(file, "ok\n");
            Assert.Equal("ok\n", AtomicFile.ReadAllText(file));
        }
        finally { Directory.Delete(linkedRepo); }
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
