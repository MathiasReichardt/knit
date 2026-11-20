using Knit.Core.Paths;

namespace Knit.Core.IO;

/// <summary>
/// A read or write under <c>.knit/</c> refused because the path runs through
/// a symlink or junction. A committed link there would redirect the read or
/// write outside the repo while every lexical check still passes. The message
/// is user-facing: it names the link.
/// </summary>
public sealed class SymlinkRefusedException(string path, string link)
    : IOException($"refusing to touch {path}: {link} is a symlink or junction — replace it with a real folder or file")
{
    public static void ThrowIfAny(params string[] paths)
    {
        foreach (var path in paths)
            if (PathContainment.SymlinkInKnitTree(path) is { } link)
                throw new SymlinkRefusedException(path, link);
    }
}
