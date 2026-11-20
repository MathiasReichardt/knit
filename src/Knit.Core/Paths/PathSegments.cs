namespace Knit.Core.Paths;

/// <summary>
/// Request- or user-supplied names that become path segments under a fixed
/// directory (a slug, a cycle, a project). Rejecting separators, dot segments,
/// a trailing dot or space, drive / stream colons and NUL keeps <see cref="Path.Combine(string, string)"/>
/// inside that directory on every OS — <c>\</c> is a separator on Windows only,
/// <c>C:x</c> replaces the base there.
/// </summary>
public static class PathSegments
{
    private static readonly char[] Forbidden = ['/', '\\', ':', '\0'];

    // A trailing `.` or space is stripped by Windows, so `foo.` would alias
    // `foo` there and be a separate name everywhere else (`.` and `..` included).
    public static bool IsName(string? s) =>
        !string.IsNullOrWhiteSpace(s) && s[^1] is not ('.' or ' ') && s.IndexOfAny(Forbidden) < 0;

    /// <summary><c>C:</c>… — a Windows drive path, whatever OS reads it.</summary>
    public static bool HasDriveLetter(string s) => s.Length >= 2 && s[1] == ':' && char.IsAsciiLetter(s[0]);

    /// <summary><c>/</c>-separated names, e.g. a nested KB slug.</summary>
    public static bool IsRelPath(string? s) =>
        !string.IsNullOrWhiteSpace(s) && s.Split('/').All(IsName);
}
