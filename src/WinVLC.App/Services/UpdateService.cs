using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using Velopack;
using Velopack.Sources;
using Windows.Networking.Connectivity;
using WinVLC.Core;

namespace WinVLC.Services;

/// <summary>
/// Keeps two things current: the app, from its GitHub releases, and VLC's engine, straight from VideoLAN, so its
/// security fixes don't have to wait for a new WinVLC. Both are prepared in the background and used from the next start.
/// </summary>
public sealed class UpdateService
{
    public const string Home = "https://github.com/yaminichandrakj/WinVLC";
    private static readonly string Engines = Path.Combine(App.DataFolder, "engine");
    private static readonly string Bundled = Path.Combine(AppContext.BaseDirectory, "libvlc", "win-x64");
    private UpdateManager? _manager;
    private VelopackAsset? _app;
    private bool _restart;

    public static string AppVersion { get; } = Assembly.GetExecutingAssembly().GetName().Version!.ToString(3);
    public bool IsBusy { get; private set; }
    public string Status { get; private set; } = "";
    /// <summary>What a restart would bring, or null when there is nothing waiting.</summary>
    public string? Waiting { get; private set; }
    public event Action? Changed;

    /// <summary>Tests can say the built-in engine is older, to try a real download of the current one.</summary>
    private static Version BundledVersion => Version.Parse(Environment.GetEnvironmentVariable("WINVLC_ENGINE_IS") is { Length: > 0 } v ? v : FileVersionInfo.GetVersionInfo(Path.Combine(Bundled, "libvlc.dll")).FileVersion!);
    public static string EngineFolder => EnginePackage.Newest(Engines, BundledVersion)?.Folder ?? Bundled;
    public static Version EngineVersion => EnginePackage.Newest(Engines, BundledVersion)?.Version ?? BundledVersion;

    /// <summary>At most once a day, a little after opening so it never slows the start, and not on a metered connection.</summary>
    public async Task CheckDailyAsync()
    {
        if (!App.Settings.AutoUpdate || DateTime.UtcNow - App.Settings.LastUpdateCheck < TimeSpan.FromDays(1)) return;
        await Task.Delay(TimeSpan.FromSeconds(10));
        if (NetworkInformation.GetInternetConnectionProfile()?.GetConnectionCost().NetworkCostType != NetworkCostType.Unrestricted) return;
        await CheckAsync();
    }

