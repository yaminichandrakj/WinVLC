using LibVLCSharp.Shared;
using LibVLCSharp.Shared.Structures;
using WinVLC.Core;
using Microsoft.UI.Dispatching;

namespace WinVLC.Services;

/// <summary>
/// Owns the one engine and player. Engine events arrive on engine threads, where calling back into
/// the engine can deadlock, so every event is posted to the interface thread first.
/// </summary>
public sealed class PlayerService(DispatcherQueue ui, ResumeStore resume) : IDisposable
{
    private long _lastSaved;
    private long _resumeAt;
    private bool _ending;
    private bool _disposed;
    private bool _progressed;
    private long _lastPosted = -1000;
    private string? _streamTarget;

    public LibVLC? Engine { get; private set; }
    public MediaPlayer? Player { get; private set; }
    public PlayQueue Queue { get; } = new();
    public bool ResumePlayback { get; set; } = true;
    public Equalizer? Equalizer { get; private set; }
    public long LoopStart { get; private set; } = -1;
    public long LoopEnd { get; private set; } = -1;
    public string? CurrentPath { get; private set; }
    public bool IsPlaying => Player?.IsPlaying ?? false;

    public event Action? MediaChanged;
    public event Action? StateChanged;
    public event Action<long, long>? TimeChanged;
    public event Action? TracksChanged;
    public event Action<string>? Failed;
    public event Action? Finished;
    /// <summary>Raised when something should play before the engine has been started.</summary>
    public event Action? EngineNeeded;
    public event Action<long>? Resumed;

    private static bool _loaded;
    /// <summary>Loads the bundled engine, or a newer one that was downloaded from VideoLAN.</summary>
    public static void LoadEngine() { if (_loaded) return; LibVLCSharp.Shared.Core.Initialize(UpdateService.EngineFolder); _loaded = true; }

    /// <summary>The device to play on instead of this PC. Changing it carries on from the same place.</summary>
    private long _castFrom;
    public CastDevice? CastTo { get; private set; }
    public void Cast(CastDevice? device)
    {
        var at = Player?.Time ?? 0;
        CastTo = device;
        if (CurrentPath is null) return;
        _castFrom = at;
        PlayCurrent();
    }

    public MediaPlayer Start(string[] options)
    {
        LoadEngine();
        Engine = new LibVLC(enableDebugLogs: false, options);
        Player = new MediaPlayer(Engine) { EnableHardwareDecoding = true };
        Player.Playing += (_, _) => Post(OnPlaying);
        Player.Paused += (_, _) => Post(() => StateChanged?.Invoke());
        Player.Stopped += (_, _) => Post(() => StateChanged?.Invoke());
        Player.EndReached += (_, _) => Post(OnEnded);
        Player.EncounteredError += (_, _) => Post(OnError);
        Player.TimeChanged += (_, e) =>
        {
            // Only pass on what the interface can use: ten updates a second, or each one while looping a section.
            var t = e.Time;
            if (LoopEnd < 0 && Math.Abs(t - _lastPosted) < 100) return;
            _lastPosted = t;
            Post(() => OnTime(t));
        };
        Player.ESAdded += (_, _) => Post(() => TracksChanged?.Invoke());
        return Player;
    }

    public void PlayAll(IEnumerable<string> items, int start = 0)
    {
        Queue.Load(items, start);
        PlayCurrent();
    }

    public void JumpTo(int index) { Queue.JumpTo(index); PlayCurrent(); }

    public void PlayCurrent()
    {
        if (Queue.Current is not { } path) return;
        if (Engine is null || Player is null) { EngineNeeded?.Invoke(); return; }
        SavePosition();
        var isFile = !path.Contains("://");
        if (isFile && !File.Exists(path)) { CurrentPath = path; MediaChanged?.Invoke(); Fail($"Can't find {System.IO.Path.GetFileName(path)}. It may have been moved or deleted."); return; }
        ClearLoop();
        _ending = _progressed = false;
        CurrentPath = path;
        _resumeAt = ResumePlayback && isFile ? resume.Get(path) : 0;
        using var media = new Media(Engine, path, isFile ? FromType.FromPath : FromType.FromLocation);
        if (_streamTarget is { } target) { media.AddOption(SoutBuilder.ShowAndSave(target)); media.AddOption(":sout-all"); }
        // Starting at the right place, instead of jumping there, saves the device from connecting twice.
        if (_castFrom > 0) { media.AddOption(FormattableString.Invariant($":start-time={_castFrom / 1000.0}")); _castFrom = _resumeAt = 0; }
        if (CastTo is { } device) foreach (var o in device.Options) media.AddOption(o);
        Player.Play(media);
        MediaChanged?.Invoke();
    }

    /// <summary>Returns true when recording has started, false when it has stopped.</summary>
    public bool ToggleStreamRecording(string target)
    {
        _streamTarget = _streamTarget is null ? target : null;
        PlayCurrent();
        return _streamTarget is not null;
    }

    public void TogglePlay()
    {
        if (Player is null) { PlayCurrent(); return; }
        if (Player.State is VLCState.Ended or VLCState.Stopped or VLCState.Error or VLCState.NothingSpecial) PlayCurrent();
        else Player.Pause();
    }

    public void Stop() { SavePosition(); Player?.Stop(); }
    public void Next() { if (Queue.Next(auto: false) is not null) PlayCurrent(); }

