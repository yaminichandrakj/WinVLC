using LibVLCSharp.Shared;
using WinVLC.Controls;
using WinVLC.Core;
using WinVLC.Pages;
using WinVLC.Services;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.Windows.Storage.Pickers;
using Windows.ApplicationModel.DataTransfer;
using Windows.Media;
using Windows.Storage;
using Windows.System;
using Windows.UI.Core;

namespace WinVLC;

public sealed partial class MainWindow : Window
{
    private static readonly string?[] Aspects = [null, "16:9", "4:3", "1:1", "16:10", "221:100", "235:100", "239:100", "5:4"];
    private static readonly string?[] Crops = [null, "16:10", "16:9", "4:3", "185:100", "221:100", "235:100", "239:100", "5:3", "5:4", "1:1"];
    private bool _overControls;
    private readonly DispatcherTimer _hide = new() { Interval = TimeSpan.FromSeconds(2.5) };
    private readonly DispatcherTimer _osdTimer = new() { Interval = TimeSpan.FromSeconds(1.4) };
    private readonly DispatcherTimer _messageTimer = new() { Interval = TimeSpan.FromSeconds(10) };
    private int _aspect, _crop;
    private long _recordFrom = -1;
    private string _nowTitle = "";
    private Windows.Foundation.Point _lastPointer;
    public bool Watching { get; private set; }
    public bool IsMini => AppWindow.Presenter.Kind == AppWindowPresenterKind.CompactOverlay;
    public bool IsFullScreen => AppWindow.Presenter.Kind == AppWindowPresenterKind.FullScreen;