    public async Task CheckAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        var problems = new List<string>();
        try { await UpdateAppAsync(); } catch (Exception e) { Log(e); problems.Add("WinVLC"); }
        try { await UpdateEngineAsync(); } catch (Exception e) { Log(e); problems.Add("VLC's engine"); }
        if (problems.Count == 0) { App.Settings.LastUpdateCheck = DateTime.UtcNow; App.SaveSettings(); }
        IsBusy = false;
        Say(problems.Count > 0 ? $"Couldn't update {string.Join(" or ", problems)}. Check your connection and try again." : Waiting is null ? "Everything is up to date" : $"{Waiting} is ready. Restart WinVLC to use it.");
    }

    private void Say(string status) { Status = status; Changed?.Invoke(); }

    private static void Log(Exception e)
    {
        try { File.AppendAllText(Path.Combine(App.DataFolder, "update.log"), $"{DateTime.Now:O} {e}\n\n"); } catch (IOException) { }
    }

    private async Task UpdateAppAsync()
    {
        _manager ??= new UpdateManager(new GithubSource(Home, null, false));
        if (!_manager.IsInstalled) return; // Running from a plain folder, which nothing can update.
        Say("Checking for a new WinVLC");
        var update = await _manager.CheckForUpdatesAsync();
        if (update is not null)
        {
            IProgress<int> shown = new Progress<int>(p => { if (IsBusy) Say($"Downloading WinVLC {update.TargetFullRelease.Version}, {p}%"); });
            await _manager.DownloadUpdatesAsync(update, shown.Report);
        }
        _app = update?.TargetFullRelease ?? _manager.UpdatePendingRestart;
        if (_app is not null) Waiting = $"WinVLC {_app.Version}";
    }

    private async Task UpdateEngineAsync()
    {
        Say("Checking for a new VLC engine");
        using var web = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
        web.DefaultRequestHeaders.UserAgent.ParseAdd("WinVLC");
        var current = EngineVersion;
        var latest = EnginePackage.ReadStatus(await web.GetStringAsync(EnginePackage.StatusAddress)) ?? throw new InvalidDataException("VideoLAN's answer has no version.");
        if (EnginePackage.Fits(latest, current))
        {
            var shown = new Progress<int>(p => { if (IsBusy) Say(p < 100 ? $"Downloading VLC engine {latest}, {p}%" : $"Checking VLC engine {latest}"); });
            await Task.Run(() => InstallEngineAsync(web, latest, shown));
            // Nothing to restart for when the engine hasn't been used yet.
            if (App.Player.Engine is not null) Waiting ??= $"VLC engine {latest}";
        }
        else if (App.Player.Engine is null) await Task.Run(RemoveOldEngines);
    }

    private static async Task InstallEngineAsync(HttpClient web, Version version, IProgress<int> progress)
    {
        var work = Path.Combine(Engines, "download");
        if (Directory.Exists(work)) Directory.Delete(work, true);
        Directory.CreateDirectory(work);
        try
        {
            var (zip, files, address) = (Path.Combine(work, "vlc.zip"), Path.Combine(work, "files"), EnginePackage.ZipAddress(version));
            var checksum = await web.GetStringAsync(address + ".sha256");
            using (var answer = await web.GetAsync(address, HttpCompletionOption.ResponseHeadersRead))
            {
                answer.EnsureSuccessStatusCode();
                var (size, done, shown) = (answer.Content.Headers.ContentLength ?? 0, 0L, -1);
                await using var from = await answer.Content.ReadAsStreamAsync();
                await using var to = File.Create(zip);
                var buffer = new byte[1 << 17];
                while (true)
                {
                    using var stalled = new CancellationTokenSource(TimeSpan.FromMinutes(1));
                    var read = await from.ReadAsync(buffer, stalled.Token);
                    if (read == 0) break;
                    await to.WriteAsync(buffer.AsMemory(0, read));
                    done += read;
                    if (size > 0 && (int)(done * 100 / size) is var percent && percent != shown) progress.Report(shown = percent);
                }
            }
            await using (var read = File.OpenRead(zip))
                if (!EnginePackage.Matches(await SHA256.HashDataAsync(read), checksum)) throw new InvalidDataException("The download doesn't match VideoLAN's checksum.");
            EnginePackage.Extract(zip, files);
            var unsigned = Directory.EnumerateFiles(files, "*", SearchOption.AllDirectories).Where(f => Path.GetExtension(f) is ".dll" or ".exe").FirstOrDefault(f => !Signature.IsVideoLan(f));
            if (unsigned is not null) throw new InvalidDataException($"{Path.GetFileName(unsigned)} isn't signed by VideoLAN.");
            await RunAsync(Path.Combine(files, "vlc-cache-gen.exe"), Path.Combine(files, "plugins"));
            // Try it in a process of its own, so an engine that doesn't work is never used.
            if (await RunAsync(Environment.ProcessPath!, "--check-engine", files) != 0) throw new InvalidDataException("The new engine didn't start.");
            var target = Path.Combine(Engines, version.ToString());
            if (Directory.Exists(target)) Directory.Delete(target, true);
            Directory.Move(files, target);
            EnginePackage.MarkReady(target);
        }
        finally { try { Directory.Delete(work, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
    }

    private static async Task<int> RunAsync(string program, params string[] arguments)
    {
        using var process = Process.Start(new ProcessStartInfo(program, arguments) { CreateNoWindow = true, UseShellExecute = false })!;
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        try { await process.WaitForExitAsync(limit.Token); return process.ExitCode; }
        catch (OperationCanceledException) { process.Kill(); return -1; }
    }

    private static void RemoveOldEngines()
    {
        if (!Directory.Exists(Engines) || OtherWindows()) return;
        var keep = EngineFolder;
        foreach (var folder in Directory.GetDirectories(Engines).Where(d => d != keep))
            try { Directory.Delete(folder, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static bool OtherWindows() => Process.GetProcessesByName("WinVLC").Length > 1;

    public void Restart()
    {
        if (_app is not null && OtherWindows()) { App.Window.ShowOsd("Close your other WinVLC windows first"); return; }
        _restart = true;
        App.Window.Close();
    }

    /// <summary>Last step of closing. Another open window would be closed by the installer, so the last window to close installs what is waiting.</summary>
    public void Finish()
    {
        if (!OtherWindows())
            try
            {
                _manager ??= new UpdateManager(new GithubSource(Home, null, false));
                if (_manager.IsInstalled && (_app ?? _manager.UpdatePendingRestart) is { } ready) { _manager.WaitExitThenApplyUpdates(ready, silent: true, restart: _restart); return; }
            }
            catch (Exception e) { Log(e); }
        if (_restart) Process.Start(Environment.ProcessPath!);
    }
}
