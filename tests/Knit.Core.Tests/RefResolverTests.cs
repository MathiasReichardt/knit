using Knit.Core.Refs;

namespace Knit.Core.Tests;

public class RefResolverTests : IDisposable
{
    private readonly string _root;

    public RefResolverTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"knit-resolver-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(_root, ".knit", "kb", "adrs"));
        Directory.CreateDirectory(Path.Combine(_root, ".knit", "kb", "docs", "security"));
        Directory.CreateDirectory(Path.Combine(_root, ".knit", "kb", "features", "user-mgmt"));
        Directory.CreateDirectory(Path.Combine(_root, ".knit", "kb", "logs"));
        Directory.CreateDirectory(Path.Combine(_root, ".knit", "items"));
        Directory.CreateDirectory(Path.Combine(_root, ".knit", "designs", "completed", "old-cycle"));
        Directory.CreateDirectory(Path.Combine(_root, ".knit", "projects", "shop"));
        File.WriteAllText(Path.Combine(_root, ".knit", "projects", "shop", "readme.md"), "x");

        File.WriteAllText(Path.Combine(_root, ".knit", "designs", "web-ui-design.md"), "x");
        File.WriteAllText(Path.Combine(_root, ".knit", "designs", "completed", "old-cycle", "m1a-design.md"), "x");
        File.WriteAllText(Path.Combine(_root, ".knit", "kb", "adrs", "0007-utc-timestamps.md"), "x");
        File.WriteAllText(Path.Combine(_root, ".knit", "kb", "docs", "architecture.md"), "x");
        File.WriteAllText(Path.Combine(_root, ".knit", "kb", "docs", "security", "threat-model.md"), "x");
        File.WriteAllText(Path.Combine(_root, ".knit", "kb", "features", "user-mgmt", "readme.md"), "x");
        File.WriteAllText(Path.Combine(_root, ".knit", "kb", "features", "storage.md"), "x");
        File.WriteAllText(Path.Combine(_root, ".knit", "kb", "logs", "2026-04-15-retro.md"), "x");
        File.WriteAllText(Path.Combine(_root, ".knit", "items", "abc-feature-x.md"), "x");
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
    }

    [Fact]
    public void A_mis_cased_ref_resolves_to_the_ref_as_the_files_spell_it()
    {
        Assert.Equal(new Ref(Bucket.Feature, "storage"),
            RefResolver.Resolve(new Ref(Bucket.Feature, "Storage"), _root).GetValueOrThrow().Ref);
        Assert.Equal(new Ref(Bucket.Adr, "0007-utc-timestamps"),
            RefResolver.Resolve(new Ref(Bucket.Adr, "0007-UTC-timestamps"), _root).GetValueOrThrow().Ref);
    }

    // KB folders fold like file names on every OS, so verify reads a mis-cased
    // ref the same everywhere: case_mismatch, not unresolved on Linux only.
    [Fact]
    public void A_kb_ref_found_by_case_folding_resolves_to_the_path_as_the_files_spell_it_on_every_os()
    {
        var doc = RefResolver.Resolve(new Ref(Bucket.Doc, "Security/Threat-Model"), _root).GetValueOrThrow();
        Assert.Equal(new Ref(Bucket.Doc, "security/threat-model"), doc.Ref);
        Assert.EndsWith(Path.Combine("docs", "security", "threat-model.md"), doc.Path, StringComparison.Ordinal);

        var folder = RefResolver.Resolve(new Ref(Bucket.Feature, "User-Mgmt"), _root).GetValueOrThrow();
        Assert.True(folder.Exists);
        Assert.Equal(new Ref(Bucket.Feature, "user-mgmt"), folder.Ref);
        Assert.EndsWith(Path.Combine("user-mgmt", "readme.md"), folder.Path, StringComparison.Ordinal);
    }

    [Fact]
    public void A_design_or_project_ref_found_by_case_folding_resolves_to_the_path_as_the_files_spell_it_on_every_os()
    {
        var archived = RefResolver.Resolve(new Ref(Bucket.Design, "Old-Cycle"), _root).GetValueOrThrow();
        Assert.Equal(new Ref(Bucket.Design, "old-cycle"), archived.Ref);
        Assert.EndsWith(Path.Combine("old-cycle", "m1a-design.md"), archived.Path, StringComparison.Ordinal);

        var active = RefResolver.Resolve(new Ref(Bucket.Design, "Web-UI"), _root).GetValueOrThrow();
        Assert.Equal(new Ref(Bucket.Design, "web-ui"), active.Ref);
        Assert.EndsWith("web-ui-design.md", active.Path, StringComparison.Ordinal);

        var project = RefResolver.Resolve(new Ref(Bucket.Project, "Shop"), _root).GetValueOrThrow();
        Assert.True(project.Exists);
        Assert.Equal(new Ref(Bucket.Project, "shop"), project.Ref);
        Assert.EndsWith(Path.Combine("shop", "readme.md"), project.Path, StringComparison.Ordinal);
    }

    [Fact]
    public void Resolve_file_form_feature()
    {
        var resolved = RefResolver.Resolve(new Ref(Bucket.Feature, "storage"), _root).GetValueOrThrow();
        Assert.True(resolved.Exists);
        Assert.Contains("storage.md", resolved.Path);
    }

    // Listings match case-insensitively on every OS; on Linux the resolver
    // used to build a literal `readme.md` and miss the README.md they showed.
    [Fact]
    public void Resolve_finds_an_upper_case_readme_and_flat_file_on_every_os()
    {
        var features = Path.Combine(_root, ".knit", "kb", "features");
        Directory.CreateDirectory(Path.Combine(features, "billing"));
        File.WriteAllText(Path.Combine(features, "billing", "README.md"), "x");
        File.WriteAllText(Path.Combine(features, "Orders.MD"), "x");

        var folder = RefResolver.Resolve(new Ref(Bucket.Feature, "billing"), _root).GetValueOrThrow();
        Assert.True(folder.Exists);
        Assert.True(File.Exists(folder.Path));
        var flat = RefResolver.Resolve(new Ref(Bucket.Feature, "Orders"), _root).GetValueOrThrow();
        Assert.True(flat.Exists);
        Assert.True(File.Exists(flat.Path));
    }

    [Fact]
    public void Resolve_folder_form_feature_readme()
    {
        var resolved = RefResolver.Resolve(new Ref(Bucket.Feature, "user-mgmt"), _root).GetValueOrThrow();
        Assert.True(resolved.Exists);
        Assert.Contains("readme.md", resolved.Path);
    }

    [Fact]
    public void Resolve_nested_doc_slug()
    {
        var resolved = RefResolver.Resolve(new Ref(Bucket.Doc, "security/threat-model"), _root).GetValueOrThrow();
        Assert.True(resolved.Exists);
        Assert.EndsWith("threat-model.md", resolved.Path);
    }

    [Fact]
    public void Resolve_adr_by_nnnn_prefix()
    {
        var resolved = RefResolver.Resolve(new Ref(Bucket.Adr, "0007"), _root).GetValueOrThrow();
        Assert.True(resolved.Exists);
        Assert.Contains("0007-utc-timestamps.md", resolved.Path);
    }

    [Fact]
    public void Resolve_adr_prefix_with_two_matches_is_refused_but_a_full_slug_resolves()
    {
        var adrs = Path.Combine(_root, ".knit", "kb", "adrs");
        File.WriteAllText(Path.Combine(adrs, "0007-b-later.md"), "x");
        File.WriteAllText(Path.Combine(adrs, "0007-b.md"), "x");

        var ex = Assert.Throws<AmbiguousRefException>(() => RefResolver.Resolve(new Ref(Bucket.Adr, "0007"), _root));
        Assert.Equal(["adr:0007-b", "adr:0007-b-later", "adr:0007-utc-timestamps"], ex.Candidates);
        Assert.EndsWith("0007-b-later.md", RefResolver.Resolve(new Ref(Bucket.Adr, "0007-b-later"), _root).GetValueOrThrow().Path);
        // A full slug that is also a prefix of another still names one file.
        Assert.EndsWith("0007-b.md", RefResolver.Resolve(new Ref(Bucket.Adr, "0007-b"), _root).GetValueOrThrow().Path);
    }

    [Fact]
    public void Resolve_missing_returns_unresolved()
    {
        var resolved = RefResolver.Resolve(new Ref(Bucket.Feature, "ghost"), _root).GetValueOrThrow();
        Assert.False(resolved.Exists);
    }

    [Fact]
    public void Resolve_item_finds_existing_file()
    {
        var resolved = RefResolver.Resolve(new Ref(Bucket.Item, "abc"), _root).GetValueOrThrow();
        Assert.True(resolved.Exists);
        Assert.EndsWith("abc-feature-x.md", resolved.Path);
    }

    [Fact]
    public void Resolve_active_design()
    {
        var resolved = RefResolver.Resolve(new Ref(Bucket.Design, "web-ui"), _root).GetValueOrThrow();
        Assert.True(resolved.Exists);
        Assert.EndsWith("web-ui-design.md", resolved.Path);
    }

    [Fact]
    public void Resolve_archived_design_via_completed_fallback()
    {
        // Slug = the completed/<slug>/ folder name; the cycle filename stem may differ.
        var resolved = RefResolver.Resolve(new Ref(Bucket.Design, "old-cycle"), _root).GetValueOrThrow();
        Assert.True(resolved.Exists);
        Assert.EndsWith("m1a-design.md", resolved.Path);
    }

    [Fact]
    public void Resolve_missing_design_returns_unresolved()
    {
        var resolved = RefResolver.Resolve(new Ref(Bucket.Design, "ghost"), _root).GetValueOrThrow();
        Assert.False(resolved.Exists);
        Assert.EndsWith("ghost-design.md", resolved.Path);
    }
}
