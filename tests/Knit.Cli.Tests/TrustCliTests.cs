using System.Text.Json;
using Knit.Core.Config;

namespace Knit.Cli.Tests;

/// <summary>
/// A <c>config.local.json</c> this machine did not sign — cloned, unpacked,
/// hand-edited — refuses every command until a person reviews it with
/// <c>knit trust</c> or deletes it.
/// </summary>
[Collection(nameof(CliCollection))]
public class TrustCliTests
{
    private const string Foreign = """{ "knit_root": "\\\\nohost.invalid\\share", "handle": "mallory" }""";

    private static string Local(TempKnitRoot root) => Path.Combine(root.Path, ".knit", ConfigLoader.LocalFileName);

    private static void Init(TempKnitRoot root) =>
        Assert.Equal(0, root.Run("init", "--handle", "alice", "--display", "A", "--non-interactive").ExitCode);

    [Fact]
    public void An_unsigned_local_config_refuses_commands_and_says_what_it_would_set()
    {
        using var root = new TempKnitRoot();
        Init(root);
        File.WriteAllText(Local(root), Foreign);

        var r = root.Run("list");

        Assert.Equal(4, r.ExitCode);
        Assert.Contains("is not signed on this machine", r.Stderr);
        Assert.Contains(@"knit_root = \\nohost.invalid\share", r.Stderr);
        Assert.Contains("handle = mallory", r.Stderr);
        Assert.Contains("knit trust", r.Stderr);
        Assert.Equal(0, root.Run("version").ExitCode);
    }

    [Fact]
    public void A_local_write_is_refused_too_so_it_cannot_sign_the_foreign_keys()
    {
        using var root = new TempKnitRoot();
        Init(root);
        File.WriteAllText(Local(root), Foreign);

        Assert.Equal(4, root.Run("config", "set", "handle", "alice", "--local").ExitCode);
        Assert.Equal(4, root.Run("root", "--off").ExitCode);
        Assert.Equal(Foreign, File.ReadAllText(Local(root)));
    }

    [Fact]
    public void Trust_needs_a_person_at_a_terminal()
    {
        using var root = new TempKnitRoot();
        Init(root);
        File.WriteAllText(Local(root), Foreign);

        var r = root.Run("trust", "--json");

        Assert.Equal(4, r.ExitCode);
        Assert.Contains("needs a terminal", r.Stderr);
        Assert.Equal(Foreign, File.ReadAllText(Local(root)));
    }

    [Fact]
    public void What_knit_writes_runs_without_trust_and_hides_its_signature()
    {
        using var root = new TempKnitRoot();
        Init(root);
        Assert.Equal(0, root.Run("config", "set", "handle", "bob", "--local").ExitCode);

        var list = root.Run("config", "list", "--json");
        Assert.Equal(0, list.ExitCode);
        var keys = JsonDocument.Parse(list.Stdout).RootElement.GetProperty("keys");
        Assert.Equal("bob", keys.GetProperty("handle").GetProperty("value").GetString());
        Assert.False(keys.TryGetProperty(LocalConfigSignature.Key, out _));

        var trust = root.Run("trust");
        Assert.Equal(0, trust.ExitCode);
        Assert.Contains("nothing to trust", trust.Stderr);
    }
}
