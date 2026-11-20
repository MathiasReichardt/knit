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
    // listed, errors thrown), minus links.
    private static EnumerationOptions Make(bool recursive) => new()
    {
        RecurseSubdirectories = recursive,
        AttributesToSkip = FileAttributes.ReparsePoint,
        IgnoreInaccessible = false,
        MatchType = MatchType.Win32,
    };

    public static EnumerationOptions Options(bool recursive = false) => recursive ? Recursive : TopLevel;

    public static bool IsLinked(string dir) => PathContainment.SymlinkInKnitTree(dir) is not null;

    public static IEnumerable<string> EnumerateFiles(string dir, string pattern = "*", bool recursive = false) =>
        IsLinked(dir) ? [] : Directory.EnumerateFiles(dir, pattern, Options(recursive));

    public static IEnumerable<string> EnumerateDirectories(string dir, string pattern = "*") =>
        IsLinked(dir) ? [] : Directory.EnumerateDirectories(dir, pattern, TopLevel);
}
