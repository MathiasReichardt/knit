using Knit.Core.IO;

namespace Knit.Core.Tests;

/// <summary>A rewrite keeps what the file was: its Unix mode, and a link outside <c>.knit/</c> stays a link.</summary>
public class AtomicFileModeTests : IDisposable
{
    private readonly string _dir = Directory.CreateDirectory(
        Path.Combine(Path.GetTempPath(), "knit-atomic-mode-" + Guid.NewGuid().ToString("N"))).FullName;

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private const UnixFileMode GroupWritable = Private | UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.OtherRead;

    [Theory]
    [InlineData(Private)]
    [InlineData(GroupWritable)]
    public void A_rewrite_keeps_the_mode(UnixFileMode mode)
    {
        if (OperatingSystem.IsWindows()) return;
        var file = Path.Combine(_dir, "config.json");
        File.WriteAllText(file, "{}");
        File.SetUnixFileMode(file, mode);

        AtomicFile.WriteAllText(file, "{ }");

        Assert.Equal(mode, File.GetUnixFileMode(file));
        Assert.Equal("{ }", File.ReadAllText(file));
    }

    [Fact]
    public void A_file_created_with_a_mode_has_it()
    {
        if (OperatingSystem.IsWindows()) return;
        var file = Path.Combine(_dir, "key");

        AtomicFile.CreateText(file, "secret", Private);

        Assert.Equal(Private, File.GetUnixFileMode(file));
    }

    [Fact]
    public void A_rewrite_through_a_link_outside_knit_writes_the_target_and_keeps_the_link()
    {
        if (OperatingSystem.IsWindows()) return;
        var target = Path.Combine(Directory.CreateDirectory(Path.Combine(_dir, "dotfiles")).FullName, "config.json");
        File.WriteAllText(target, "{}");
        var link = Path.Combine(Directory.CreateDirectory(Path.Combine(_dir, "home")).FullName, "config.json");
        File.CreateSymbolicLink(link, target);

        AtomicFile.WriteAllText(link, "{ \"a\": 1 }");

        Assert.NotNull(new FileInfo(link).LinkTarget);
        Assert.Equal("{ \"a\": 1 }", File.ReadAllText(target));
        Assert.Equal([link], Directory.GetFiles(Path.GetDirectoryName(link)!));
    }

    [Fact]
    public void A_link_inside_knit_is_still_refused()
    {
        if (OperatingSystem.IsWindows()) return;
        var target = Path.Combine(_dir, "outside.md");
        File.WriteAllText(target, "x");
        var link = Path.Combine(Directory.CreateDirectory(Path.Combine(_dir, ".knit", "items")).FullName, "abcd2345-x.md");
        File.CreateSymbolicLink(link, target);

        Assert.Throws<SymlinkRefusedException>(() => AtomicFile.WriteAllText(link, "y"));
        Assert.Equal("x", File.ReadAllText(target));
    }
}
