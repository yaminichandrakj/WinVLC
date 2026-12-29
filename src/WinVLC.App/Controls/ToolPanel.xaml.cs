using LibVLCSharp.Shared;
using WinVLC.Core;
using WinVLC.Pages;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.Storage.Pickers;

namespace WinVLC.Controls;

public sealed partial class ToolPanel : UserControl
{
    private static readonly string[] Bands = ["60 Hz", "170 Hz", "310 Hz", "600 Hz", "1 kHz", "3 kHz", "6 kHz", "12 kHz", "14 kHz", "16 kHz"];
    private readonly Dictionary<VideoAdjustOption, double> _adjust = [];
    private readonly DispatcherTimer _infoTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private Action? _cancelJob, _cancelStream;
    private uint _preset;
    private bool _eqOn;
    private Action? _refreshInfo;

    public ToolPanel() { InitializeComponent(); _infoTimer.Tick += (_, _) => _refreshInfo?.Invoke(); }

    public void Open(Command tool)
    {
        _infoTimer.Stop();
        Body.Children.Clear();
        Visibility = Visibility.Visible;
        switch (tool)
        {
            case Command.Effects: Heading.Text = "Effects"; Equalizer(); Picture(); break;
            case Command.Sync: Heading.Text = "Sync"; Sync(); break;
            case Command.Info: Heading.Text = "Media information"; Info(); break;
            case Command.GoTo: Heading.Text = "Go to"; GoTo(); break;
            case Command.Convert: Heading.Text = "Convert or save"; ConvertTool(); break;
            case Command.Stream: Heading.Text = "Stream on your network"; StreamTool(); break;
        }
    }

    public void Close() { _infoTimer.Stop(); Visibility = Visibility.Collapsed; }
    private void OnClose(object sender, RoutedEventArgs e) => Close();

