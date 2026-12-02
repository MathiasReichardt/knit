namespace Knit.Core.IO;

/// <summary>
/// An item file that exists but doesn't parse. Reported with its reason, not
/// as "not found", which would send the user looking for the wrong problem.
/// The message is user-facing: it names the path.
/// </summary>
public sealed class ItemUnreadableException(string path, Exception inner)
    : IOException($"{path} can't be read: {inner.Message} — fix the file, or run 'knit verify'", inner)
{
}