    public void Previous()
    {
        if (Player is { Time: > 5000 }) { Seek(0); return; }
        if (Queue.Previous() is not null) PlayCurrent();
    }

    public void Seek(long ms)
    {
        if (Player is not { IsSeekable: true } p) return;
        _target = p.Time = Math.Clamp(ms, 0, Math.Max(0, p.Length - 500));
        _targetUntil = Environment.TickCount64 + 700;
        TimeChanged?.Invoke(_target, p.Length);
    }

    // The engine takes a moment to arrive, and reports nothing while paused, so skips add up from where the last one was going.
    private long _target = -1, _targetUntil;
    private bool Arriving => _target >= 0 && Environment.TickCount64 < _targetUntil;
    public void SeekBy(long ms) { if (Player is { } p) Seek((Arriving || (_target >= 0 && !IsPlaying) ? _target : p.Time) + ms); }
    public void SetRate(float rate) { Player?.SetRate(Math.Clamp(rate, 0.25f, 4f)); StateChanged?.Invoke(); }

    /// <summary>First press marks A, second marks B and starts looping, third clears.</summary>
    public string CycleLoop()
    {
        if (Player is null) return "";
        if (LoopStart < 0) { LoopStart = Player.Time; return "Loop start set"; }
        if (LoopEnd < 0 && Player.Time > LoopStart + 200) { LoopEnd = Player.Time; Seek(LoopStart); return "Looping"; }
        ClearLoop();
        return "Loop off";
    }

    public string? Snapshot()
    {
        if (Player is null || CurrentPath is null) return null;
        var folder = App.OutputFolder(Environment.SpecialFolder.MyPictures);
        Directory.CreateDirectory(folder);
        var file = System.IO.Path.Combine(folder, $"snapshot-{DateTime.Now:yyyyMMdd-HHmmss-fff}.png");
        return Player.TakeSnapshot(0, file, 0, 0) ? file : null;
    }

    public void UseEqualizer(Equalizer? equalizer)
    {
        Equalizer = equalizer;
        if (equalizer is null) Player?.UnsetEqualizer(); else Player?.SetEqualizer(equalizer);
    }

    public void SavePosition()
    {
        if (_ending || CurrentPath is null || CurrentPath.Contains("://") || Player is not { Length: > 0 } p || p.Time <= 0) return;
        resume.Update(CurrentPath, p.Time, p.Length);
    }

    public void Dispose()
    {
        Trace("save"); SavePosition();
        // Engine messages already queued for the interface must not reach a freed player.
        _disposed = true;
        var (player, engine) = (Player, Engine);
        Player = null; Engine = null;
        Trace("stop"); player?.Stop();
        Trace("player"); player?.Dispose();
        Trace("engine"); engine?.Dispose();
        Trace("done");
    }

    private void Post(Action action) => ui.TryEnqueue(() => { if (!_disposed) action(); });

    public static void Trace(string step)
    {
        if (Environment.GetEnvironmentVariable("WINVLC_TRACE") is { Length: > 0 } f) File.AppendAllText(f, $"{DateTime.Now:ss.fff} {step} thread {Environment.CurrentManagedThreadId}\n");
    }

    private void ClearLoop() { LoopStart = -1; LoopEnd = -1; }

    private void OnPlaying()
    {
        _target = -1;
        if (_resumeAt > 0) { var at = _resumeAt; _resumeAt = 0; Seek(at); Resumed?.Invoke(at); }
        StateChanged?.Invoke();
        TracksChanged?.Invoke();
    }

    private void OnTime(long time)
    {
        if (Player is null) return;
        _progressed |= time > 0;
        if (Arriving) { if (Math.Abs(time - _target) > 1500) return; } else _target = -1;
        if (LoopEnd > 0 && time >= LoopEnd) { Seek(LoopStart); return; }
        if (Math.Abs(time - _lastSaved) > 15_000) { _lastSaved = time; SavePosition(); }
        TimeChanged?.Invoke(time, Player.Length);
    }

    private void OnEnded()
    {
        _ending = true;
        // A web page or playlist address ends at once and leaves the real streams as sub-items.
        using (var media = Player?.Media)
        using (var subs = media?.SubItems)
        {
            if (subs is { Count: > 0 }) { PlayAll([.. subs.Select(m => m.Mrl)]); return; }
        }
        // Damaged files often "finish" at once without an error; say so instead of skipping silently.
        if (!_progressed && CurrentPath?.Contains("://") == false) { OnError(); return; }
        if (CurrentPath is { } done && !done.Contains("://")) resume.Update(done, 0, 0);
        if (Queue.Next(auto: true) is not null) PlayCurrent(); else { StateChanged?.Invoke(); Finished?.Invoke(); }
    }

    private void OnError() => Fail($"Can't play {System.IO.Path.GetFileName(CurrentPath)}. The file may be damaged or unsupported.");

    private void Fail(string message)
    {
        _ending = true;
        Failed?.Invoke(message);
        // Repeat-one would retry the same broken item forever, so failures always move on, and never wrap.
        var last = Queue.CurrentIndex == Queue.Items.Count - 1;
        if (!last && Queue.Next(auto: false) is not null) PlayCurrent(); else StateChanged?.Invoke();
    }
}
