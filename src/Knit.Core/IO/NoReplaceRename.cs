using System.Runtime.InteropServices;

namespace Knit.Core.IO;

/// <summary>
/// A rename that fails when the destination exists, in one syscall. On Unix
/// .NET's move without overwrite checks, then renames: two racing writers both
/// pass the check and the later rename replaces the earlier one's file.
/// </summary>
public static partial class NoReplaceRename
{
    public enum Outcome { Moved, Exists, Fallback }

    private const int AtFdCwd = -100;
    private const uint RenameNoReplace = 1;
    private const uint RenameExcl = 4;
    private const int EExist = 17;

    // glibc before 2.28 lacks renameat2, a kernel before 3.15 the syscall: asking again won't help.
    private static volatile bool _unavailable;

    /// <summary>
    /// <see cref="Outcome.Fallback"/> on Windows (its move is already atomic), where the
    /// call is missing, and on any other error — a filesystem without the flag
    /// (some NFS / SMB / FUSE), a missing source, no permission: the plain move
    /// then runs and reports it.
    /// </summary>
    public static Outcome TryMove(string from, string to)
    {
        if (_unavailable || !(OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())) return Outcome.Fallback;
        from = Path.GetFullPath(from);
        to = Path.GetFullPath(to);
        int result;
        try
        {
            result = OperatingSystem.IsLinux()
                ? RenameAt2(AtFdCwd, from, AtFdCwd, to, RenameNoReplace)
                : RenameXNp(from, to, RenameExcl);
        }
        catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException)
        {
            _unavailable = true;
            return Outcome.Fallback;
        }
        if (result == 0) return Outcome.Moved;
        var errno = Marshal.GetLastPInvokeError();
        if (errno == EExist) return Outcome.Exists;
        if (errno == (OperatingSystem.IsLinux() ? 38 : 78)) _unavailable = true; // ENOSYS
        return Outcome.Fallback;
    }

    [LibraryImport("libc.so.6", EntryPoint = "renameat2", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int RenameAt2(int oldDirFd, string oldPath, int newDirFd, string newPath, uint flags);

    [LibraryImport("/usr/lib/libSystem.B.dylib", EntryPoint = "renamex_np", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int RenameXNp(string from, string to, uint flags);
}
