using System.Runtime.InteropServices;
using Microsoft.Win32;
using WinVLC.Core;

namespace WinVLC.Services;

/// <summary>Lists WinVLC under "Open with" and in Windows' Default apps, for this user only. It never takes over a file type by itself.</summary>
internal static partial class OpenWith
{
    private const string App = @"Software\Classes\Applications\WinVLC.exe", Type = @"Software\Classes\WinVLC.Media", Abilities = @"Software\WinVLC\Capabilities";

    [LibraryImport("shell32.dll")] private static partial void SHChangeNotify(int what, uint flags, nint a, nint b);

    public static void Register()
    {
        var exe = Environment.ProcessPath!;
        Set(App, "FriendlyAppName", "WinVLC");
        foreach (var key in new[] { App, Type })
        {
            Set(key + @"\DefaultIcon", "", $"\"{exe}\",0");
            Set(key + @"\shell\open\command", "", $"\"{exe}\" \"%1\"");
        }
        Set(Type, "", "Media file");
        Set(Abilities, "ApplicationName", "WinVLC");
        Set(Abilities, "ApplicationDescription", "Plays almost any video or music file, using VLC's engine");
        foreach (var extension in LibraryScanner.Video.Concat(LibraryScanner.Audio))
        {
            Set(App + @"\SupportedTypes", extension, "");
            Set(Abilities + @"\FileAssociations", extension, "WinVLC.Media");
            Set($@"Software\Classes\{extension}\OpenWithProgids", "WinVLC.Media", "");
        }
        Set(@"Software\RegisteredApplications", "WinVLC", Abilities);
        SHChangeNotify(0x08000000, 0, 0, 0);
    }

    public static void Remove()
    {
        Registry.CurrentUser.DeleteSubKeyTree(App, false);
        Registry.CurrentUser.DeleteSubKeyTree(Type, false);
        Registry.CurrentUser.DeleteSubKeyTree(@"Software\WinVLC", false);
        using (var apps = Registry.CurrentUser.OpenSubKey(@"Software\RegisteredApplications", true)) apps?.DeleteValue("WinVLC", false);
        foreach (var extension in LibraryScanner.Video.Concat(LibraryScanner.Audio))
        {
            using var key = Registry.CurrentUser.OpenSubKey($@"Software\Classes\{extension}\OpenWithProgids", true);
            key?.DeleteValue("WinVLC.Media", false);
        }
        SHChangeNotify(0x08000000, 0, 0, 0);
    }

    private static void Set(string path, string name, string value) { using var key = Registry.CurrentUser.CreateSubKey(path); key.SetValue(name, value); }
}
