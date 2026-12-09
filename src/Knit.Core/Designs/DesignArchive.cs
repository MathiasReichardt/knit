using Knit.Core.DocFolders;
using Knit.Core.Kb;
using Knit.Core.Paths;
using Knit.Core.Result;
using Knit.Core.IO;

namespace Knit.Core.Designs;

/// <summary>
/// Moves an active design doc into
/// <c>completed/&lt;slug&gt;/&lt;cycle&gt;-design.md</c>. Surfaced as
/// <c>knit design archive</c>.
/// </summary>
public static class DesignArchive
{
    public sealed record ArchiveResult(string Path, IReadOnlyList<string> FilesRelinked, IReadOnlyList<string> ItemsRelinked);

    /// <summary>Inbound prose links, items' <c>KB ref</c> rows and the doc's own
    /// relative links are repointed; <c>design:</c> refs resolve to the archive unchanged.</summary>
    public static OperationResult<ArchiveResult> MoveToCompleted(
        string repoRoot, string slug, string cycle, ProseRewriter proseRewriter, ItemRefRewriter refRewriter)
    {
        if (!PathSegments.IsName(slug))
            return OperationResult<ArchiveResult>.Error(KnitError.BadArgument($"invalid design slug '{slug}'"));
        if (!PathSegments.IsName(cycle))
            return OperationResult<ArchiveResult>.Error(KnitError.BadArgument($"invalid cycle '{cycle}'"));
        var source = DesignsLayout.DesignDocPath(repoRoot, slug);
        if (!File.Exists(source))
            return OperationResult<ArchiveResult>.Error(KnitError.NotFound($"design doc not found at {source}"));
        var dir = Path.Combine(DesignsLayout.CompletedDir(repoRoot), slug);
        Directory.CreateDirectory(dir);
        var dest = Path.Combine(dir, $"{cycle}-design.md");
        if (File.Exists(dest))
            return OperationResult<ArchiveResult>.Error(KnitError.Conflict($"archive already exists at {dest}"));
        SymlinkRefusedException.ThrowIfAny(source, dest);
        NoOverwrite.MoveFile(source, dest);
        var items = refRewriter.RewriteKbRefs(source, dest);
        var relinked = proseRewriter.RewriteProse([(source, dest), .. DocAssets.Carry(source, dest)], []);
        return OperationResult<ArchiveResult>.Ok(new ArchiveResult(dest, relinked, items));
    }
}
