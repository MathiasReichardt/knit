namespace Knit.Core.IO;

/// <summary>
/// A read refused because the file is not UTF-8: a UTF-16 byte-order mark
/// (Windows PowerShell 5.1's <c>&gt;</c> and <c>Out-File</c>) or bytes that
/// don't decode (a legacy code page such as Windows-1252). Decoded anyway, the
/// bad bytes would become U+FFFD and the next write would persist that for
/// good. The message is user-facing and says how to fix it.
/// </summary>
public sealed class NotUtf8FileException : IOException
{
    private NotUtf8FileException(string message) : base(message) { }

    public static NotUtf8FileException Utf16(string? path) =>
        new($"refusing to read {path ?? "the file"}: it is saved as UTF-16 — re-save it as UTF-8");

    public static NotUtf8FileException InvalidBytes(string? path, int line) =>
        new($"refusing to read {path ?? "the file"}: line {line} is not valid UTF-8 " +
            "(likely saved in a legacy encoding such as Windows-1252) — re-save it as UTF-8");

    public const string NameReason = "its name is not valid UTF-8, so knit can't open it — rename it";

    public static NotUtf8FileException Name(string path) => new($"{path}: {NameReason}");

    /// <summary>
    /// A listed path that doesn't open because its name isn't UTF-8: Unix allows
    /// any bytes, and .NET lists the bad ones as U+FFFD, a name that matches nothing.
    /// </summary>
    public static bool HasUnspellableName(string path) =>
        !OperatingSystem.IsWindows() && Path.GetFileName(path).Contains('�') && !Path.Exists(path);
}
