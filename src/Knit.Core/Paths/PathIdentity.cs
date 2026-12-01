namespace Knit.Core.Paths;

/// <summary>
/// Whether two paths name one place the way the file system sees it, not as
/// spelled: <c>/tmp/x</c> and <c>/private/tmp/x</c> on macOS, a symlinked
/// <c>~/src</c>, or <c>Repo</c> and <c>repo</c> on a case-insensitive volume.
/// </summary>
public static class PathIdentity
{
    // ELOOP's limit on Linux and macOS.
    private const int MaxLinks = 40;

    private static readonly EnumerationOptions AnyCase = new()
    {
        AttributesToSkip = 0, IgnoreInaccessible = true, RecurseSubdirectories = false,
        MatchType = MatchType.Simple, MatchCasing = MatchCasing.CaseInsensitive,
    };

    public static bool Same(string a, string b)
    {
        var (ca, existsA) = Canonical(a);
        var (cb, existsB) = Canonical(b);
        if (string.Equals(ca, cb, StringComparison.Ordinal)) return true;
        // A part that does not exist has no on-disk case; the platform default decides it.
        return !(existsA && existsB) && string.Equals(ca, cb,
            OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    /// <summary>
    /// The absolute path with every symlink and junction followed and every
    /// existing segment in its on-disk case. The part from the first missing
    /// segment on stays as given; <c>Exists</c> says whether there was one.
    /// </summary>
    public static (string Path, bool Exists) Canonical(string path) => Canonical(path, 0);

    private static (string Path, bool Exists) Canonical(string path, int links)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var root = Path.GetPathRoot(full)!;
        var segments = full[root.Length..].Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
        var current = OperatingSystem.IsWindows() ? root.ToUpperInvariant() : root;

        for (var i = 0; i < segments.Length; i++)
        {
            if (Entry(current, segments[i]) is not { } entry)
                return (Path.Combine([current, .. segments[i..]]), false);

            if (entry.LinkTarget is not null)
            {
                FileSystemInfo? target = null;
                if (links < MaxLinks)
                    try { target = entry.ResolveLinkTarget(returnFinalTarget: true); }
                    catch (IOException) { }
                return target is null
                    ? (Path.Combine([current, .. segments[i..]]), false)
                    : Canonical(Path.Combine([target.FullName, .. segments[(i + 1)..]]), links + 1);
            }
            current = entry.FullName;
        }
        return (current, true);
    }

    // The entry as listed by its directory: the exact name if present, else
    // the one a case-insensitive volume matched.
    private static FileSystemInfo? Entry(string dir, string name)
    {
        var path = Path.Combine(dir, name);
        if (!Directory.Exists(path) && !File.Exists(path) && new FileInfo(path).LinkTarget is null) return null;
        try
        {
            FileSystemInfo? folded = null;
            // The name as the pattern lets the OS filter a large directory; a
            // name that is itself a wildcard falls back to the whole listing.
            var pattern = name.AsSpan().IndexOfAny('*', '?') < 0 ? name : "*";
            foreach (var e in new DirectoryInfo(dir).EnumerateFileSystemInfos(pattern, AnyCase))
            {
                if (string.Equals(e.Name, name, StringComparison.Ordinal)) return e;
                if (string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase)) folded ??= e;
            }
            if (folded is not null) return folded;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path);
    }
}
