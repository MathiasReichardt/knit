using Knit.Core.Paths;

namespace Knit.WebApi.Services;

/// <summary>
/// Whether a folder lives on a network or VM-shared volume, where file
/// watching sees only this machine's own writes (NFS, SMB, WSL's 9P
/// <c>/mnt/c</c> and <c>\\wsl$</c>). Best effort: null when local or unknown.
/// </summary>
public static class RemoteVolume
{
    // DriveType already says Network for most of these on Unix; the names
    // cover the ones it calls Fixed (WSL's 9p / drvfs, FUSE sshfs).
    private static readonly string[] RemoteFormats =
        ["nfs", "nfs4", "cifs", "smb", "smb2", "smb3", "smbfs", "afpfs", "webdav", "9p", "v9fs", "drvfs", "sshfs", "fuse.sshfs"];

    /// <summary>A short description of the remote volume holding <paramref name="dir"/>, or null.</summary>
    public static string? Describe(string dir)
    {
        try
        {
            var path = PathIdentity.Canonical(dir).Path;
            if (OperatingSystem.IsWindows() && path.StartsWith(@"\\", StringComparison.Ordinal) && !path.StartsWith(@"\\?\", StringComparison.Ordinal))
                return "a network share";
            var drive = DriveInfo.GetDrives()
                .Where(d => Contains(d.Name, path))
                .MaxBy(d => d.Name.Length);
            return drive is null ? null : Describe(drive.DriveType, drive.DriveFormat);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>The description for a volume of this type and format, or null when it is local.</summary>
    public static string? Describe(DriveType type, string format)
    {
        var known = RemoteFormats.Contains(format, StringComparer.OrdinalIgnoreCase);
        if (type != DriveType.Network && !known) return null;
        return known ? $"a network volume ({format})" : "a network volume";
    }

    private static bool Contains(string mount, string path)
    {
        var comparison = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        static string Dir(string p) => Path.EndsInDirectorySeparator(p) ? p : p + Path.DirectorySeparatorChar;
        return mount.Length > 0 && Dir(path).StartsWith(Dir(mount), comparison);
    }
}