    public MainWindow()
    {
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(Bar);
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "WinVLC.ico"));
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        ApplyTheme();
        Controls.GotFocus += (_, e) => { if (e.OriginalSource is Control { FocusState: FocusState.Keyboard }) ShowChrome(true); };
        // Controls must never vanish from under a resting pointer: the next click would do nothing.
        Controls.PointerEntered += (_, _) => _overControls = true;
        Controls.PointerExited += (_, _) => _overControls = false;
        _hide.Tick += (_, _) => { if (_overControls) return; _hide.Stop(); if (Watching && App.Player.Player?.State is VLCState.Playing or VLCState.Paused && !Controls.IsBusy && !ToolsOpen) ShowChrome(false); };
        _osdTimer.Tick += (_, _) => { _osdTimer.Stop(); Osd.Visibility = Visibility.Collapsed; };
        App.Player.MediaChanged += OnMediaChanged;
        App.Player.StateChanged += () => { if (!App.Player.IsPlaying) ShowChrome(true); else RestartHide(); };
        _messageTimer.Tick += (_, _) => { _messageTimer.Stop(); Message.IsOpen = false; };
        App.Player.Failed += m => { Message.Message = m; Message.IsOpen = true; _messageTimer.Stop(); _messageTimer.Start(); };
        Closed += (_, _) => { PlayerService.Trace("closed"); App.Settings.Volume = App.Player.Player?.Volume is >= 0 and var v ? v : App.Settings.Volume; App.SaveSettings(); _hide.Stop(); _osdTimer.Stop(); _messageTimer.Stop(); App.Jobs.StopAll(); App.Player.Dispose(); App.Updates.Finish(); };
        App.Updates.Changed += ShowUpdate;
        AppWindow.Changed += (_, e) => { if (e.DidPresenterChange) UpdateLayoutForMode(); if (App.Settings.PauseWhenMinimized && AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } && App.Player.IsPlaying) App.Player.TogglePlay(); };
        App.Player.Finished += () => { if (App.Settings.CloseWhenFinished) Close(); };
        App.Player.Resumed += at => ShowOsd($"Continuing from {TimeText.Format(at)}");
        App.Player.EngineNeeded += async () => { await ReadyAsync(); App.Player.PlayCurrent(); };
        Controls.Attach();
        _ = App.Library.RefreshAsync();
    }

    /// <summary>Keyboard media keys, headset buttons and the Windows volume pop-up.</summary>
    private void ConnectMediaKeys()
    {
        var keys = SystemMediaTransportControlsInterop.GetForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this));
        keys.IsPlayEnabled = keys.IsPauseEnabled = keys.IsNextEnabled = keys.IsPreviousEnabled = keys.IsStopEnabled = true;
        keys.ButtonPressed += (_, e) => DispatcherQueue.TryEnqueue(() =>
        {
            switch (e.Button)
            {
                case SystemMediaTransportControlsButton.Play or SystemMediaTransportControlsButton.Pause: Run(Command.PlayPause); break;
                case SystemMediaTransportControlsButton.Next: Run(Command.Next); break;
                case SystemMediaTransportControlsButton.Previous: Run(Command.Previous); break;
                case SystemMediaTransportControlsButton.Stop: Run(Command.Stop); break;
            }
        });
        App.Player.StateChanged += () => keys.PlaybackStatus = App.Player.IsPlaying ? MediaPlaybackStatus.Playing : MediaPlaybackStatus.Paused;
        App.Player.MediaChanged += () =>
        {
            keys.DisplayUpdater.Type = MediaPlaybackType.Video;
            keys.DisplayUpdater.VideoProperties.Title = _nowTitle;
            keys.DisplayUpdater.Update();
        };
    }

    public void ApplyTheme() => Root.RequestedTheme = App.Settings.Theme switch { "Light" => ElementTheme.Light, "Dark" => ElementTheme.Dark, _ => ElementTheme.Default };

    private VideoSurface? _video;
    private readonly TaskCompletionSource _ready = new();

    /// <summary>
    /// Starts the engine and its video surface the first time something needs them. Browsing the
    /// library needs neither, and together they are most of what the app would otherwise load.
    /// </summary>
    public Task ReadyAsync()
    {
        if (_video is null)
        {
            _video = new VideoSurface();
            _video.Ready += OnVideoInitialized;
            Stage.Children.Insert(0, _video);
        }
        return _ready.Task;
    }

    /// <summary>Plays whatever the app was opened with.</summary>
    public void OpenArguments()
    {
        var files = Environment.GetCommandLineArgs().Skip(1).Where(a => !a.StartsWith("--")).ToArray();
        // Opening a video goes straight to it. The library is built when it is first shown.
        if (files.Length > 0 && LibraryScanner.KindOf(files[0]) == MediaKind.Video)
        {
            Stage.Opacity = 1;
            Nav.Visibility = Visibility.Collapsed;
            // The title bar ignores changes made before it has been built.
            Bar.Loaded += (_, _) => DispatcherQueue.TryEnqueue(() => Watch(true));
        }
        else Nav.SelectedItem = Nav.MenuItems[0];
        if (files.Length > 0) Open(files);
    }

    private void OnVideoInitialized(string[] surface)
    {
        try { App.Player.Start([.. surface, .. EngineOptions.Build(App.Settings)]); }
        catch (VLCException)
        {
            // One rejected option stops the engine, so start clean instead of not starting at all.
            App.Player.Start([.. surface, .. EngineOptions.Build(new AppSettings())]);
            Message.Message = "One of your advanced settings was rejected, so WinVLC started with the standard ones. Check the changed options in Settings.";
            Message.IsOpen = true;
        }
        App.Player.Player!.Volume = App.Settings.Volume;
        ConnectMediaKeys();
        Controls.Refresh();
        _ready.TrySetResult();
    }

    // ---- Opening ----
    public void Open(IEnumerable<string> paths, int start = 0)
    {
        var list = new List<string>();
        foreach (var p in paths)
        {
            if (Directory.Exists(p)) list.AddRange(LibraryScanner.Scan([p]).Select(f => f.Path).Order(StringComparer.CurrentCultureIgnoreCase));
            else if (LibraryScanner.Subtitles.Contains(Path.GetExtension(p)) && App.Player.CurrentPath is not null) { App.Player.Player?.AddSlave(MediaSlaveType.Subtitle, new Uri(p).AbsoluteUri, true); ShowOsd("Subtitles added"); }
            else list.Add(p);
        }
        if (list.Count > 0) App.Player.PlayAll(list, start);
    }

    public void OpenInVlc(string arguments = "")
    {
        var vlc = new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 }.Select(f => Path.Combine(Environment.GetFolderPath(f), "VideoLAN", "VLC", "vlc.exe")).FirstOrDefault(File.Exists);
        if (vlc is null) { ShowOsd("VLC is not installed"); return; }
        var info = new System.Diagnostics.ProcessStartInfo(vlc, arguments);
        if (arguments.Length == 0 && App.Player.CurrentPath is { } path)
        {
            App.Player.Player?.SetPause(true);
            info.ArgumentList.Add(path);
            if (App.Player.Player?.Time is > 0 and var t) info.ArgumentList.Add($":start-time={t / 1000}");
        }
        System.Diagnostics.Process.Start(info);
    }

    public async Task OpenFilesAsync()
    {
        var picker = new FileOpenPicker(AppWindow.Id);
        picker.FileTypeFilter.Add("*");
        var files = await picker.PickMultipleFilesAsync();
        if (files.Count > 0) Open(files.Select(f => f.Path));
    }

    public async Task<string?> PickFolderAsync() => (await new FolderPicker(AppWindow.Id).PickSingleFolderAsync())?.Path;

    private void OnDragOver(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;
        e.AcceptedOperation = DataPackageOperation.Copy;
        e.DragUIOverride.Caption = "Play";
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        if (e.DataView.Contains(StandardDataFormats.StorageItems))
            Open((await e.DataView.GetStorageItemsAsync()).Select((IStorageItem i) => i.Path));
    }

    // ---- Library and player modes ----
    private void OnMediaChanged()
    {
        if (App.Player.CurrentPath is not { } path) return;
        _recordFrom = -1;
        var audio = LibraryScanner.KindOf(path) == MediaKind.Audio;
        var title = path.Contains("://") ? path : Path.GetFileNameWithoutExtension(path);
        Title = $"{title} - WinVLC";
        _nowTitle = title;
        AudioArt.Visibility = audio ? Visibility.Visible : Visibility.Collapsed;
        ArtTitle.Text = title;
        ArtImage.Source = null;
        if (audio)
        {
            var item = App.Library.Items.FirstOrDefault(i => i.Path == path) ?? new MediaItem(path, title, MediaKind.Audio, default);
            ArtImage.Source = item.Thumbnail;
            item.PropertyChanged += (_, _) => { if (App.Player.CurrentPath == path) ArtImage.Source = item.Thumbnail; };
            item.LoadThumbnail();
        }
        else if (Bar.IsLoaded) Watch(true);
    }

    public void Watch(bool on)
    {
        Watching = on;
        if (!on) Nav.SelectedItem ??= Nav.MenuItems[0];
        Stage.Opacity = on ? 1 : 0;
        Nav.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        Search.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        Bar.IsBackButtonVisible = on;
        Bar.Title = on ? _nowTitle : "WinVLC";
        TopShade.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        Controls.SetOverVideo(on);
        Bar.IsPaneToggleButtonVisible = !on;
        Bar.RequestedTheme = Controls.RequestedTheme = on ? ElementTheme.Dark : ElementTheme.Default;
        AppWindow.TitleBar.PreferredTheme = on ? TitleBarTheme.Dark : TitleBarTheme.UseDefaultAppMode;
        if (!on && (IsFullScreen || IsMini)) AppWindow.SetPresenter(AppWindowPresenterKind.Default);
        // Otherwise the search box takes the focus and swallows shortcuts such as Space.
        if (!on) Nav.Focus(FocusState.Programmatic);
        ShowUpdate();
        ShowChrome(true);
    }

    private bool _updateSeen;
    /// <summary>Mentions a waiting update in the library, never over a film.</summary>
    private void ShowUpdate()
    {
        UpdateBar.Message = App.Updates.Waiting is { } what ? $"{what} is ready. It will be used the next time WinVLC opens." : "";
        UpdateBar.IsOpen = App.Updates.Waiting is not null && !Watching && !_updateSeen;
    }
    private void OnUpdateClosed(InfoBar sender, InfoBarClosedEventArgs e) { if (e.Reason == InfoBarCloseReason.CloseButton) _updateSeen = true; }
    private void OnUpdateRestart(object sender, RoutedEventArgs e) => App.Updates.Restart();

    public void ToggleFullScreen()
    {
        if (!Watching) Watch(true);
        AppWindow.SetPresenter(IsFullScreen ? AppWindowPresenterKind.Default : AppWindowPresenterKind.FullScreen);
    }

    public void ToggleMini()
    {
        if (!Watching) Watch(true);
        AppWindow.SetPresenter(IsMini ? AppWindowPresenterKind.Default : AppWindowPresenterKind.CompactOverlay);
    }

    private void UpdateLayoutForMode() { Bar.Visibility = IsFullScreen ? Visibility.Collapsed : Visibility.Visible; Controls.SetCompact(IsMini); }

    public void ShowChrome(bool show)
    {
        TopShade.Opacity = Controls.Opacity = Bar.Opacity = show || !Watching ? 1 : 0;
        Controls.IsHitTestVisible = show || !Watching;
        Controls.SetAwake(show || !Watching);
        ProtectedCursorVisible(show || !Watching);
        if (show) RestartHide();
    }

    private void ProtectedCursorVisible(bool visible) => Controls.SetCursorHidden(Root, !visible);
    private void RestartHide() { _hide.Stop(); if (Watching) _hide.Start(); }

    private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        var p = e.GetCurrentPoint(Root).Position;
        if (Math.Abs(p.X - _lastPointer.X) + Math.Abs(p.Y - _lastPointer.Y) < 2) return;
        _lastPointer = p;
        ShowChrome(true);
    }

    private void OnStageTapped(object sender, TappedRoutedEventArgs e) => ShowChrome(true);
    private void OnStageDoubleTapped(object sender, DoubleTappedRoutedEventArgs e) => ToggleFullScreen();
    private void OnWheel(object sender, PointerRoutedEventArgs e) { if (Watching) ChangeVolume(Math.Sign(e.GetCurrentPoint(Root).Properties.MouseWheelDelta) * 5); }

    // ---- Navigation ----
    private void OnBack(TitleBar sender, object args) => Watch(false);
    private void OnPaneToggle(TitleBar sender, object args) => Nav.IsPaneOpen = !Nav.IsPaneOpen;

    private void OnNavigate(NavigationView sender, NavigationViewSelectionChangedEventArgs e)
    {
        var tag = e.IsSettingsSelected ? "Settings" : (e.SelectedItem as NavigationViewItem)?.Tag as string;
        var page = tag switch { "Home" => typeof(HomePage), "Videos" or "Music" => typeof(LibraryPage), "Queue" => typeof(QueuePage), "Playlists" => typeof(PlaylistsPage), "Network" => typeof(NetworkPage), "Settings" => typeof(SettingsPage), _ => null };
        if (page is not null) Pages.Navigate(page, tag, e.RecommendedNavigationTransitionInfo);
    }

    public void GoTo(string tag)
    {
        Watch(false);
        Nav.SelectedItem = tag == "Settings" ? Nav.SettingsItem : Nav.MenuItems.OfType<NavigationViewItem>().First(i => (string)i.Tag == tag);
    }

    private void OnSearchChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs e)
    {
        if (e.Reason == AutoSuggestionBoxTextChangeReason.UserInput) sender.ItemsSource = Find(sender.Text);
    }

    private static MediaItem[] Find(string text) => text.Trim() is { Length: > 0 } t ? [.. App.Library.Items.Where(i => i.Title.Contains(t, StringComparison.CurrentCultureIgnoreCase)).Take(12)] : [];
    private void OnSearchChosen(AutoSuggestBox sender, AutoSuggestBoxSuggestionChosenEventArgs e) { }
    private void OnSearchSubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs e)
    {
        if ((e.ChosenSuggestion as MediaItem ?? Find(sender.Text).FirstOrDefault()) is { } item) { sender.Text = ""; Open([item.Path]); }
    }

    // ---- Shortcuts ----
    public static string KeyName(VirtualKey key) => (int)key switch { 187 => "Plus", 189 => "Minus", 219 => "[", 221 => "]", _ => key.ToString() };

    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var focus = FocusManager.GetFocusedElement(Root.XamlRoot);
        if (focus is TextBox or PasswordBox or NumberBox or RichEditBox) return;
        static bool Down(VirtualKey k) => InputKeyboardSource.GetKeyStateForCurrentThread(k).HasFlag(CoreVirtualKeyStates.Down);
        var key = KeyName(e.Key);
        if (ShortcutMap.Find(key, Down(VirtualKey.Control), Down(VirtualKey.Shift), Down(VirtualKey.Menu), App.Settings.Shortcuts) is not { } command) return;
        // In the library, Space must still press whatever button or tile has the focus.
        if (command == Command.PlayPause && !Watching && focus is Microsoft.UI.Xaml.Controls.Primitives.ButtonBase or Microsoft.UI.Xaml.Controls.Primitives.SelectorItem) return;
        // The arrow keys skip while a film is showing; in the library and the side panel they still move around.
        if (command is Command.Back5 or Command.Forward5 && key is "Left" or "Right" && !(Down(VirtualKey.Control) || Down(VirtualKey.Shift) || Down(VirtualKey.Menu)) && (!Watching || InTools(focus as DependencyObject))) return;
        e.Handled = true;
        Run(command);
    }

    private bool InTools(DependencyObject? at)
    {
        for (; at is not null; at = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(at)) if (at == _tools) return true;
        return false;
    }

    private ToolPanel? _tools;
    private bool ToolsOpen => _tools is { Visibility: Visibility.Visible };

    private void OpenTools(Command tool)
    {
        if (_tools is null)
        {
            _tools = new ToolPanel { HorizontalAlignment = HorizontalAlignment.Right };
            Grid.SetRow(_tools, 1);
            Root.Children.Insert(Root.Children.IndexOf(Controls), _tools);
        }
        _tools.Open(tool);
    }

    private static bool WorksWithoutEngine(Command c) => c is Command.PlayPause or Command.Next or Command.Previous or Command.Leave
        or Command.VolumeUp or Command.VolumeDown or Command.Repeat or Command.Shuffle or Command.OpenFile or Command.OpenFolder
        or Command.OpenNetwork or Command.Queue or Command.Settings or Command.AlwaysOnTop or Command.Quit or Command.Stop;

    public async void Run(Command command)
    {
        var s = App.Player;
        if (s.Player is null && !WorksWithoutEngine(command)) await ReadyAsync();
        var p = s.Player!;
        switch (command)
        {
            case Command.PlayPause: s.TogglePlay(); break;
            case Command.Stop: s.Stop(); Watch(false); break;
            case Command.Next: s.Next(); break;
            case Command.Previous: s.Previous(); break;
            case Command.FullScreen: ToggleFullScreen(); break;
            case Command.Leave: if (ToolsOpen) _tools!.Close(); else if (IsFullScreen || IsMini) AppWindow.SetPresenter(AppWindowPresenterKind.Default); else if (Watching) Watch(false); break;
            case Command.Mute: { var mute = !p.Mute; p.Mute = mute; ShowOsd(mute ? "Muted" : "Sound on"); } Controls.Refresh(); break;
            case Command.VolumeUp: ChangeVolume(5); break;
            case Command.VolumeDown: ChangeVolume(-5); break;
            case Command.Back3: Jump(-3); break;
            case Command.Forward3: Jump(3); break;
            case Command.Back5: Jump(-5); break;
            case Command.Forward5: Jump(5); break;
            case Command.Back10: Jump(-10); break;
            case Command.Forward10: Jump(10); break;
            case Command.Forward30: Jump(30); break;
            case Command.Back60: Jump(-60); break;
            case Command.Forward60: Jump(60); break;
            case Command.Back300: Jump(-300); break;
            case Command.Forward300: Jump(300); break;
            case Command.Faster: Speed(p.Rate * 1.5f); break;
            case Command.Slower: Speed(p.Rate / 1.5f); break;
            case Command.FasterFine: Speed(p.Rate + 0.1f); break;
            case Command.SlowerFine: Speed(p.Rate - 0.1f); break;
            case Command.NormalSpeed: Speed(1); break;
            case Command.NextFrame: p.NextFrame(); break;
            case Command.NextSubtitle: Cycle(p.SpuDescription, p.Spu, id => p.SetSpu(id), "Subtitles"); break;
            case Command.NextAudio: Cycle(p.AudioTrackDescription, p.AudioTrack, id => p.SetAudioTrack(id), "Audio"); break;
            case Command.AspectRatio: _aspect = (_aspect + 1) % Aspects.Length; p.AspectRatio = Aspects[_aspect]; ShowOsd($"Aspect ratio: {Aspects[_aspect] ?? "Default"}"); break;
            case Command.Crop: _crop = (_crop + 1) % Crops.Length; p.CropGeometry = Crops[_crop]; ShowOsd($"Crop: {Crops[_crop] ?? "Off"}"); break;
            case Command.SubtitleEarlier: p.SetSpuDelay(p.SpuDelay - 50_000); ShowOsd($"Subtitle delay {p.SpuDelay / 1000} ms"); break;
            case Command.SubtitleLater: p.SetSpuDelay(p.SpuDelay + 50_000); ShowOsd($"Subtitle delay {p.SpuDelay / 1000} ms"); break;
            case Command.AudioEarlier: p.SetAudioDelay(p.AudioDelay - 50_000); ShowOsd($"Audio delay {p.AudioDelay / 1000} ms"); break;
            case Command.AudioLater: p.SetAudioDelay(p.AudioDelay + 50_000); ShowOsd($"Audio delay {p.AudioDelay / 1000} ms"); break;
            case Command.Snapshot: ShowOsd(s.Snapshot() is { } f ? $"Saved to Pictures\\WinVLC\\{Path.GetFileName(f)}" : "No picture to save"); break;
            case Command.NextChapter: p.NextChapter(); break;
            case Command.PreviousChapter: p.PreviousChapter(); break;
            case Command.Repeat: s.Queue.Repeat = (RepeatMode)(((int)s.Queue.Repeat + 1) % 3); ShowOsd(s.Queue.Repeat switch { RepeatMode.All => "Repeat all", RepeatMode.One => "Repeat one", _ => "Repeat off" }); Controls.Refresh(); break;
            case Command.Shuffle: s.Queue.Shuffle = !s.Queue.Shuffle; ShowOsd(s.Queue.Shuffle ? "Shuffle on" : "Shuffle off"); Controls.Refresh(); break;
            case Command.LoopAB: ShowOsd(s.CycleLoop()); break;
            case Command.OpenFile: await OpenFilesAsync(); break;
            case Command.OpenFolder: if (await PickFolderAsync() is { } folder) Open([folder]); break;
            case Command.OpenNetwork: GoTo("Network"); break;
            case Command.Queue: GoTo("Queue"); break;
            case Command.Settings: GoTo("Settings"); break;
            case Command.MiniPlayer: ToggleMini(); break;
            case Command.Effects or Command.Sync or Command.Info or Command.Convert or Command.Stream or Command.GoTo: ShowChrome(true); OpenTools(command); break;
            case Command.AlwaysOnTop: if (AppWindow.Presenter is OverlappedPresenter o) { o.IsAlwaysOnTop = !o.IsAlwaysOnTop; ShowOsd(o.IsAlwaysOnTop ? "Always on top" : "Always on top off"); } break;
            case Command.Record: ToggleRecord(); break;
            case Command.Quit: Close(); break;
        }
    }

    /// <summary>
    /// The engine can't record what it is already playing, so files are cut out afterwards without
    /// re-encoding, and live streams reopen once with a copy going to disk.
    /// </summary>
    private void ToggleRecord()
    {
        var s = App.Player;
        if (s.CurrentPath is not { } path || s.Player is not { } p) return;
        if (path.Contains("://")) { ShowOsd(s.ToggleStreamRecording(RecordingPath(".ts")) ? "Recording" : "Recording saved to Videos\\WinVLC"); return; }
        if (_recordFrom < 0) { _recordFrom = p.Time; ShowOsd("Recording. Press again to save"); return; }
        var (from, to, target) = (_recordFrom, p.Time, RecordingPath(".mkv"));
        _recordFrom = -1;
        if (to <= from) { ShowOsd("Nothing recorded"); return; }
        App.Jobs.Run(path, [SoutBuilder.Copy(target), ":sout-all", FormattableString.Invariant($":start-time={from / 1000.0}"), FormattableString.Invariant($":stop-time={to / 1000.0}")], _ => { },
            ok => ShowOsd(ok && File.Exists(target) ? "Recording saved to Videos\\WinVLC" : "The recording could not be saved"));
    }

    private static string RecordingPath(string extension)
    {
        var folder = App.OutputFolder(Environment.SpecialFolder.MyVideos);
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, $"recording-{DateTime.Now:yyyyMMdd-HHmmss}{extension}");
    }

    private void Jump(int seconds) { App.Player.SeekBy(seconds * 1000L); ShowChrome(true); ShowOsd($"{(seconds > 0 ? "+" : "−")}{(Math.Abs(seconds) >= 60 ? $"{Math.Abs(seconds) / 60} min" : $"{Math.Abs(seconds)} s")}"); }
    private void Speed(float rate) { App.Player.SetRate(rate); ShowOsd($"Speed {App.Player.Player!.Rate:0.##}×"); }

    private void ChangeVolume(int by)
    {
        var volume = Math.Clamp((App.Player.Player?.Volume ?? App.Settings.Volume) + by, 0, 125);
        if (App.Player.Player is { } p) p.Volume = volume; else App.Settings.Volume = volume;
        ShowOsd($"Volume {volume}%");
        Controls.Refresh();
    }

    private void Cycle(LibVLCSharp.Shared.Structures.TrackDescription[] tracks, int current, Action<int> set, string label)
    {
        if (tracks.Length == 0) { ShowOsd($"{label}: none"); return; }
        var next = tracks[(Array.FindIndex(tracks, t => t.Id == current) + 1) % tracks.Length];
        set(next.Id);
        ShowOsd($"{label}: {(next.Id == -1 ? "Off" : next.Name)}");
    }

    public void ShowOsd(string text)
    {
        if (text.Length == 0) return;
        OsdText.Text = text; Osd.Visibility = Visibility.Visible; _osdTimer.Stop(); _osdTimer.Start();
    }
}
