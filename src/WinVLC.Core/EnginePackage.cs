using System.IO.Compression;

namespace WinVLC.Core;

/// <summary>Which VLC releases can replace the engine, and which of their files the app needs.</summary>
public static class EnginePackage
{
    public const string StatusAddress = "https://update.videolan.org/vlc/status-win-x64";
    private const string Ready = "ready";

    public static string ZipAddress(Version v) => $"https://download.videolan.org/pub/videolan/vlc/{v}/win64/vlc-{v}-win64.zip";

    /// <summary>VideoLAN's status file starts with the newest version on a line of its own.</summary>
    public static Version? ReadStatus(string status) => Version.TryParse(status.Split('\n')[0].Trim(), out var v) ? v : null;

    /// <summary>Only 3.0 releases fit: VLC 4 changes how programs talk to the engine.</summary>
    public static bool Fits(Version v, Version current) => v is { Major: 3, Minor: 0 } && Full(v) > Full(current);

    /// <summary>The newest finished download that is newer than the engine that came with the app.</summary>
    public static (Version Version, string Folder)? Newest(string root, Version bundled)
        => !Directory.Exists(root) ? null : Directory.GetDirectories(root)
            .Select(d => (Version: Version.TryParse(Path.GetFileName(d), out var v) ? v : null, Folder: d))
            .Where(d => d.Version is not null && Fits(d.Version, bundled) && File.Exists(Path.Combine(d.Folder, Ready)))
            .OrderByDescending(d => Full(d.Version!)).Select(d => ((Version, string)?)(d.Version!, d.Folder)).FirstOrDefault();

    public static void MarkReady(string folder) => File.WriteAllText(Path.Combine(folder, Ready), "");

    /// <summary>The checksum file reads "hash  name".</summary>
    public static bool Matches(byte[] hash, string checksumFile) => checksumFile.Split(' ', 2)[0].Trim().Equals(Convert.ToHexString(hash), StringComparison.OrdinalIgnoreCase);

    /// <summary>Where a file of VLC's zip goes, or null when the app doesn't use it. VLC's own windows and remote controls stay out.</summary>
    public static string? Target(string entry)
    {
        var slash = entry.IndexOf('/');
        if (slash < 0 || entry.EndsWith('/')) return null;
        var path = entry[(slash + 1)..];
        if (path.Split('/', '\\').Contains("..") || path.Contains(':')) return null;
        if (path is "libvlc.dll" or "libvlccore.dll" or "vlc-cache-gen.exe" or "COPYING.txt" or "AUTHORS.txt") return path;
        string[] leaveOut = ["plugins/gui/", "plugins/control/", "lua/http/", "lua/intf/"];
        return (path.StartsWith("plugins/") || path.StartsWith("lua/") || path.StartsWith("hrtfs/")) && !leaveOut.Any(path.StartsWith) ? path : null;
    }

    public static void Extract(string zip, string folder)
    {
        using var archive = ZipFile.OpenRead(zip);
        foreach (var entry in archive.Entries)
        {
            if (Target(entry.FullName) is not { } path) continue;
            var file = Path.Combine(folder, path.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            entry.ExtractToFile(file, overwrite: true);
        }
    }

    private static Version Full(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));
}
