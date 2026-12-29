using LibVLCSharp.Shared;
using WinVLC.Core;
using Microsoft.UI.Dispatching;

namespace WinVLC.Services;

/// <summary>Conversions, streams and clips run on their own player, so watching is never interrupted.</summary>
public sealed class JobService(DispatcherQueue ui)
{
    private readonly List<MediaPlayer> _running = [];
    public bool IsBusy => _running.Count > 0;

    public Action Run(string source, IEnumerable<string> options, Action<double> progress, Action<bool> done)
    {
        var engine = App.Player.Engine ?? throw new InvalidOperationException("The engine is not ready.");
        var player = new MediaPlayer(engine) { EnableHardwareDecoding = false };
        using var media = new Media(engine, source, source.Contains("://") ? FromType.FromLocation : FromType.FromPath);
        foreach (var o in options) media.AddOption(o);
        var finished = false;
        void Finish(bool ok) => ui.TryEnqueue(() =>
        {
            if (finished) return;
            finished = true;
            _running.Remove(player);
            Task.Run(() => { player.Stop(); player.Dispose(); }).ContinueWith(_ => ui.TryEnqueue(() => done(ok)));
        });
        player.PositionChanged += (_, e) => { var p = e.Position; ui.TryEnqueue(() => { if (!finished) progress(p); }); };
        player.EndReached += (_, _) => Finish(true);
        player.EncounteredError += (_, _) => Finish(false);
        _running.Add(player);
        player.Play(media);
        return () => Finish(false);
    }

    public void StopAll() { foreach (var p in _running) { p.Stop(); p.Dispose(); } _running.Clear(); }
}