    // ---- Small builders ----
    private void Title(string text) => Body.Children.Add(new TextBlock { Text = text, Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"], Margin = new(0, 8, 0, 0) });
    private void Note(string text) => Body.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Opacity = 0.75, Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"] });
    private Button Button(string text, Action click, bool accent = false)
    {
        var b = new Button { Content = text };
        if (accent) b.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
        b.Click += (_, _) => click();
        Body.Children.Add(b);
        return b;
    }
    private Slider Slide(string label, double min, double max, double step, double value, string unit, Action<double> changed)
    {
        var grid = new Grid { ColumnSpacing = 12 };
        grid.ColumnDefinitions.Add(new() { Width = new(96) }); grid.ColumnDefinitions.Add(new()); grid.ColumnDefinitions.Add(new() { Width = new(64) });
        var text = new TextBlock { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
        var slider = new Slider { Minimum = min, Maximum = max, StepFrequency = step, Value = value };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(slider, label);
        void Write() => text.Text = $"{slider.Value:0.##}{unit}";
        Write();
        slider.ValueChanged += (_, _) => { Write(); changed(slider.Value); };
        Grid.SetColumn(slider, 1); Grid.SetColumn(text, 2);
        grid.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center }); grid.Children.Add(slider); grid.Children.Add(text);
        Body.Children.Add(grid);
        return slider;
    }

    // ---- Effects ----
    private void Equalizer()
    {
        var eq = App.Player.Equalizer ?? new Equalizer(_preset);
        var on = new ToggleSwitch { Header = "Equalizer", IsOn = _eqOn };
        var presets = new ComboBox { Header = "Preset", HorizontalAlignment = HorizontalAlignment.Stretch };
        for (uint i = 0; i < eq.PresetCount; i++) presets.Items.Add(eq.PresetName(i));
        presets.SelectedIndex = (int)_preset;
        Body.Children.Add(on); Body.Children.Add(presets);
        var loading = false;
        void Apply() { if (!loading) App.Player.UseEqualizer(_eqOn ? eq : null); }
        var preamp = Slide("Preamp", -20, 20, 0.5, eq.Preamp, " dB", v => { eq.SetPreamp((float)v); Apply(); });
        var sliders = new Slider[eq.BandCount];
        for (uint i = 0; i < eq.BandCount; i++) { var band = i; sliders[i] = Slide(Bands[i], -20, 20, 0.5, eq.Amp(band), " dB", v => { eq.SetAmp((float)v, band); Apply(); }); }
        on.Toggled += (_, _) => { _eqOn = on.IsOn; Apply(); };
        presets.SelectionChanged += (_, _) =>
        {
            _preset = (uint)presets.SelectedIndex;
            eq = new Equalizer(_preset);
            loading = true;
            preamp.Value = eq.Preamp;
            for (uint i = 0; i < sliders.Length; i++) sliders[i].Value = eq.Amp(i);
            loading = false;
            Apply();
        };
    }

    private void Picture()
    {
        Title("Picture");
        var sliders = new List<(Slider S, double Default)>();
        void Add(string label, VideoAdjustOption option, double min, double max, double standard)
            => sliders.Add((Slide(label, min, max, option == VideoAdjustOption.Hue ? 1 : 0.01, _adjust.GetValueOrDefault(option, standard), "", v =>
            {
                _adjust[option] = v;
                App.Player.Player?.SetAdjustInt(VideoAdjustOption.Enable, 1);
                App.Player.Player?.SetAdjustFloat(option, (float)v);
            }), standard));
        Add("Brightness", VideoAdjustOption.Brightness, 0, 2, 1);
        Add("Contrast", VideoAdjustOption.Contrast, 0, 2, 1);
        Add("Saturation", VideoAdjustOption.Saturation, 0, 3, 1);
        Add("Gamma", VideoAdjustOption.Gamma, 0.01, 10, 1);
        Add("Hue", VideoAdjustOption.Hue, -180, 180, 0);
        Button("Reset picture", () => { foreach (var (s, d) in sliders) s.Value = d; App.Player.Player?.SetAdjustInt(VideoAdjustOption.Enable, 0); });
        var deinterlace = new ComboBox { Header = "Deinterlace", HorizontalAlignment = HorizontalAlignment.Stretch, SelectedIndex = -1, PlaceholderText = "Automatic" };
        foreach (var mode in new[] { "Off", "blend", "bob", "discard", "linear", "mean", "x", "yadif", "yadif2x" }) deinterlace.Items.Add(mode);
        deinterlace.SelectionChanged += (_, _) => App.Player.Player?.SetDeinterlace(deinterlace.SelectedIndex <= 0 ? null : (string)deinterlace.SelectedItem);
        Body.Children.Add(deinterlace);
        Note("Rotate, sharpen, wall and other filters, plus compressor and spatial audio, are in Settings: search for the effect's name.");
    }

    private void GoTo()
    {
        var box = new TextBox { Header = "Time", PlaceholderText = "1:02:03 or seconds" };
        Body.Children.Add(box);
        void Go() { if (TimeInput.Parse(box.Text) is { } t) App.Player.Seek(t); else App.Window.ShowOsd("That is not a time"); }
        box.KeyDown += (_, e) => { if (e.Key == Windows.System.VirtualKey.Enter) Go(); };
        Button("Go", Go, accent: true);
        Title("Bookmarks");
        if (App.Player.CurrentPath is not { } path || App.Player.Player is not { } p) { Note("Play something to add bookmarks."); return; }
        var list = new StackPanel { Spacing = 4 };
        void Fill()
        {
            list.Children.Clear();
            foreach (var mark in App.Settings.Bookmarks.GetValueOrDefault(path, []).Order())
            {
                var go = new Button { Content = TimeText.Format(mark), HorizontalAlignment = HorizontalAlignment.Stretch }; go.Click += (_, _) => App.Player.Seek(mark);
                var remove = new Button { Content = "Remove" }; remove.Click += (_, _) => { App.Settings.Bookmarks[path].Remove(mark); if (App.Settings.Bookmarks[path].Count == 0) App.Settings.Bookmarks.Remove(path); App.SaveSettings(); Fill(); };
                var row = new Grid { ColumnSpacing = 8 }; row.ColumnDefinitions.Add(new()); row.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
                Grid.SetColumn(remove, 1); row.Children.Add(go); row.Children.Add(remove); list.Children.Add(row);
            }
        }
        Fill();
        Button("Add bookmark here", () => { if (!App.Settings.Bookmarks.TryGetValue(path, out var marks)) App.Settings.Bookmarks[path] = marks = []; if (!marks.Contains(p.Time)) marks.Add(p.Time); App.SaveSettings(); Fill(); });
        Body.Children.Add(list);
    }

    private void Sync()
    {
        if (App.Player.Player is not { } p) return;
        var audio = Slide("Audio", -10, 10, 0.05, p.AudioDelay / 1e6, " s", v => p.SetAudioDelay((long)(v * 1e6)));
        var subs = Slide("Subtitles", -30, 30, 0.05, p.SpuDelay / 1e6, " s", v => p.SetSpuDelay((long)(v * 1e6)));
        Note("Positive values play that track later. These reset when the next file starts.");
        Button("Reset", () => { audio.Value = 0; subs.Value = 0; });
    }

    // ---- Information ----
    private void Info()
    {
        if (App.Player.Player?.Media is not { } media) { Note("Play something to see its details."); return; }
        void Row(string name, string? value) { if (!string.IsNullOrWhiteSpace(value)) Body.Children.Add(new TextBlock { Text = $"{name}: {value}", TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true }); }
        Title("Details");
        foreach (var m in Enum.GetValues<MetadataType>()) if (m != MetadataType.ArtworkURL) Row(m.ToString(), media.Meta(m));
        Row("Location", App.Player.CurrentPath);
        foreach (var t in media.Tracks)
        {
            Title($"{t.TrackType} track {t.Id}");
            Row("Codec", media.CodecDescription(t.TrackType, t.Codec)); Row("Language", t.Language == "und" ? null : t.Language); Row("Description", t.Description);
            if (t.TrackType == TrackType.Video) { var v = t.Data.Video; Row("Resolution", $"{v.Width} × {v.Height}"); if (v.FrameRateDen > 0) Row("Frame rate", $"{(double)v.FrameRateNum / v.FrameRateDen:0.###}"); }
            if (t.TrackType == TrackType.Audio) { Row("Channels", $"{t.Data.Audio.Channels}"); Row("Sample rate", $"{t.Data.Audio.Rate} Hz"); }
            if (t.Bitrate > 0) Row("Bitrate", $"{t.Bitrate / 1000} kb/s");
        }
        Title("Playback statistics");
        var stats = new TextBlock { TextWrapping = TextWrapping.Wrap };
        Body.Children.Add(stats);
        _refreshInfo = () => { var s = media.Statistics; stats.Text = $"Bitrate {s.DemuxBitrate * 8000:0} kb/s\nVideo decoded {s.DecodedVideo}, shown {s.DisplayedPictures}, lost {s.LostPictures}\nAudio decoded {s.DecodedAudio}, played {s.PlayedAudioBuffers}, lost {s.LostAudioBuffers}\nCorrupted {s.DemuxCorrupted}, discontinuities {s.DemuxDiscontinuity}"; };
        _refreshInfo();
        _infoTimer.Start();
    }

    // ---- Convert and stream ----
    private ComboBox ProfileBox()
    {
        var box = new ComboBox { Header = "Format", HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var p in ConvertProfile.All) box.Items.Add(p.Name);
        box.SelectedIndex = 0;
        Body.Children.Add(box);
        return box;
    }

    private void ConvertTool()
    {
        var source = App.Player.CurrentPath;
        var name = new TextBlock { TextWrapping = TextWrapping.Wrap };
        void ShowSource() => name.Text = source is null ? "No file chosen" : Path.GetFileName(source);
        ShowSource();
        Body.Children.Add(name);
        Button("Choose another file", async () =>
        {
            var picker = new FileOpenPicker(App.Window.AppWindow.Id); picker.FileTypeFilter.Add("*");
            if (await picker.PickSingleFileAsync() is { } f) { source = f.Path; ShowSource(); }
        });
        var format = ProfileBox();
        var bar = new ProgressBar { Maximum = 1, Visibility = _cancelJob is null ? Visibility.Collapsed : Visibility.Visible };
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        Button start = null!;
        start = Button("Convert", async () =>
        {
            if (_cancelJob is not null || source is null) return;
            var profile = ConvertProfile.All[format.SelectedIndex];
            var picker = new FileSavePicker(App.Window.AppWindow.Id) { SuggestedFileName = Path.GetFileNameWithoutExtension(source) + " (converted)" };
            picker.FileTypeChoices.Add(profile.Name, [profile.Extension]);
            if (await picker.PickSaveFileAsync() is not { } target) return;
            if (string.Equals(target.Path, source, StringComparison.OrdinalIgnoreCase)) { status.Text = "Choose a different name: a file can't be converted onto itself."; return; }
            bar.Visibility = Visibility.Visible; start.IsEnabled = false; status.Text = "Converting…";
            _cancelJob = App.Jobs.Run(source, [SoutBuilder.Convert(profile, target.Path), ":no-sout-all", ":sout-keep"], v => bar.Value = v, ok =>
            {
                _cancelJob = null; start.IsEnabled = true; bar.Visibility = Visibility.Collapsed;
                var good = ok && File.Exists(target.Path) && new FileInfo(target.Path).Length > 0;
                status.Text = good ? $"Saved {Path.GetFileName(target.Path)}" : "The conversion did not finish. The saved file is incomplete.";
            });
        }, accent: true);
        start.IsEnabled = _cancelJob is null;
        Button("Stop converting", () => _cancelJob?.Invoke());
        Body.Children.Add(bar); Body.Children.Add(status);
    }

    private void StreamTool()
    {
        Note("Anyone on your network who has the address can watch while this is on.");
        var port = new NumberBox { Header = "Port", Value = 8080, Minimum = 1024, Maximum = 65535, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline };
        var path = new TextBox { Header = "Path", Text = "/live" };
        Body.Children.Add(port); Body.Children.Add(path);
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true, Text = _cancelStream is null ? "Off" : "Streaming" };
        Button("Start streaming", () =>
        {
            if (_cancelStream is not null) return;
            if (App.Player.CurrentPath is not { } source) { status.Text = "Play something first."; return; }
            var route = "/" + string.Concat(path.Text.Where(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.'));
            _cancelStream = App.Jobs.Run(source, [SoutBuilder.Http(ConvertProfile.Mp4, (int)port.Value, route), ":no-sout-all", ":sout-keep"], _ => { }, ok => { _cancelStream = null; status.Text = ok ? "Finished" : "Stopped"; });
            status.Text = $"Streaming at http://{Environment.MachineName}:{(int)port.Value}{route}\nOpen it in VLC, WinVLC or another player.";
        }, accent: true);
        Button("Stop streaming", () => _cancelStream?.Invoke());
        Body.Children.Add(status);
    }
}
