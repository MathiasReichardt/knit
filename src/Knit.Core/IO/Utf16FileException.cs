namespace Knit.Core.IO;

/// <summary>
/// A read refused because the file is UTF-16 (a byte-order mark says so) —
/// what Windows PowerShell 5.1's <c>&gt;</c> and <c>Out-File</c> write. Read
/// as UTF-8 it would parse as a file with no frontmatter; the message is
/// user-facing and says how to fix it.
/// </summary>
public sealed class Utf16FileException(string? path)
    : IOException($"refusing to read {path ?? "the file"}: it is saved as UTF-16 — re-save it as UTF-8")
{
}
