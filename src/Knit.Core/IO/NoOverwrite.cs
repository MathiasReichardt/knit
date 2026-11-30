namespace Knit.Core.IO;

/// <summary>
/// Moves that never replace what is at the destination. A move without
/// overwrite already fails there; this names that failure — a destination
/// another writer created after the caller's existence check — as a refusal
/// instead of an internal error.
/// </summary>
public static class NoOverwrite
{
    /// <exception cref="WriteRefusedException">Something already exists at <paramref name="to"/>.</exception>
    public static void MoveFile(string from, string to) =>
        Move(from, to, () => File.Move(from, to, overwrite: false));

    /// <exception cref="WriteRefusedException">Something already exists at <paramref name="to"/>.</exception>
    public static void MoveDirectory(string from, string to) =>
        Move(from, to, () => Directory.Move(from, to));

    private static void Move(string from, string to, Action move)
    {
        try
        {
            move();
        }
        // A case-only rename finds its own source at the destination; that failure is not a clash.
        catch (IOException ex) when (ex is not WriteRefusedException
                                     && (File.Exists(to) || Directory.Exists(to))
                                     && !string.Equals(Path.GetFullPath(from), Path.GetFullPath(to),
                                         StringComparison.OrdinalIgnoreCase))
        {
            throw new WriteRefusedException($"could not move {from} to {to}: it already exists — nothing moved", ex);
        }
    }
}
