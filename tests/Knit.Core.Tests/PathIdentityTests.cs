using Knit.Core.Paths;

namespace Knit.Core.Tests;

public class PathIdentityTests : IDisposable
{
    private readonly string _dir = Directory.CreateDirectory(
        Path.Combine(Path.GetTempPath(), "knit-pid-" + Guid.NewGuid().ToString("N"))).FullName;

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best-effort cleanup */ }
    }

    [Fact]
    public void A_symlink_and_its_target_are_the_same_place()
    {
        var real = Directory.CreateDirectory(Path.Combine(_dir, "real")).FullName;
        var link = Path.Combine(_dir, "link");
        if (!TryCreateDirSymlink(link, real)) return;

        Assert.True(PathIdentity.Same(link, real));
        Assert.True(PathIdentity.Same(Path.Combine(link, "missing"), Path.Combine(real, "missing")));
        // The temp dir itself may sit under a link (macOS /var → /private/var).
        Assert.Equal(PathIdentity.Canonical(real), PathIdentity.Canonical(link));
    }

    [Fact]
    public void A_symlinked_parent_is_followed()
    {
        var real = Directory.CreateDirectory(Path.Combine(_dir, "real", "repo")).FullName;
        var link = Path.Combine(_dir, "src");
        if (!TryCreateDirSymlink(link, Path.Combine(_dir, "real"))) return;

        Assert.True(PathIdentity.Same(Path.Combine(link, "repo"), real));
    }

    [Fact]
    public void Case_decides_by_what_the_volume_holds()
    {
        var upper = Directory.CreateDirectory(Path.Combine(_dir, "Repo")).FullName;
        var lower = Path.Combine(_dir, "repo");

        if (Directory.Exists(lower))
        {
            Assert.True(PathIdentity.Same(lower, upper));
            Assert.Equal(PathIdentity.Canonical(upper), PathIdentity.Canonical(lower));
            Assert.EndsWith("Repo", PathIdentity.Canonical(lower).Path, StringComparison.Ordinal);
        }
        else
        {
            Directory.CreateDirectory(lower);
            Assert.False(PathIdentity.Same(lower, upper));
        }
    }

    [Fact]
    public void Only_the_on_disk_spelling_exists_as_spelled()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "Docs", "sub"));
        File.WriteAllText(Path.Combine(_dir, "Docs", "API.md"), "x");
        var from = Path.Combine(_dir, "Docs", "sub");

        Assert.True(PathIdentity.ExistsAsSpelled(from, "../API.md"));
        Assert.True(PathIdentity.ExistsAsSpelled(_dir, "./Docs/"));
        Assert.False(PathIdentity.ExistsAsSpelled(from, "../api.md"));
        Assert.False(PathIdentity.ExistsAsSpelled(_dir, "docs/API.md"));
        Assert.False(PathIdentity.ExistsAsSpelled(_dir, "Docs/gone.md"));
    }

    [Fact]
    public void On_disk_respells_what_a_folding_volume_matched()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "Docs"));
        File.WriteAllText(Path.Combine(_dir, "Docs", "API.md"), "x");

        Assert.Equal("Docs/API.md", PathIdentity.OnDisk(_dir, "Docs/API.md"));
        if (File.Exists(Path.Combine(_dir, "docs", "api.md")))
            Assert.Equal("Docs/API.md", PathIdentity.OnDisk(_dir, "docs/api.md"));
        else
            Assert.Null(PathIdentity.OnDisk(_dir, "docs/api.md"));
    }

    [Fact]
    public void Folded_finds_the_on_disk_spelling_on_every_os()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "Docs", "sub"));
        File.WriteAllText(Path.Combine(_dir, "Docs", "API.md"), "x");

        Assert.Equal("Docs/API.md", PathIdentity.Folded(_dir, "docs/api.md"));
        Assert.Equal("../API.md", PathIdentity.Folded(Path.Combine(_dir, "Docs", "sub"), "../Api.md"));
        Assert.Null(PathIdentity.Folded(_dir, "docs/gone.md"));
    }

    [Fact]
    public void Folded_prefers_the_exact_name_and_refuses_two_folded_ones()
    {
        if (!OperatingSystem.IsLinux()) return;
        File.WriteAllText(Path.Combine(_dir, "Api.md"), "x");
        File.WriteAllText(Path.Combine(_dir, "API.md"), "x");

        Assert.Equal("API.md", PathIdentity.Folded(_dir, "API.md"));
        Assert.Null(PathIdentity.Folded(_dir, "api.md"));
    }

    [Fact]
    public void Distinct_places_differ() =>
        Assert.False(PathIdentity.Same(
            Directory.CreateDirectory(Path.Combine(_dir, "a")).FullName,
            Directory.CreateDirectory(Path.Combine(_dir, "b")).FullName));

    private static bool TryCreateDirSymlink(string link, string target)
    {
        try { Directory.CreateSymbolicLink(link, target); return true; }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }
}
