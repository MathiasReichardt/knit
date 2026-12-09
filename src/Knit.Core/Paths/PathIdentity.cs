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
        if (string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)),
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)), StringComparison.Ordinal))
            return true;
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

    /// <summary>
    /// Whether <paramref name="relative"/> names an existing file or folder
    /// from <paramref name="baseDir"/> with every segment it adds spelled as on
    /// disk. NTFS and APFS open <c>API.md</c> as <c>api.md</c>; Linux and the
    /// forge don't, so a target that only resolves by case folding is missing.
    /// <paramref name="baseDir"/> itself is taken as spelled.
    /// </summary>
    public static bool ExistsAsSpelled(string baseDir, string relative) =>
        OnDisk(baseDir, relative) is { } onDisk
        && string.Equals(onDisk, Normalize(relative), StringComparison.Ordinal);

    /// <summary>
    /// <paramref name="relative"/> with every segment it adds below
    /// <paramref name="baseDir"/> in its on-disk case, <c>/</c>-separated, or
    /// null when it names nothing.
    /// </summary>
    public static string? OnDisk(string baseDir, string relative)
    {
        var dir = Path.GetFullPath(baseDir);
        if (!Path.Exists(Path.Combine(dir, relative))) return null;
        if (Path.IsPathRooted(relative)) return Normalize(relative);
        var spelled = new List<string>();
        foreach (var segment in Segments(relative))
        {
            var name = segment;
            if (segment == "..") dir = Path.GetDirectoryName(dir) ?? dir;
            else if (Entry(dir, segment) is { } entry) dir = Path.Combine(dir, name = entry.Name);
            else return null;
            spelled.Add(name);
        }
        return string.Join('/', spelled);
    }

    /// <summary>
    /// The existing path <paramref name="relative"/> names below
    /// <paramref name="baseDir"/> when every segment's letter case is ignored,
    /// on every OS, spelled as on disk and <c>/</c>-separated; null when it
    /// names nothing or a segment matches two entries that differ only in case.
    /// The exact name wins over a folded one.
    /// </summary>
    public static string? Folded(string baseDir, string relative)
    {
        if (Path.IsPathRooted(relative)) return null;
        var dir = Path.GetFullPath(baseDir);
        var spelled = new List<string>();
        foreach (var segment in Segments(relative))
        {
            var name = segment;
            if (segment == "..") dir = Path.GetDirectoryName(dir) ?? dir;
            else if (FoldedEntry(dir, segment) is { } entry) dir = Path.Combine(dir, name = entry);
            else return null;
            spelled.Add(name);
        }
        return spelled.Count > 0 && Path.Exists(dir) ? string.Join('/', spelled) : null;
    }

    private static string? FoldedEntry(string dir, string name)
    {
        if (name.AsSpan().IndexOfAny("*?<>\"") >= 0 || !Directory.Exists(dir)) return null;
        string? folded = null;
        var ambiguous = false;
        try
        {
            foreach (var e in new DirectoryInfo(dir).EnumerateFileSystemInfos(name, AnyCase))
            {
                if (string.Equals(e.Name, name, StringComparison.Ordinal)) return e.Name;
                if (!string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
                ambiguous |= folded is not null;
                folded = e.Name;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
        return ambiguous ? null : folded;
    }

    private static string Normalize(string relative) => string.Join('/', Segments(relative));

    private static IEnumerable<string> Segments(string relative) =>
        relative.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries)
            .Where(s => s != ".");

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
