using System.Text;
using System.Text.Unicode;

namespace Knit.Core.IO;

/// <summary>
/// Reads and writes for files other processes may touch at the same time.
/// A write goes to a temp file beside the target and is renamed over
/// it, so a reader sees the old bytes or the new ones, never a torn file.
/// Reads open with <see cref="FileShare.Delete"/>: on Windows, replacing a
/// file another process holds open without it fails with a sharing violation.
/// </summary>
public static class AtomicFile
{
    public const string TempPrefix = ".knit-";
    public const string TempSuffix = ".tmp";

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    // Covers what a reader without FileShare.Delete (an editor, a scanner) holds.
    private static readonly int[] RetryDelaysMs = [10, 25, 50, 100, 200, 400];

    private static readonly AsyncLocal<HashSet<string>?> LockedReads = new();

    /// <summary>
    /// Until disposed, a file found locked after the retries is read once more
    /// without them: a check that opens every file several times, such as
    /// <c>knit verify</c>, would otherwise wait the retries at each open.
    /// </summary>
    public static IDisposable RememberLockedReads()
    {
        var previous = LockedReads.Value;
        LockedReads.Value = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return new Restore(() => LockedReads.Value = previous);
    }

    private sealed class Restore(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }

    public static bool IsTemp(string path)
    {
        var name = Path.GetFileName(path);
        return name.StartsWith(TempPrefix, StringComparison.Ordinal)
               && name.EndsWith(TempSuffix, StringComparison.Ordinal);
    }

    public static string ReadAllText(string path) => Decode(ReadAllBytes(path), path);

