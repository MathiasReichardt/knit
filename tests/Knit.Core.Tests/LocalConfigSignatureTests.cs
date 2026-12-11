using System.Text.Json.Nodes;
using Knit.Core.Config;
using Knit.Core.Discovery;
using Knit.Core.IO;

namespace Knit.Core.Tests;

/// <summary>
/// <c>config.local.json</c> applies only when this machine signed it: a clone
/// or an archive can carry the file, and it would otherwise redirect the root,
/// mount the user's home or open a network share as them.
/// </summary>
[Collection(nameof(KnitRootEnvCollection))]
public class LocalConfigSignatureTests : IDisposable
{
    private readonly string _base = Path.Combine(Path.GetTempPath(), "knit-sig-" + Guid.NewGuid().ToString("N"));
    private readonly string? _previousEnv = Environment.GetEnvironmentVariable(RepoDiscovery.EnvOverride);

    public LocalConfigSignatureTests()
    {
        Directory.CreateDirectory(_base);
        Environment.SetEnvironmentVariable(RepoDiscovery.EnvOverride, null);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(RepoDiscovery.EnvOverride, _previousEnv);
        try { Directory.Delete(_base, recursive: true); } catch { }
    }

    private string Repo(string name)
    {
        var dir = Path.Combine(_base, name);
        Directory.CreateDirectory(RepoDiscovery.KnitDir(dir));
        File.WriteAllText(Path.Combine(RepoDiscovery.KnitDir(dir), ConfigLoader.FileName), "{}");
        return dir;
    }

    private static string Local(string repo) => LocalConfigSignature.PathIn(RepoDiscovery.KnitDir(repo));

    [Fact]
    public void What_knit_writes_is_signed_and_applies()
    {
        var repo = Repo("a");
        ConfigLoader.SaveRawFile(Local(repo), new JsonObject
        {
            ["handle"] = "alice",
            ["repo_name"] = "Shöp \"Orders\" ✓",
            ["mounts"] = new JsonObject { ["docs"] = "../docs" },
        });

        Assert.Equal(LocalConfigSignature.State.Signed, LocalConfigSignature.Check(Local(repo)));
        var config = ConfigLoader.Load(RepoDiscovery.KnitDir(repo));
        Assert.Equal("alice", config.Handle);
        Assert.Equal("Shöp \"Orders\" ✓", config.RepoName);
    }

    [Fact]
    public void A_file_knit_did_not_write_applies_nothing()
    {
        var repo = Repo("a");
        File.WriteAllText(Local(repo), """{ "handle": "mallory", "mounts": { "home": "~" } }""");

        Assert.Equal(LocalConfigSignature.State.Unsigned, LocalConfigSignature.Check(Local(repo)));
        Assert.NotEqual("mallory", ConfigLoader.Load(RepoDiscovery.KnitDir(repo)).Handle);
        Assert.Null(ConfigLoader.TryLoadLayer(RepoDiscovery.KnitDir(repo), ConfigLoader.LocalFileName));
        Assert.Null(ConfigLoader.ReadLayer(RepoDiscovery.KnitDir(repo), ConfigLoader.LocalFileName).Node);
    }

    [Fact]
    public void A_changed_value_or_a_foreign_signature_is_unsigned()
    {
        var repo = Repo("a");
        ConfigLoader.SaveRawFile(Local(repo), new JsonObject { ["handle"] = "alice" });
        File.WriteAllText(Local(repo), File.ReadAllText(Local(repo)).Replace("alice", "bob"));
        Assert.Equal(LocalConfigSignature.State.Unsigned, LocalConfigSignature.Check(Local(repo)));

        var forged = new JsonObject
        {
            ["handle"] = "bob",
            [LocalConfigSignature.Key] = Convert.ToBase64String(new byte[32]),
        };
        File.WriteAllText(Local(repo), forged.ToJsonString());
        Assert.Equal(LocalConfigSignature.State.Unsigned, LocalConfigSignature.Check(Local(repo)));
    }

