namespace Knit.Core.IO;

/// <summary>
/// A read refused because the file is past <see cref="AtomicFile.MaxReadBytes"/>.
/// No authored Knit file comes near it; past it, reading would only exhaust
/// memory. The message is user-facing: it names the path.
/// </summary>
public sealed class FileTooLargeException(string path)
    : IOException($"refusing to read {path}: larger than {AtomicFile.MaxReadBytes / (1024 * 1024)} MiB")
{
}
