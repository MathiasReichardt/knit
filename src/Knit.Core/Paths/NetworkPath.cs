namespace Knit.Core.Paths;

/// <summary>
/// On Windows any file call on <c>\\host\share</c> (also <c>//host/share</c>,
/// <c>\\?\UNC\…</c>) opens an SMB connection and signs in as the user with
/// NTLM, which hands the user's NetNTLMv2 hash to whoever runs that host. A
/// path that came from repo content must be refused on its text, before any
/// <c>File.Exists</c> touches it. Device paths (<c>\\?\</c>, <c>\\.\</c>) are
/// refused too: repo content has no business naming one.
/// </summary>
public static class NetworkPath
{
    public static bool Is(string? path) =>
        OperatingSystem.IsWindows()
        && path is { Length: >= 2 }
        && path[0] is '\\' or '/'
        && path[1] is '\\' or '/';
}
