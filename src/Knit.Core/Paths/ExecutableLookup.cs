namespace Knit.Core.Paths;

/// <summary>
/// Finds a program on <c>PATH</c> without ever looking in the working
/// directory. <c>Process.Start</c> with a bare name searches the working
/// directory first, so running Knit inside a cloned repo that commits a
/// <c>cmd.exe</c> or an executable <c>xdg-open</c> would run that file.
/// Empty, <c>.</c> and other relative <c>PATH</c> entries are skipped for the
/// same reason.
/// </summary>
public static class ExecutableLookup
{
    private const string DefaultPathExt = ".COM;.EXE;.BAT;.CMD";

    public static string? Find(string name) =>
        Find(name, Environment.GetEnvironmentVariable("PATH"), Environment.GetEnvironmentVariable("PATHEXT"));

    public static string? Find(string name, string? path, string? pathExt)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        if (Path.IsPathFullyQualified(name)) return Resolve(name, pathExt);
        if (name.IndexOfAny(['/', '\\']) >= 0) return null;
        foreach (var entry in (path ?? "").Split(Path.PathSeparator))
        {
            var dir = entry.Trim().Trim('"');
            if (dir.Length == 0 || !Path.IsPathFullyQualified(dir)) continue;
            if (Resolve(Path.Combine(dir, name), pathExt) is { } hit) return hit;
        }
        return null;
    }

    private static string? Resolve(string candidate, string? pathExt)
    {
        if (!OperatingSystem.IsWindows()) return IsUnixExecutable(candidate) ? candidate : null;
        if (Path.HasExtension(candidate) && File.Exists(candidate)) return candidate;
        foreach (var ext in (string.IsNullOrWhiteSpace(pathExt) ? DefaultPathExt : pathExt)
                     .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var withExt = candidate + ext;
            if (File.Exists(withExt)) return withExt;
        }
        return null;
    }

    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    private static bool IsUnixExecutable(string path)
    {
        if (!File.Exists(path)) return false;
        const UnixFileMode anyExecute = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
        try { return (File.GetUnixFileMode(path) & anyExecute) != 0; }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    /// <summary>
    /// Splits a command line such as <c>EDITOR="code --wait"</c> into program
    /// and arguments. Double quotes group, as in a shell; nothing else is
    /// interpreted. A value that names an existing file as a whole is taken as
    /// the program, so an unquoted path with spaces still works.
    /// </summary>
    public static (string Program, IReadOnlyList<string> Args) SplitCommand(string command)
    {
        var trimmed = command.Trim();
        if (Path.IsPathFullyQualified(trimmed) && File.Exists(trimmed)) return (trimmed, []);
        var tokens = new List<string>();
        var current = new System.Text.StringBuilder();
        var quoted = false;
        var any = false;
        foreach (var c in trimmed)
        {
            if (c == '"') { quoted = !quoted; any = true; continue; }
            if (char.IsWhiteSpace(c) && !quoted)
            {
                if (any) { tokens.Add(current.ToString()); current.Clear(); any = false; }
                continue;
            }
            current.Append(c);
            any = true;
        }
        if (any) tokens.Add(current.ToString());
        return tokens.Count == 0 ? ("", []) : (tokens[0], tokens.Skip(1).ToList());
    }
}
