namespace Knit.Core.IO;

/// <summary>
/// Moves that never replace what is at the destination, even when another
/// writer creates it after the caller's existence check: a refusal, not an
/// internal error. On Unix the check and the rename are one syscall.
/// </summary>
public static class NoOverwrite
{
    /// <exception cref="WriteRefusedException">Something already exists at <paramref name="to"/>.</exception>
    public static void MoveFile(string from, string to) =>
        Move(from, to, File.Exists(from), () => File.Move(from, to, overwrite: false));

    /// <exception cref="WriteRefusedException">Something already exists at <paramref name="to"/>.</exception>
    public static void MoveDirectory(string from, string to) =>
        Move(from, to, Directory.Exists(from), () => Directory.Move(from, to));

    // sourceFits: a file move given a folder (or the reverse) goes to .NET, which refuses it.
    private static void Move(string from, string to, bool sourceFits, Action move)
    {
        // A case-only rename finds its own source at the destination; that is not a clash.
        var caseOnly = string.Equals(Path.GetFullPath(from), Path.GetFullPath(to), StringComparison.OrdinalIgnoreCase);
        if (sourceFits)
        {
            switch (NoReplaceRename.TryMove(from, to))
            {
                case NoReplaceRename.Outcome.Moved: return;
                case NoReplaceRename.Outcome.Exists when !caseOnly: throw Exists(from, to, null);
            }
        }
        try
        {
            move();
        }
        catch (IOException ex) when (ex is not WriteRefusedException
                                     && (File.Exists(to) || Directory.Exists(to)) && !caseOnly)
        {
            throw Exists(from, to, ex);
        }
    }

    private static WriteRefusedException Exists(string from, string to, Exception? inner) =>
        new($"could not move {from} to {to}: it already exists — nothing moved", inner);
}
