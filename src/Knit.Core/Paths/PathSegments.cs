namespace Knit.Core.Paths;

/// <summary>
/// Request- or user-supplied names that become path segments under a fixed
/// directory (a slug, a cycle, a project). Rejecting separators, dot segments,
/// drive / stream colons and NUL keeps <see cref="Path.Combine(string, string)"/>
/// inside that directory on every OS — <c>\</c> is a separator on Windows only,
/// <c>C:x</c> replaces the base there.
/// </summary>
public static class PathSegments
{
    private static readonly char[] Forbidden = ['/', '\\', ':', '\0'];

    public static bool IsName(string? s) =>
        !string.IsNullOrWhiteSpace(s) && s != "." && s != ".." && s.IndexOfAny(Forbidden) < 0;

    /// <summary><c>/</c>-separated names, e.g. a nested KB slug.</summary>
    public static bool IsRelPath(string? s) =>
        !string.IsNullOrWhiteSpace(s) && s.Split('/').All(IsName);
}
