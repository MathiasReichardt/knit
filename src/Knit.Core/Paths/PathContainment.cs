namespace Knit.Core.Paths;

/// <summary>
/// Confirms a canonicalised candidate path stays within an allowed root.
/// Used by the web endpoints that map a request-supplied path/subpath onto
/// the filesystem (file view, KB folder) so a <c>..</c> escape can't read or
/// probe outside the repo. Both inputs must already be absolute and
/// normalised (e.g. via <see cref="System.IO.Path.GetFullPath(string)"/>).
/// </summary>
public static class PathContainment
{
    /// <summary>
    /// How the platform's default volume compares path names: on Linux
    /// <c>README.md</c> and <c>readme.md</c> are two files, on NTFS and APFS
    /// one. A case-sensitive APFS volume is rare enough to read as the default.
    /// </summary>
    public static StringComparison NameComparison =>
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    public static bool IsContained(string root, string candidate)
    {
        var sep = Path.DirectorySeparatorChar.ToString();
        var rootWithSep = root.EndsWith(sep, StringComparison.Ordinal) ? root : root + sep;
        return candidate.StartsWith(rootWithSep, NameComparison)
            || string.Equals(candidate, root, NameComparison);
    }

    /// <summary>
    /// True if any path segment strictly below <paramref name="root"/> down to
    /// <paramref name="candidate"/> is a symlink/junction (reparse point).
    /// <see cref="IsContained"/> only guards the path lexically, but a symlink
    /// committed inside the repo could still redirect a read outside the root;
    /// the endpoints reject such paths outright since a symlink under the repo
    /// is never a legitimate artifact. <paramref name="root"/> is trusted only
    /// above the repo's <c>.knit</c> folder (the repo may legitimately sit under
    /// a symlinked home dir); a root inside <c>.knit</c> — <c>.knit/kb</c>,
    /// <c>.knit/projects</c> — is repo content and is checked up to and
    /// including <c>.knit</c>. Both inputs must be absolute and canonicalised,
    /// and <paramref name="candidate"/> is assumed already contained in the root.
    /// </summary>
    public static bool HasSymlinkBelow(string root, string candidate)
    {
        if (SymlinkInKnitTree(root) is not null) return true;
        var rel = Path.GetRelativePath(root, candidate);
        if (rel.Length == 0 || rel == ".") return false;
        var current = root;
        foreach (var segment in rel.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
        {
            if (segment.Length == 0) continue;
            current = Path.Combine(current, segment);
            try
            {
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                    return true;
            }
            // A missing segment means the rest can't exist either — stop walking.
            catch (FileNotFoundException) { break; }
            catch (DirectoryNotFoundException) { break; }
            // Unreadable (EACCES): whether it is a link can't be told, so it is
            // refused like one — a 400 for the caller, never a 500.
            catch (UnauthorizedAccessException) { return true; }
        }
        return false;
    }

    /// <summary>
    /// The first symlink/junction from the nearest enclosing <c>.knit</c>
    /// folder (included) down to <paramref name="path"/>, or null. Null too when
    /// the path is not under a <c>.knit</c> folder: only repo content is judged,
    /// never the directories the repo itself sits in.
    /// </summary>
    public static string? SymlinkInKnitTree(string path)
    {
        var chain = new List<string>();
        for (var cur = Path.GetFullPath(path); !string.IsNullOrEmpty(cur); cur = Path.GetDirectoryName(cur))
        {
            chain.Add(cur);
            if (!string.Equals(Path.GetFileName(cur), Discovery.RepoDiscovery.KnitDirName, NameComparison)) continue;
            for (var i = chain.Count - 1; i >= 0; i--)
                if (IsReparsePoint(chain[i])) return chain[i];
            return null;
        }
        return null;
    }

    private static bool IsReparsePoint(string path)
    {
        try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }
}
