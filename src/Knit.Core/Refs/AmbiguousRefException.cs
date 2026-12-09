namespace Knit.Core.Refs;

/// <summary>
/// A short ref names more than one file: an ADR number that two merged
/// branches both took. Picking one would act on a file the user may not mean.
/// The message is user-facing: it names the candidates.
/// </summary>
public sealed class AmbiguousRefException(Ref r, IReadOnlyList<string> candidates)
    : Exception($"'{r}' matches {string.Join(", ", candidates)} — use the full slug, and rename one so each number is unique")
{
    public IReadOnlyList<string> Candidates { get; } = candidates;
}
