using LibVLCSharp.Shared;
using LibVLCSharp.Shared.Structures;
using WinVLC.Core;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;

namespace WinVLC.Controls;

public sealed partial class TimeText : IValueConverter
{
    public static string Format(double ms) { var t = TimeSpan.FromMilliseconds(Math.Max(0, ms)); return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t:mm\\:ss}" : $"{t:m\\:ss}"; }
    public object Convert(object value, Type targetType, object parameter, string language) => Format((double)value);
    public object ConvertBack(object value, Type targetType, object parameter, string language) => throw new NotSupportedException();
}

public sealed partial class ControlBar : UserControl
{
    private readonly DispatcherTimer _seekTimer = new() { Interval = TimeSpan.FromMilliseconds(80) };
    private bool _updating;
    private int _openFlyouts;

    /// <summary>True while a menu is open or the user is dragging, when hiding the bar would be rude.</summary>
    public bool IsBusy => _openFlyouts > 0 || _seekTimer.IsEnabled;

    public ControlBar()
    {
        InitializeComponent();
        Seek.ThumbToolTipValueConverter = new TimeText();
        // Dragging fires many changes a second; sending each to the engine would stutter.
        _seekTimer.Tick += (_, _) => { _seekTimer.Stop(); App.Player.Seek((long)Seek.Value); };
    }

    public void Attach()
    {
        App.Player.TimeChanged += OnTime;
        App.Player.StateChanged += Refresh;
        App.Player.MediaChanged += () =>
        {
            var path = App.Player.CurrentPath!;
            NowTitle.Text = path.Contains("://") ? path : System.IO.Path.GetFileNameWithoutExtension(path);
            NowPlaying.Visibility = Visibility.Visible;
        };
        Refresh();
    }

    public void Refresh()
    {
        var p = App.Player.Player;
        var volume = Math.Max(0, p?.Volume ?? App.Settings.Volume);
        PlayIcon.Glyph = App.Player.IsPlaying ? "\uF8AE" : "\uF5B0";
        ShuffleButton.IsChecked = App.Player.Queue.Shuffle;
        RepeatIcon.Glyph = App.Player.Queue.Repeat switch { RepeatMode.One => "\uE8ED", RepeatMode.All => "\uE8EE", _ => "\uF5E7" };
        _updating = true;
        Volume.Value = volume;
        _updating = false;
        VolumeText.Text = $"{volume}%";
        VolumeIcon.Glyph = p is { Mute: true } || volume == 0 ? "\uE74F" : "\uE767";
        Seek.IsEnabled = p is { IsSeekable: true };
    }

