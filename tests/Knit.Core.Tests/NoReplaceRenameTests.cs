using Knit.Core.IO;

namespace Knit.Core.Tests;

/// <summary>
/// The racing-writer tests pass by luck on a fallback; these prove Linux and
/// macOS take the one-syscall rename.
/// </summary>
public class NoReplaceRenameTests : IDisposable
{
    private readonly string _dir = Directory.CreateDirectory(
        Path.Combine(Path.GetTempPath(), "knit-noreplace-" + Guid.NewGuid().ToString("N"))).FullName;

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public void Unix_renames_without_replacing()
    {
        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS()) return;
        var a = Path.Combine(_dir, "a");
        var b = Path.Combine(_dir, "b");
        var c = Path.Combine(_dir, "c");
        File.WriteAllText(a, "a");
        File.WriteAllText(b, "b");

        Assert.Equal(NoReplaceRename.Outcome.Exists, NoReplaceRename.TryMove(a, b));
        Assert.Equal("b", File.ReadAllText(b));
        Assert.Equal(NoReplaceRename.Outcome.Moved, NoReplaceRename.TryMove(a, c));
        Assert.Equal("a", File.ReadAllText(c));
        Assert.False(File.Exists(a));
    }

    [Fact]
    public void Unix_moves_a_folder_without_replacing()
    {
        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS()) return;
        var a = Directory.CreateDirectory(Path.Combine(_dir, "a")).FullName;
        var b = Directory.CreateDirectory(Path.Combine(_dir, "b")).FullName;

        Assert.Equal(NoReplaceRename.Outcome.Exists, NoReplaceRename.TryMove(a, b));
        Assert.True(Directory.Exists(a));
    }

    [Fact]
    public void Windows_falls_back_to_its_own_atomic_move()
    {
        if (!OperatingSystem.IsWindows()) return;
        Assert.Equal(NoReplaceRename.Outcome.Fallback,
            NoReplaceRename.TryMove(Path.Combine(_dir, "a"), Path.Combine(_dir, "b")));
    }
}
