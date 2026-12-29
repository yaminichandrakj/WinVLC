namespace WinVLC.Core;

public enum Command
{
    PlayPause, Stop, Next, Previous, FullScreen, Leave, Mute, VolumeUp, VolumeDown,
    Back3, Forward3, Back5, Forward5, Back10, Forward10, Forward30, Back60, Forward60, Back300, Forward300,
    Faster, Slower, FasterFine, SlowerFine, NormalSpeed, NextFrame, NextSubtitle, NextAudio, AspectRatio, Crop,
    SubtitleEarlier, SubtitleLater, AudioEarlier, AudioLater, Snapshot, NextChapter, PreviousChapter,
    Repeat, Shuffle, LoopAB, Record, OpenFile, OpenFolder, OpenNetwork, Effects, Sync, Info, Convert, Stream, Settings, Queue, MiniPlayer, GoTo, AlwaysOnTop, Quit,
}

/// <summary>VLC's default Windows shortcuts, plus Left and Right for 5 seconds. Keys are "Ctrl+Shift+Alt+Name" in that modifier order.</summary>
public static class TimeInput
{
    /// <summary>Reads "90", "1:30" or "1:02:03" as milliseconds; null when it is not a time.</summary>
    public static long? Parse(string text)
    {
        var parts = text.Trim().Split(':');
        if (parts.Length > 3) return null;
        long seconds = 0;
        foreach (var p in parts) { if (!int.TryParse(p, System.Globalization.NumberStyles.None, null, out var n)) return null; seconds = seconds * 60 + n; }
        return seconds * 1000;
    }
}

public static class ShortcutMap
{
    public static readonly IReadOnlyDictionary<string, Command> Defaults = new Dictionary<string, Command>
    {
        ["Space"] = Command.PlayPause, ["S"] = Command.Stop, ["N"] = Command.Next, ["P"] = Command.Previous,
        ["F"] = Command.FullScreen, ["F11"] = Command.FullScreen, ["Escape"] = Command.Leave, ["M"] = Command.Mute,
        ["Ctrl+Up"] = Command.VolumeUp, ["Ctrl+Down"] = Command.VolumeDown,
        ["Left"] = Command.Back5, ["Right"] = Command.Forward5,
        ["Shift+Left"] = Command.Back3, ["Shift+Right"] = Command.Forward3,
        ["Alt+Left"] = Command.Back10, ["Alt+Right"] = Command.Forward10,
        ["Ctrl+Left"] = Command.Back60, ["Ctrl+Right"] = Command.Forward60,
        ["Ctrl+Alt+Left"] = Command.Back300, ["Ctrl+Alt+Right"] = Command.Forward300,
        ["Shift+Plus"] = Command.Faster, ["Add"] = Command.Faster, ["Minus"] = Command.Slower, ["Subtract"] = Command.Slower,
        ["]"] = Command.FasterFine, ["["] = Command.SlowerFine, ["Plus"] = Command.NormalSpeed,
        ["E"] = Command.NextFrame, ["V"] = Command.NextSubtitle, ["B"] = Command.NextAudio, ["A"] = Command.AspectRatio, ["C"] = Command.Crop,
        ["G"] = Command.SubtitleEarlier, ["H"] = Command.SubtitleLater, ["J"] = Command.AudioEarlier, ["K"] = Command.AudioLater,
        ["Shift+S"] = Command.Snapshot, ["Shift+N"] = Command.NextChapter, ["Shift+P"] = Command.PreviousChapter,
        ["L"] = Command.Repeat, ["R"] = Command.Shuffle, ["Shift+L"] = Command.LoopAB, ["Shift+R"] = Command.Record,
        ["Ctrl+O"] = Command.OpenFile, ["Ctrl+F"] = Command.OpenFolder, ["Ctrl+N"] = Command.OpenNetwork,
        ["Ctrl+E"] = Command.Effects, ["Ctrl+I"] = Command.Info, ["Ctrl+J"] = Command.Info, ["Ctrl+R"] = Command.Convert,
        ["Ctrl+S"] = Command.Stream, ["Ctrl+P"] = Command.Settings, ["Ctrl+L"] = Command.Queue, ["Ctrl+H"] = Command.MiniPlayer, ["Ctrl+T"] = Command.GoTo, ["Ctrl+B"] = Command.GoTo, ["Ctrl+Q"] = Command.Quit,
    };

    public static string Combine(string key, bool ctrl, bool shift, bool alt) => (ctrl ? "Ctrl+" : "") + (shift ? "Shift+" : "") + (alt ? "Alt+" : "") + key;

    /// <summary>A changed command loses its default keys, and a key taken by a change no longer does its old job.</summary>
    public static Command? Find(string key, bool ctrl, bool shift, bool alt, IReadOnlyDictionary<string, string>? changes = null)
    {
        var full = Combine(key, ctrl, shift, alt);
        if (changes is not null)
            foreach (var (name, keys) in changes)
                if (keys == full && Enum.TryParse<Command>(name, out var changed)) return changed;
        return Defaults.TryGetValue(full, out var c) && changes?.ContainsKey(c.ToString()) != true ? c : null;
    }

    public static string KeysFor(Command c, IReadOnlyDictionary<string, string> changes)
        => changes.TryGetValue(c.ToString(), out var k) ? k : string.Join(" or ", Defaults.Where(d => d.Value == c).Select(d => d.Key));
}