    public void SetCompact(bool compact)
    {
        var v = compact ? Visibility.Collapsed : Visibility.Visible;
        ShuffleButton.Visibility = RepeatButton.Visibility = BackButton.Visibility = ForwardButton.Visibility = SpeedButton.Visibility = VolumeButton.Visibility = v;
        NowPlaying.Visibility = compact || App.Player.CurrentPath is null ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Over video the bar floats as a dark glass card, so it stays readable on bright pictures.</summary>
    public void SetOverVideo(bool on)
    {
        Plain.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        Glass.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        Panel.Margin = on ? new Thickness(12, 0, 12, 12) : default;
    }

    public void SetCursorHidden(UIElement root, bool hidden) => CursorHelper.Set(root, hidden);

    private long _time, _length, _shownSecond = -1, _shownLength = -1;
    private bool _awake = true;

    /// <summary>While the bar is hidden it does no work at all; it catches up the moment it returns.</summary>
    public void SetAwake(bool awake)
    {
        if (_awake == awake) return;
        _awake = awake;
        if (awake) { _shownSecond = -1; OnTime(_time, _length); }
    }

    private void OnTime(long time, long length)
    {
        (_time, _length) = (time, length);
        // Once a second is all the eye can follow here; every redraw costs processor time.
        if (!_awake || (time / 1000 == _shownSecond && length == _shownLength)) return;
        (_shownSecond, _shownLength) = (time / 1000, length);
        Elapsed.Text = TimeText.Format(time);
        Total.Text = TimeText.Format(length);
        if (_seekTimer.IsEnabled) return;
        _updating = true;
        Seek.Maximum = Math.Max(1, length);
        Seek.Value = time;
        _updating = false;
    }

    private void OnSeek(object sender, RangeBaseValueChangedEventArgs e) { if (_updating) return; _seekTimer.Stop(); _seekTimer.Start(); }
    private void OnVolume(object sender, RangeBaseValueChangedEventArgs e) { if (_updating) return; if (App.Player.Player is { } p) p.Volume = (int)e.NewValue; else App.Settings.Volume = (int)e.NewValue; VolumeText.Text = $"{(int)e.NewValue}%"; }
    private void OnNowPlaying(object sender, RoutedEventArgs e) => App.Window.Watch(!App.Window.Watching);
    private void OnCommand(object sender, RoutedEventArgs e) => App.Window.Run(Enum.Parse<Command>((string)((FrameworkElement)sender).Tag));
    private void OnFlyout(object? sender, object e) { _openFlyouts++; App.Window.ShowChrome(true); }
    private void OnFlyoutClosed(object? sender, object e) { _openFlyouts--; App.Window.ShowChrome(true); }

    private void OnTracksOpening(object sender, object e)
    {
        TrackMenu.Items.Clear();
        if (App.Player.Player is not { } p) { TrackMenu.Items.Add(new MenuFlyoutItem { Text = "Nothing is playing", IsEnabled = false }); return; }
        AddTracks("Subtitles", p.SpuDescription, p.Spu, id => p.SetSpu(id));
        Add(TrackMenu.Items, "Add subtitle file…", async () => await App.Window.OpenFilesAsync());
        TrackMenu.Items.Add(new MenuFlyoutSeparator());
        AddTracks("Audio", p.AudioTrackDescription, p.AudioTrack, id => p.SetAudioTrack(id));
    }

    private void AddTracks(string heading, TrackDescription[] tracks, int current, Action<int> choose)
    {
        TrackMenu.Items.Add(new MenuFlyoutItem { Text = heading, IsEnabled = false });
        if (tracks.Length == 0) TrackMenu.Items.Add(new MenuFlyoutItem { Text = "None in this file", IsEnabled = false });
        foreach (var t in tracks)
        {
            var item = new RadioMenuFlyoutItem { Text = t.Id == -1 ? "Off" : t.Name, GroupName = heading, IsChecked = t.Id == current };
            item.Click += (_, _) => choose(t.Id);
            TrackMenu.Items.Add(item);
        }
    }

    private void OnSpeedOpening(object sender, object e)
    {
        SpeedMenu.Items.Clear();
        foreach (var rate in new[] { 0.25f, 0.5f, 0.75f, 1f, 1.25f, 1.5f, 1.75f, 2f, 3f, 4f })
        {
            var item = new RadioMenuFlyoutItem { Text = rate == 1 ? "Normal" : $"{rate:0.##}×", GroupName = "Speed", IsChecked = Math.Abs((App.Player.Player?.Rate ?? 1) - rate) < 0.01 };
            item.Click += (_, _) => App.Player.SetRate(rate);
            SpeedMenu.Items.Add(item);
        }
    }

    private void OnMoreOpening(object sender, object e)
    {
        MoreMenu.Items.Clear();
        Add(MoreMenu.Items, "Open files…", () => App.Window.Run(Command.OpenFile), "Ctrl+O");
        Add(MoreMenu.Items, "Open folder…", () => App.Window.Run(Command.OpenFolder), "Ctrl+F");
        MoreMenu.Items.Add(new MenuFlyoutSeparator());
        if (App.Player.Player is { } p)
        {
        AddSub("Chapter", p.FullChapterDescriptions(-1).Select((c, i) => (c.Name ?? $"Chapter {i + 1}", i == p.Chapter, (Action)(() => p.Chapter = i))));
        AddSub("Title", p.TitleDescription.Select(t => (t.Name ?? $"Title {t.Id}", t.Id == p.Title, (Action)(() => p.Title = t.Id))));
        AddSub("Video track", p.VideoTrackDescription.Select(t => (t.Id == -1 ? "Off" : t.Name, t.Id == p.VideoTrack, (Action)(() => p.SetVideoTrack(t.Id)))));
        AddSub("Zoom", new[] { ("Fit window", 0f), ("Quarter", 0.25f), ("Half", 0.5f), ("Original", 1f), ("Double", 2f) }.Select(z => (z.Item1, Math.Abs(p.Scale - z.Item2) < 0.01, (Action)(() => p.Scale = z.Item2))));
        AddSub("Stereo mode", new[] { ("Stereo", AudioOutputChannel.Stereo), ("Reverse stereo", AudioOutputChannel.RStereo), ("Left", AudioOutputChannel.Left), ("Right", AudioOutputChannel.Right), ("Dolby Surround", AudioOutputChannel.Dolbys) }.Select(c => (c.Item1, p.Channel == c.Item2, (Action)(() => p.SetChannel(c.Item2)))));
        AddSub("Audio device", p.AudioOutputDeviceEnum.Select(d => (d.Description, d.DeviceIdentifier == p.OutputDevice, (Action)(() => p.SetOutputDevice(d.DeviceIdentifier)))));
        }
        foreach (var (text, command, keys) in new[] { ("Effects and equalizer", Command.Effects, "Ctrl+E"), ("Audio and subtitle sync", Command.Sync, ""), ("Go to time and bookmarks", Command.GoTo, "Ctrl+T"), ("Media information", Command.Info, "Ctrl+I"), ("Convert or save…", Command.Convert, "Ctrl+R"), ("Stream on your network…", Command.Stream, "Ctrl+S"), ("Record", Command.Record, "Shift+R") })
            Add(MoreMenu.Items, text, () => App.Window.Run(command), keys);
        MoreMenu.Items.Add(new MenuFlyoutSeparator());
        MoreMenu.Items.Add(CastMenu());
        Add(MoreMenu.Items, "Open in VLC", () => App.Window.OpenInVlc());
        MoreMenu.Items.Add(new MenuFlyoutSeparator());
        Add(MoreMenu.Items, "Next frame", () => App.Window.Run(Command.NextFrame), "E");
        Add(MoreMenu.Items, "Loop a section (A–B)", () => App.Window.Run(Command.LoopAB), "Shift+L");
        Add(MoreMenu.Items, "Take snapshot", () => App.Window.Run(Command.Snapshot), "Shift+S");
        Add(MoreMenu.Items, "Always on top", () => App.Window.Run(Command.AlwaysOnTop));
        Add(MoreMenu.Items, "Aspect ratio", () => App.Window.Run(Command.AspectRatio), "A");
        Add(MoreMenu.Items, "Crop", () => App.Window.Run(Command.Crop), "C");
    }

    private IReadOnlyList<CastDevice> _devices = [];

    /// <summary>Searches the network for cast devices only after the user asks.</summary>
    private MenuFlyoutSubItem CastMenu()
    {
        var sub = new MenuFlyoutSubItem { Text = "Cast to device" };
        if (_devices.Count > 0)
        {
            Pick("This PC", null);
            foreach (var d in _devices) Pick(d.Name, d);
            sub.Items.Add(new MenuFlyoutSeparator());
        }
        Add(sub.Items, "Look for devices", async () =>
        {
            App.Window.ShowOsd("Looking for devices");
            _devices = await CastFinder.FindAsync(TimeSpan.FromSeconds(3));
            if (_devices.Count == 0) { App.Window.ShowOsd("No devices found. Check that they are on the same network"); return; }
            var found = new MenuFlyout { Placement = FlyoutPlacementMode.Top };
            foreach (var d in _devices) Add(found.Items, d.Name, () => Cast(d));
            found.Opened += OnFlyout; found.Closed += OnFlyoutClosed;
            found.ShowAt(MoreButton);
        });
        return sub;

        void Pick(string name, CastDevice? device)
        {
            var item = new RadioMenuFlyoutItem { Text = name, GroupName = "Cast", IsChecked = App.Player.CastTo?.Id == device?.Id };
            item.Click += (_, _) => Cast(device);
            sub.Items.Add(item);
        }
    }

    private static void Cast(CastDevice? device)
    {
        App.Player.Cast(device);
        App.Window.ShowOsd(device is null ? "Playing on this PC" : $"Casting to {device.Name}");
    }

    private static void Add(IList<MenuFlyoutItemBase> items, string text, Action run, string keys = "")
    {
        var item = new MenuFlyoutItem { Text = text, KeyboardAcceleratorTextOverride = keys };
        item.Click += (_, _) => run();
        items.Add(item);
    }

    private void AddSub(string text, IEnumerable<(string Name, bool On, Action Pick)> choices)
    {
        var sub = new MenuFlyoutSubItem { Text = text };
        foreach (var (name, on, pick) in choices)
        {
            var item = new RadioMenuFlyoutItem { Text = name, GroupName = text, IsChecked = on };
            item.Click += (_, _) => pick();
            sub.Items.Add(item);
        }
        if (sub.Items.Count > 0) MoreMenu.Items.Add(sub);
    }
}

/// <summary>The cursor property is protected on UIElement, so it is reached by reflection once.</summary>
internal static class CursorHelper
{
    private static readonly System.Reflection.PropertyInfo Property = typeof(UIElement).GetProperty("ProtectedCursor", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
    private static InputCursor? _hidden;
    public static void Set(UIElement element, bool hidden)
    {
        if (!hidden) { Property.SetValue(element, null); return; }
        _hidden ??= InputSystemCursor.Create(InputSystemCursorShape.Arrow);
        _hidden.Dispose(); // A disposed cursor draws nothing, which is how WinUI hides the pointer.
        Property.SetValue(element, _hidden);
    }
}
