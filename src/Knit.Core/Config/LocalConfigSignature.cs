using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Knit.Core.IO;
using Knit.Core.Paths;

namespace Knit.Core.Config;

/// <summary>
/// <c>config.local.json</c> applies only when this machine signed it. A clone,
/// an archive and a sync all deliver the file the same way, so its place in the
/// tree proves nothing; a force-added one would otherwise redirect the root,
/// mount the user's home or open a network share as them. Knit signs what it
/// writes (an HMAC over the content, keyed by a secret in the user config dir);
/// anything else waits for <c>knit trust</c>.
/// </summary>
public static class LocalConfigSignature
{
    /// <summary>The reserved key holding the signature inside the file.</summary>
    public const string Key = "signature";

    public const string KeyFileName = "local-config.key";

    public enum State
    {
        Absent,
        /// <summary>The JSON does not parse: nothing in it applies; <c>knit verify</c> reports it.</summary>
        Unreadable,
        Signed,
        /// <summary>No signature, a changed file, another machine's signature, or no key here yet.</summary>
        Unsigned,
    }

    public static string KeyFile => Path.Combine(UserPaths.ConfigDir, KeyFileName);

    public static string PathIn(string knitDir) => Path.Combine(knitDir, ConfigLoader.LocalFileName);

    public static State Check(string path)
    {
        if (!File.Exists(path)) return State.Absent;
        return ConfigLoader.ReadNodeOrNull(path) is { } node
            ? IsSigned(node) ? State.Signed : State.Unsigned
            : State.Unreadable;
    }

    public static bool IsSigned(JsonObject node)
    {
        if (node[Key] is not JsonValue v || !v.TryGetValue<string>(out var text)) return false;
        if (ReadKey() is not { } key) return false;
        byte[] given;
        try { given = Convert.FromBase64String(text); }
        catch (FormatException) { return false; }
        return CryptographicOperations.FixedTimeEquals(given, Mac(key, node));
    }

    /// <summary>A copy of <paramref name="node"/> carrying this machine's signature; creates the key on first use.</summary>
    public static JsonObject Signed(JsonObject node)
    {
        var copy = WithoutSignature(node);
        copy[Key] = Convert.ToBase64String(Mac(KeyOrCreate(), copy));
        return copy;
    }

    public static JsonObject WithoutSignature(JsonObject node)
    {
        var copy = (JsonObject)node.DeepClone();
        copy.Remove(Key);
        return copy;
    }

    /// <summary>
    /// Sign the file as it is now — <c>knit trust</c>, after the user saw
    /// <paramref name="reviewed"/>. Refused when the file changed since, so what
    /// gets signed is what was shown.
    /// </summary>
    public static void Trust(string path, string reviewed)
    {
        if (!File.Exists(path) || AtomicFile.ReadAllText(path) != reviewed)
            throw new WriteRefusedException($"{path} changed while it was shown — nothing signed; run 'knit trust' again");
        if (ConfigLoader.ReadNodeOrNull(path) is not { } node)
            throw new WriteRefusedException($"{path} does not parse — nothing signed; fix or delete it");
        AtomicFile.WriteAllBytes(path, ConfigLoader.Serialize(Signed(node)));
    }

    /// <summary>
    /// The file's keys as lines for a refusal or a review: each with its value
    /// and what it does — the user decides on what the file would change, not
    /// on its name.
    /// </summary>
    public static IReadOnlyList<string> Describe(JsonObject node)
    {
        var lines = new List<string>();
        foreach (var (name, value) in WithoutSignature(node))
        {
            if (value is JsonObject map && name is "mounts" or Sharing.Forges.Key or Requirements.Key)
            {
                foreach (var (entry, inner) in map)
                    lines.Add($"{name}.{entry} = {Render(inner)} — {What(name)}");
                continue;
            }
            lines.Add($"{name} = {Render(value)} — {What(name)}");
        }
        return lines;
    }

    private static string What(string name) => ConfigKeys.Find(name)?.Description ?? "not a key knit knows";

    private static string Render(JsonNode? value) => value is JsonValue v && v.TryGetValue<string>(out var s)
        ? s
        : value?.ToJsonString() ?? "null";

    private static byte[] Mac(byte[] key, JsonObject node) =>
        HMACSHA256.HashData(key, ConfigLoader.Serialize(WithoutSignature(node)));

    private static (string Path, byte[] Key)? _cached;

    private static byte[]? ReadKey()
    {
        var path = KeyFile;
        if (_cached is { } c && c.Path == path) return c.Key;
        if (!File.Exists(path)) return null;
        try
        {
            var key = Convert.FromBase64String(AtomicFile.ReadAllText(path).Trim());
            if (key.Length < 32) return null;
            _cached = (path, key);
            return key;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static byte[] KeyOrCreate()
    {
        if (ReadKey() is { } key) return key;
        var path = KeyFile;
        if (File.Exists(path))
            throw new WriteRefusedException(
                $"the signing key {path} is damaged — delete it, then run 'knit trust' in each checkout that has a {ConfigLoader.LocalFileName}");

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try
        {
            AtomicFile.CreateText(path, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) + "\n");
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        catch (WriteRefusedException)
        {
            // Another knit created it first; theirs is the key.
        }
        return ReadKey() ?? throw new WriteRefusedException($"could not read the signing key {path}");
    }
}
