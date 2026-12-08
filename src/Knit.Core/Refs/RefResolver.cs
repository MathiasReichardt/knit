using Knit.Core.Designs;
using Knit.Core.Discovery;
using Knit.Core.DocFolders;
using Knit.Core.Paths;
using Knit.Core.Result;
using Knit.Core.IO;

namespace Knit.Core.Refs;

public sealed record ResolvedRef(Ref Ref, string Path, bool Exists);

/// <summary>
/// Resolves a <see cref="Ref"/> to a filesystem path under a knit repo
/// root. For grow-to-folder KB buckets, falls back to
/// <c>&lt;slug&gt;/readme.md</c> when the single-file form is missing.
/// Items (<c>&lt;id-slug&gt;.md</c>) resolve through <see cref="ItemLayout"/>.
/// </summary>
public static class RefResolver
{
    /// <exception cref="AmbiguousRefException">An ADR number prefix matches more than one ADR.</exception>
    public static OperationResult<ResolvedRef> Resolve(Ref r, string repoRoot)
    {
        if (!PathSegments.IsRelPath(r.Slug))
            return OperationResult.Error<ResolvedRef>(KnitError.BadArgument($"malformed slug in ref '{r}'"));

        if (r.Bucket == Bucket.Item)
        {
            var itemsDir = RepoDiscovery.ItemsDir(repoRoot);
            var match = ItemLayout.FindFile(itemsDir, r.Slug);
            if (match is not null)
                return OperationResult.Ok(new ResolvedRef(r, match, true));
            // Not present — return the canonical flat-form path so error
            // messages cite a sensible "expected" location.
            var nominal = System.IO.Path.Combine(itemsDir, $"{r.Slug}.md");
            return OperationResult.Ok(new ResolvedRef(r, nominal, false));
        }

        if (r.Bucket == Bucket.Design)
        {
            var active = DesignsLayout.DesignDocPath(repoRoot, r.Slug);
            var designsDir = DesignsLayout.DesignsDir(repoRoot);
            if (KnitDirectory.FindFile(SlugDir(designsDir, System.IO.Path.GetDirectoryName(r.Slug)!), System.IO.Path.GetFileName(active)) is { } activeFound)
                return OperationResult.Ok(Found(r, designsDir, activeFound, s => s[..^"-design.md".Length]));
            // Archive fallback: completed/<slug>/<cycle>-design.md — the
            // cycle stem may differ from the slug, so match any design doc
            // under the slug's completed subtree.
            var completedDir = DesignsLayout.CompletedDir(repoRoot);
            var slugDir = PathIdentity.Folded(completedDir, r.Slug) ?? r.Slug;
            var archived = DesignsLayout.CompletedDesignDocs(repoRoot, slugDir);
            if (archived.Count > 0)
            {
                // From the folder as spelled on disk: from the typed case, Linux counts `../old-cycle/…`.
                var depth = System.IO.Path.GetRelativePath(System.IO.Path.Combine(completedDir, slugDir), archived[0])
                    .Split(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar).Length;
                return OperationResult.Ok(Found(r, completedDir, archived[0], s => Parent(s, depth)));
            }
            return OperationResult.Ok(new ResolvedRef(r, active, false));
        }

        if (r.Bucket == Bucket.Project)
        {
            var projectsDir = Knit.Core.Projects.ProjectsLayout.ProjectsDir(repoRoot);
            return OperationResult.Ok(KnitDirectory.FindFile(SlugDir(projectsDir, r.Slug), DocFolder.ReadmeFileName) is { } readme
                ? Found(r, projectsDir, readme, s => Parent(s, 1))
                : new ResolvedRef(r, Knit.Core.Projects.ProjectsLayout.ReadmePath(repoRoot, r.Slug), false));
        }

        var kbDir = System.IO.Path.Combine(RepoDiscovery.KnitDir(repoRoot), "kb");
        var bucketDir = System.IO.Path.Combine(kbDir, r.Bucket.Folder());

        // ADR special case: slug may be just the NNNN prefix. We resolve
        // it to the on-disk full slug and return a canonicalised Ref so
        // downstream writers don't accidentally create a `NNNN.md`
        // duplicate next to the existing `NNNN-real-slug.md` file.
        if (r.Bucket == Bucket.Adr && Directory.Exists(bucketDir))
        {
            // Two branches can each add a 0007-*: the exact slug wins, and a
            // prefix that matches more than one is refused, never picked.
            var slugs = KnitDirectory.EnumerateFiles(bucketDir, $"{r.Slug}*.md")
                .Select(System.IO.Path.GetFileNameWithoutExtension)
                .Order(StringComparer.Ordinal)
                .ToList();
            var exact = slugs.FirstOrDefault(s => string.Equals(s, r.Slug, StringComparison.OrdinalIgnoreCase));
            if (exact is null && slugs.Count > 1)
                throw new AmbiguousRefException(r, [.. slugs.Select(s => new Ref(Bucket.Adr, s!).ToString())]);
            if ((exact ?? slugs.FirstOrDefault()) is { } fullSlug)
            {
                var canonical = new Ref(Bucket.Adr, fullSlug);
                return OperationResult.Ok(new ResolvedRef(canonical, System.IO.Path.Combine(bucketDir, fullSlug + ".md"), true));
            }
        }

        var filePath = System.IO.Path.Combine(bucketDir, r.Slug + ".md");
        if (KnitDirectory.FindFile(SlugDir(bucketDir, System.IO.Path.GetDirectoryName(r.Slug)!), System.IO.Path.GetFileName(filePath)) is { } flat)
            return OperationResult.Ok(Found(r, bucketDir, flat, s => s[..^".md".Length]));

        if (r.Bucket.AllowsGrowToFolder()
            && KnitDirectory.FindFile(SlugDir(bucketDir, r.Slug), DocFolder.ReadmeFileName) is { } folderPath)
            return OperationResult.Ok(Found(r, bucketDir, folderPath, s => Parent(s, 1)));

        return OperationResult.Ok(new ResolvedRef(r, filePath, false));
    }

    // Folders fold case like the file name, on every OS: `doc:Security` opens
    // `security/readme.md` (and `project:Shop` `shop/readme.md`) on Linux too,
    // and verify flags the spelling.
    private static string SlugDir(string bucketDir, string relDir) =>
        System.IO.Path.Combine(bucketDir, relDir.Length == 0 ? "" : PathIdentity.Folded(bucketDir, relDir) ?? relDir);

    // The ref and path as the files spell them, so a writer stores what opens
    // on every OS and verify can flag a ref that only resolves by case folding.
    private static ResolvedRef Found(Ref r, string baseDir, string file, Func<string, string> toSlug) =>
        PathIdentity.OnDisk(baseDir, System.IO.Path.GetRelativePath(baseDir, file)) is { } onDisk
            ? new ResolvedRef(r with { Slug = toSlug(onDisk) }, System.IO.Path.Combine(baseDir, onDisk.Replace('/', System.IO.Path.DirectorySeparatorChar)), true)
            : new ResolvedRef(r, file, true);

    private static string Parent(string relative, int levels)
    {
        for (var i = 0; i < levels; i++) relative = relative[..relative.LastIndexOf('/')];
        return relative;
    }
}
