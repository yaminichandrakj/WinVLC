using WinVLC.Core;
using WinVLC.Services;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace WinVLC;

public partial class App : Application
{
    public static string DataFolder { get; } = Environment.GetEnvironmentVariable("WINVLC_DATA") is { Length: > 0 } d
        ? d : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinVLC");

    public static JsonStore<AppSettings> SettingsStore { get; } = new(Path.Combine(DataFolder, "settings.json"));
    public static AppSettings Settings { get; private set; } = new();
    public static ResumeStore Resume { get; private set; } = null!;
    public static PlayerService Player { get; private set; } = null!;
    public static JobService Jobs { get; private set; } = null!;
    public static UpdateService Updates { get; } = new();
    public static LibraryService Library { get; private set; } = null!;
    public static MainWindow Window { get; private set; } = null!;

    public App()
    {
        UnhandledException += (_, e) => LogCrash(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => LogCrash(e.ExceptionObject as Exception);
        InitializeComponent();
    }

    /// <summary>Pictures\WinVLC or Videos\WinVLC, or the test data folder when one is set.</summary>
    public static string OutputFolder(Environment.SpecialFolder kind)
        => Path.Combine(Environment.GetEnvironmentVariable("WINVLC_DATA") is { Length: > 0 } d ? Path.Combine(d, kind.ToString()) : Environment.GetFolderPath(kind), "WinVLC");

    public static void SaveSettings() => SettingsStore.Save(Settings);

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            Settings = SettingsStore.Load();
            if (Settings.Folders.Count == 0)
                Settings.Folders = [Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), Environment.GetFolderPath(Environment.SpecialFolder.MyMusic)];
            Resume = new ResumeStore(Path.Combine(DataFolder, "resume.json"));
            Player = new PlayerService(DispatcherQueue.GetForCurrentThread(), Resume) { ResumePlayback = Settings.ResumePlayback };
            Jobs = new JobService(DispatcherQueue.GetForCurrentThread());
            Library = new LibraryService();
            Window = new MainWindow();
            Window.OpenArguments();
            Window.Activate();
            _ = Updates.CheckDailyAsync();
        }
        catch (Exception ex) { LogCrash(ex); throw; }
    }

    private static void LogCrash(Exception? ex)
    {
        try { Directory.CreateDirectory(DataFolder); File.AppendAllText(Path.Combine(DataFolder, "crash.log"), $"{DateTime.Now:O} {ex}\n\n"); }
        catch (IOException) { }
    }
}
