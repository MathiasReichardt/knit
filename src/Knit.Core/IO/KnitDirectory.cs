using Knit.Core.Paths;

namespace Knit.Core.IO;

/// <summary>
/// Directory listings under <c>.knit/</c> that never follow a symlink or
/// junction: a linked entry is left out, a linked folder is not descended
/// into, and a listing whose own folder runs through a link is empty. A
/// committed link would otherwise pull outside files into list, search and
/// the web views, and into writes. <c>knit verify</c> names every link left
/// out, so nothing under <c>.knit/</c> vanishes silently.
/// </summary>
public static class KnitDirectory
{
    private static readonly EnumerationOptions TopLevel = Make(recursive: false);
    private static readonly EnumerationOptions Recursive = Make(recursive: true);

    // The SearchOption overloads' behaviour (Win32 wildcards, hidden files
    // listed, errors thrown), minus links. Case-insensitive on every OS: on
    // Linux `*.md` would skip a `notes.MD` that the stray scan also passes over.
    private static EnumerationOptions Make(bool recursive) => new()
    {
        RecurseSubdirectories = recursive,
        AttributesToSkip = FileAttributes.ReparsePoint,
        IgnoreInaccessible = false,
        MatchType = MatchType.Win32,
        MatchCasing = MatchCasing.CaseInsensitive,
    };

    public static EnumerationOptions Options(bool recursive = false) => recursive ? Recursive : TopLevel;

    public static bool IsLinked(string dir) => PathContainment.SymlinkInKnitTree(dir) is not null;

    // Sorted: the file system's own order differs per OS, and listings, hints
    // and findings would with it.
    public static IEnumerable<string> EnumerateFiles(string dir, string pattern = "*", bool recursive = false) =>
        IsLinked(dir) ? [] : Directory.EnumerateFiles(dir, pattern, Options(recursive)).Order(StringComparer.Ordinal);

    /// <summary>
    /// The existing file in <paramref name="dir"/> named <paramref name="name"/>
    /// in any letter case, or null. Listings match case-insensitively on every
    /// OS, so a <c>README.md</c> they show has to open on Linux too, not only
    /// where the file system ignores case. The exact name wins when both exist;
    /// otherwise the result carries the on-disk name, on every OS.
    /// </summary>
    public static string? FindFile(string dir, string name)
    {
        var exact = Path.Combine(dir, name);
        if (File.Exists(exact) && PathIdentity.ExistsAsSpelled(dir, name)) return exact;
        if (name.AsSpan().IndexOfAny("*?<>\"") >= 0 || !Directory.Exists(dir)) return null;
        return EnumerateFiles(dir, name).FirstOrDefault();
    }

    public static IEnumerable<string> EnumerateDirectories(string dir, string pattern = "*") =>
        IsLinked(dir) ? [] : Directory.EnumerateDirectories(dir, pattern, TopLevel).Order(StringComparer.Ordinal);
}