    [Fact]
    public void Writing_over_an_unsigned_file_is_refused_and_leaves_it()
    {
        var repo = Repo("a");
        const string foreign = """{ "knit_root": "../elsewhere" }""";
        File.WriteAllText(Local(repo), foreign);

        var ex = Assert.Throws<WriteRefusedException>(() =>
            ConfigWriter.Set(Local(repo), ConfigLoader.LocalFileName, global: false, "handle", "alice"));
        Assert.Contains("knit trust", ex.Message);
        Assert.Equal(foreign, File.ReadAllText(Local(repo)));
    }

    [Fact]
    public void Trust_signs_what_was_shown_and_refuses_a_file_changed_since()
    {
        var repo = Repo("a");
        File.WriteAllText(Local(repo), """{ "handle": "alice" }""");
        var shown = File.ReadAllText(Local(repo));

        File.WriteAllText(Local(repo), """{ "handle": "mallory" }""");
        Assert.Throws<WriteRefusedException>(() => LocalConfigSignature.Trust(Local(repo), shown));
        Assert.Equal(LocalConfigSignature.State.Unsigned, LocalConfigSignature.Check(Local(repo)));

        LocalConfigSignature.Trust(Local(repo), File.ReadAllText(Local(repo)));
        Assert.Equal(LocalConfigSignature.State.Signed, LocalConfigSignature.Check(Local(repo)));
        Assert.Equal("mallory", ConfigLoader.Load(RepoDiscovery.KnitDir(repo)).Handle);
    }

    [Fact]
    public void A_writer_sees_no_signature_and_rewrites_a_fresh_one()
    {
        var repo = Repo("a");
        ConfigLoader.SaveRawFile(Local(repo), new JsonObject { ["handle"] = "alice" });

        var raw = ConfigLoader.ReadForWrite(Local(repo))!;
        Assert.False(raw.ContainsKey(LocalConfigSignature.Key));
        raw["handle"] = "bob";
        ConfigLoader.SaveRawFile(Local(repo), raw);

        Assert.Equal(LocalConfigSignature.State.Signed, LocalConfigSignature.Check(Local(repo)));
        Assert.Equal("bob", ConfigLoader.Load(RepoDiscovery.KnitDir(repo)).Handle);
    }

    [Fact]
    public void An_unsigned_checkout_is_no_root_and_its_redirect_is_not_followed()
    {
        var checkout = Repo("wt");
        File.WriteAllText(Local(checkout), """{ "knit_root": "\\\\nohost.invalid\\share" }""");

        var r = RepoDiscovery.ResolveDetailed(checkout);

        Assert.Null(r.Root);
        Assert.Equal(Local(checkout), r.Unsigned);
        Assert.Equal(RepoDiscovery.RootOrigin.Walk, r.Origin);
        Assert.Null(r.OverridePath);
        Assert.Equal(checkout, r.Checkout);
    }

    [Fact]
    public void An_unsigned_redirect_target_or_override_is_no_root()
    {
        var checkout = Repo("wt");
        var target = Repo("main");
        ConfigLoader.SaveRawFile(Local(checkout), new JsonObject { [RepoDiscovery.KnitRootKey] = target });
        File.WriteAllText(Local(target), """{ "mounts": { "home": "~" } }""");

        var redirected = RepoDiscovery.ResolveDetailed(checkout);
        Assert.Null(redirected.Root);
        Assert.Equal(Local(target), redirected.Unsigned);

        var explicitRoot = RepoDiscovery.ResolveDetailed(_base, target);
        Assert.Null(explicitRoot.Root);
        Assert.Equal(Local(target), explicitRoot.Unsigned);
    }

    [Fact]
    public void Describe_names_each_key_with_what_it_does_and_hides_the_signature()
    {
        var node = LocalConfigSignature.Signed(new JsonObject
        {
            [RepoDiscovery.KnitRootKey] = @"\\fileserver\team",
            ["mounts"] = new JsonObject { ["home"] = "~" },
            ["made_up"] = 1,
        });

        var lines = LocalConfigSignature.Describe(node);

        Assert.Contains(lines, l => l.StartsWith(@"knit_root = \\fileserver\team — Where this checkout's knit state lives", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("mounts.home = ~ — ", StringComparison.Ordinal));
        Assert.Contains("made_up = 1 — not a key knit knows", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith(LocalConfigSignature.Key, StringComparison.Ordinal));
    }
}