    /// <summary>UTF-8, a leading BOM dropped — what <see cref="File.ReadAllText(string)"/> returns.</summary>
    /// <exception cref="NotUtf8FileException">
    /// The bytes start with a UTF-16 byte-order mark, or are not valid UTF-8.
    /// </exception>
    public static string Decode(byte[] bytes, string? path = null)
    {
        var span = bytes.AsSpan();
        if (span.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE]) || span.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF]))
            throw NotUtf8FileException.Utf16(path);
        if (span.StartsWith(Encoding.UTF8.Preamble)) span = span[Encoding.UTF8.Preamble.Length..];
        if (!Utf8.IsValid(span)) throw NotUtf8FileException.InvalidBytes(path, LineOfFirstInvalidByte(span));
        return Encoding.UTF8.GetString(span);
    }

    /// <summary>
    /// For a file knit only reads and never writes back (an SVG): a byte-order
    /// mark picks UTF-8 / UTF-16 / UTF-32, anything else is UTF-8 with bad bytes
    /// replaced. Strictness only matters where a write could persist the damage.
    /// </summary>
    public static string ReadAllTextLenient(string path)
    {
        using var reader = new StreamReader(new MemoryStream(ReadAllBytes(path)), Encoding.UTF8,
            detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    private static int LineOfFirstInvalidByte(ReadOnlySpan<byte> span)
    {
        var chars = new char[span.Length];
        Utf8.ToUtf16(span, chars, out var validBytes, out _, replaceInvalidSequences: false);
        return span[..validBytes].Count((byte)'\n') + 1;
    }

    /// <exception cref="FileLockedException">
    /// Another process still held the file exclusively after the retries.
    /// </exception>
    /// <exception cref="SymlinkRefusedException">The path runs through a link under <c>.knit/</c>.</exception>
    /// <exception cref="FileTooLargeException">The file holds more than <see cref="MaxReadBytes"/>.</exception>
    public static byte[] ReadAllBytes(string path)
    {
        SymlinkRefusedException.ThrowIfAny(path);
        using var stream = OpenRead(path);
        if (stream.CanSeek && stream.Length > MaxReadBytes) throw new FileTooLargeException(path);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        // Counted, not trusted from Length: a device or a growing file reports less than it yields.
        while ((read = stream.Read(chunk)) > 0)
        {
            if (buffer.Length + read > MaxReadBytes) throw new FileTooLargeException(path);
            buffer.Write(chunk, 0, read);
        }
        return buffer.ToArray();
    }

    public const int MaxReadBytes = 8 * 1024 * 1024;

    /// <summary>Writes <paramref name="content"/> as <see cref="EncodeLike"/> encodes it.</summary>
    public static void WriteAllText(string path, string content) =>
        WriteAllBytes(path, EncodeLike(path, content));

    /// <summary>
    /// <paramref name="content"/> as UTF-8 with LF line ends, unless the file at
    /// <paramref name="path"/> has CRLF ones or a BOM: a rewrite keeps both, or a
    /// CRLF repo without autocrlf sees every line of the file change.
    /// </summary>
    public static byte[] EncodeLike(string path, string content)
    {
        var (bom, crlf) = StyleOf(path);
        content = content.Replace("\r\n", "\n");
        if (crlf) content = content.Replace("\n", "\r\n");
        var bytes = Utf8NoBom.GetBytes(content);
        return bom ? [.. Encoding.UTF8.Preamble, .. bytes] : bytes;
    }

    // The first line end decides: a file mixing both is already inconsistent.
    private static (bool Bom, bool Crlf) StyleOf(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var head = new byte[8192];
            var read = stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
            var span = head.AsSpan(0, read);
            var lf = span.IndexOf((byte)'\n');
            return (span.StartsWith(Encoding.UTF8.Preamble), lf > 0 && span[lf - 1] == '\r');
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (false, false);
        }
    }

    /// <summary>
    /// <see cref="WriteAllText"/> for a file that must not exist yet. A check
    /// before the write can't see a second creator racing it; the no-overwrite
    /// rename can, so one of two creators with the same name is refused.
    /// </summary>
    /// <exception cref="WriteRefusedException">Something already exists at the path, or the write failed.</exception>
    /// <exception cref="SymlinkRefusedException">The path runs through a link under <c>.knit/</c>.</exception>
    /// <param name="path">The file to create.</param>
    /// <param name="content">Written as UTF-8 without a BOM.</param>
    /// <param name="unixMode">The new file's mode on Unix, set before any content lands; null = the umask default.</param>
    public static void CreateText(string path, string content, UnixFileMode? unixMode = null) =>
        Write(path, Utf8NoBom.GetBytes(content), overwrite: false, unixMode);

    /// <exception cref="WriteRefusedException">
    /// The target could not be replaced after the retries; the message names
    /// the path and says nothing was written. The temp file is removed.
    /// </exception>
    /// <exception cref="SymlinkRefusedException">The path runs through a link under <c>.knit/</c>.</exception>
    public static void WriteAllBytes(string path, byte[] content) => Write(path, content, overwrite: true);

    private static void Write(string path, byte[] content, bool overwrite, UnixFileMode? unixMode = null)
    {
        SymlinkRefusedException.ThrowIfAny(path);
        // A link outside .knit (a dotfiles-managed user config) stays a link: the rename lands on its target.
        var target = overwrite ? ThroughLink(path) : path;
        if (target != path) SymlinkRefusedException.ThrowIfAny(target);
        var dir = Path.GetDirectoryName(Path.GetFullPath(target))!;
        var temp = Path.Combine(dir, $"{TempPrefix}{Guid.NewGuid():N}{TempSuffix}");
        // The temp is a new file: without this a 0600 or group-writable file comes back as the umask default.
        var mode = overwrite ? ModeOf(target) : unixMode;
        try
        {
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
            if (mode is not null && !OperatingSystem.IsWindows())
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using (var stream = new FileStream(temp, options))
            {
                stream.Write(content);
                // On disk before the rename: a crash must leave the old file, not an empty one.
                stream.Flush(flushToDisk: true);
            }
            if (mode is { } m && !OperatingSystem.IsWindows()) File.SetUnixFileMode(temp, m);
            if (overwrite) Replace(temp, target);
            else MoveToNew(temp, target);
        }
        catch (WriteRefusedException)
        {
            TryDelete(temp);
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            TryDelete(temp);
            var reason = IsLocked(ex) ? FileLockedException.Reason : ex.Message;
            throw new WriteRefusedException($"could not write {path}: {reason} — nothing written", ex);
        }
    }

    private static string ThroughLink(string path)
    {
        try
        {
            return File.ResolveLinkTarget(path, returnFinalTarget: true)?.FullName ?? path;
        }
        catch (IOException)
        {
            return path;
        }
    }

    private static UnixFileMode? ModeOf(string path)
    {
        if (OperatingSystem.IsWindows()) return null;
        try { return File.Exists(path) ? File.GetUnixFileMode(path) : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    private static void Replace(string temp, string path)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                // ReplaceFile supersedes a target open with FileShare.Delete; a plain
                // MoveFileEx over it is denied on Windows until the reader closes.
                if (File.Exists(path)) File.Replace(temp, path, destinationBackupFileName: null);
                else File.Move(temp, path);
                return;
            }
            // \\wsl$ and some SMB servers don't implement ReplaceFile at all; a
            // replacing move does the same there, minus superseding an open reader.
            catch (IOException ex) when (ReplaceUnsupported(ex) && File.Exists(temp))
            {
                MoveOver(temp, path);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                                       && attempt < RetryDelaysMs.Length && File.Exists(temp))
            {
                Thread.Sleep(RetryDelaysMs[attempt]);
            }
        }
    }

    private static void MoveOver(string temp, string path)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                File.Move(temp, path, overwrite: true);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                                       && attempt < RetryDelaysMs.Length && File.Exists(temp))
            {
                Thread.Sleep(RetryDelaysMs[attempt]);
            }
        }
    }

    // ERROR_INVALID_FUNCTION, ERROR_NOT_SUPPORTED, ERROR_INVALID_PARAMETER: retrying can't help.
    private static bool ReplaceUnsupported(Exception ex) =>
        OperatingSystem.IsWindows() && ex is IOException && (ex.HResult & 0xFFFF) is 1 or 50 or 87;

    // The existence test and the create are one step: MoveFileEx without
    // REPLACE_EXISTING on Windows, a no-replace rename on Unix.
    private static void MoveToNew(string temp, string path)
    {
        switch (NoReplaceRename.TryMove(temp, path))
        {
            case NoReplaceRename.Outcome.Moved: return;
            case NoReplaceRename.Outcome.Exists: throw Exists(path, null);
        }
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                File.Move(temp, path, overwrite: false);
                return;
            }
            catch (IOException ex) when (File.Exists(path) || Directory.Exists(path))
            {
                throw Exists(path, ex);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                                       && attempt < RetryDelaysMs.Length && File.Exists(temp))
            {
                Thread.Sleep(RetryDelaysMs[attempt]);
            }
        }
    }

    private static WriteRefusedException Exists(string path, Exception? inner) =>
        new($"could not create {path}: it already exists — nothing written", inner);

    private static FileStream OpenRead(string path)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            }
            catch (IOException ex) when (IsLocked(ex))
            {
                var locked = LockedReads.Value;
                if (attempt >= RetryDelaysMs.Length || locked?.Contains(Path.GetFullPath(path)) == true)
                {
                    locked?.Add(Path.GetFullPath(path));
                    throw new FileLockedException(path, ex);
                }
                Thread.Sleep(RetryDelaysMs[attempt]);
            }
            catch (FileNotFoundException) when (NotUtf8FileException.HasUnspellableName(path))
            {
                throw NotUtf8FileException.Name(path);
            }
        }
    }

    // ERROR_SHARING_VIOLATION / ERROR_LOCK_VIOLATION. Unix share modes are
    // advisory and surface as a plain errno, so only Windows is detected.
    private static bool IsLocked(Exception ex) =>
        OperatingSystem.IsWindows() && ex is IOException && (ex.HResult & 0xFFFF) is 32 or 33;

    private static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
