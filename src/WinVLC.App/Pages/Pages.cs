using WinVLC.Core;
using WinVLC.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;

namespace WinVLC.Pages;

internal static class Ui
{
    public static void Show(this UIElement e, bool on) => e.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
    public static void Thumbnails(ContainerContentChangingEventArgs e) { if (!e.InRecycleQueue && e.Item is MediaItem i) i.LoadThumbnail(); }
    public static void PlayFrom(ListViewBase list, object clicked)
    {
        var items = list.Items.OfType<MediaItem>().ToArray();
        App.Window.Open(items.Select(i => i.Path), Array.IndexOf(items, clicked));
    }
    public static MediaItem ItemFor(string path) => new(path, path.Contains("://") ? path : Path.GetFileNameWithoutExtension(path), LibraryScanner.KindOf(path) ?? MediaKind.Video, default) { Subtitle = path.Contains("://") ? "Stream" : Path.GetDirectoryName(path) ?? "" };
}

public sealed partial class HomePage : Page
{
    public HomePage() { InitializeComponent(); Loaded += (_, _) => { App.Library.Changed += Fill; Fill(); }; Unloaded += (_, _) => App.Library.Changed -= Fill; }
    private void Fill()
    {
        Continue.ItemsSource = App.Resume.Recent(8).Where(r => File.Exists(r.Path)).Select(r => new MediaItem(r.Path, Path.GetFileNameWithoutExtension(r.Path), LibraryScanner.KindOf(r.Path) ?? MediaKind.Video, r.When)
        { Progress = (double)r.Position / r.Length, Subtitle = $"{Controls.TimeText.Format(r.Length - r.Position)} left" }).ToArray();
        Recent.ItemsSource = App.Library.Items.OrderByDescending(i => i.Added).Take(18).ToArray();
        ContinueTitle.Show(Continue.Items.Count > 0); Continue.Show(Continue.Items.Count > 0); RecentTitle.Show(Recent.Items.Count > 0);
        Empty.Show(Continue.Items.Count + Recent.Items.Count == 0);
    }
    private void OnItem(object s, ItemClickEventArgs e) => App.Window.Open([((MediaItem)e.ClickedItem).Path]);
    private void OnContainer(ListViewBase s, ContainerContentChangingEventArgs e) => Ui.Thumbnails(e);
    private void OnOpen(object s, RoutedEventArgs e) => App.Window.Run(Command.OpenFile);
    private void OnFolder(object s, RoutedEventArgs e) => App.Window.Run(Command.OpenFolder);
}

public sealed partial class LibraryPage : Page
{
    private MediaKind _kind;
    public LibraryPage() { InitializeComponent(); Loaded += (_, _) => { App.Library.Changed += Fill; Fill(); }; Unloaded += (_, _) => App.Library.Changed -= Fill; }
    protected override void OnNavigatedTo(NavigationEventArgs e) { Heading.Text = (string)e.Parameter; _kind = Heading.Text == "Music" ? MediaKind.Audio : MediaKind.Video; Fill(); }
    private void Fill()
    {
        if (Items is null) return;
        var all = App.Library.Items.Where(i => i.Kind == _kind);
        Items.ItemsSource = (Sort.SelectedIndex switch { 1 => all.OrderByDescending(i => i.Added), 2 => all.OrderBy(i => i.Path, StringComparer.CurrentCultureIgnoreCase), _ => all }).ToArray();
        Empty.Show(Items.Items.Count == 0);
    }
    private void OnSort(object s, SelectionChangedEventArgs e) => Fill();
    private void OnItem(object s, ItemClickEventArgs e) => Ui.PlayFrom(Items, e.ClickedItem);
    private void OnContainer(ListViewBase s, ContainerContentChangingEventArgs e) => Ui.Thumbnails(e);
    private void OnShuffle(object s, RoutedEventArgs e) { if (Items.Items.Count == 0) return; App.Player.Queue.Shuffle = true; Ui.PlayFrom(Items, Items.Items[Random.Shared.Next(Items.Items.Count)]); }
    private async void OnAdd(object s, RoutedEventArgs e)
    {
        if (await App.Window.PickFolderAsync() is not { } f || App.Settings.Folders.Contains(f, StringComparer.OrdinalIgnoreCase)) return;
        App.Settings.Folders.Add(f); App.SaveSettings(); await App.Library.RefreshAsync();
    }
}

public sealed partial class QueuePage : Page
{
    public QueuePage() { InitializeComponent(); Loaded += (_, _) => { App.Player.Queue.Changed += Fill; Fill(); }; Unloaded += (_, _) => App.Player.Queue.Changed -= Fill; }
    private void Fill() { List.ItemsSource = App.Player.Queue.Items.Select(Ui.ItemFor).ToArray(); List.SelectedIndex = App.Player.Queue.CurrentIndex; }
    private void OnItem(object s, ItemClickEventArgs e) => App.Player.JumpTo(List.Items.IndexOf(e.ClickedItem));
    private void OnRemove(object s, RoutedEventArgs e) => App.Player.Queue.RemoveAt(List.SelectedIndex);
    private async void OnSave(object s, RoutedEventArgs e)
    {
        if (App.Player.Queue.Items.Count == 0) return;
        var name = new TextBox { PlaceholderText = "Playlist name" };
        var ask = new ContentDialog { XamlRoot = XamlRoot, Title = "Save as playlist", Content = name, PrimaryButtonText = "Save", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary };
        if (await ask.ShowAsync() != ContentDialogResult.Primary || string.IsNullOrWhiteSpace(name.Text)) return;
        PlaylistFiles.Save(name.Text, App.Player.Queue.Items);
        App.Window.ShowOsd("Playlist saved");
    }
}

public static class PlaylistFiles
{
    public static string Folder => Path.Combine(App.DataFolder, "playlists");
    public static void Save(string name, IEnumerable<string> items)
    {
        Directory.CreateDirectory(Folder);
        var safe = string.Concat(name.Trim().Split(Path.GetInvalidFileNameChars()));
        File.WriteAllLines(Path.Combine(Folder, (safe.Length == 0 ? "Playlist" : safe) + ".m3u8"), items.Prepend("#EXTM3U"));
    }
    public static string[] Read(string file) => [.. File.ReadLines(file).Where(l => l.Length > 0 && l[0] != '#')];
}

public sealed partial class PlaylistsPage : Page
{
    public PlaylistsPage()
    {
        InitializeComponent();
        if (Directory.Exists(PlaylistFiles.Folder))
            List.ItemsSource = Directory.GetFiles(PlaylistFiles.Folder, "*.m3u8").Select(f => new MediaItem(f, Path.GetFileNameWithoutExtension(f), MediaKind.Audio, default) { Subtitle = $"{PlaylistFiles.Read(f).Length} items" }).ToArray();
        Empty.Show(List.Items.Count == 0);
    }
    private void OnItem(object s, ItemClickEventArgs e) => App.Window.Open(PlaylistFiles.Read(((MediaItem)e.ClickedItem).Path));
}

public sealed partial record NetItem(string Name, string Address) { public override string ToString() => Name; }

public sealed partial class NetworkPage : Page
{
    public NetworkPage() { InitializeComponent(); Recent.ItemsSource = App.Settings.RecentStreams.ToArray(); }
    private void OnKey(object s, KeyRoutedEventArgs e) { if (e.Key == Windows.System.VirtualKey.Enter) Play(Address.Text); }
    private void OnPlay(object s, RoutedEventArgs e) => Play(Address.Text);
    private void OnRecent(object s, ItemClickEventArgs e) => Play((string)e.ClickedItem);
    private async void OnDisc(object s, RoutedEventArgs e)
    {
        var drives = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.CDRom).ToArray();
        if (drives.Length == 0) { App.Window.ShowOsd("No disc drive found"); return; }
        var menu = new MenuFlyout();
        foreach (var d in drives)
            foreach (var (name, scheme) in new[] { ("DVD", "dvd"), ("DVD without menus", "dvdsimple"), ("Blu-ray", "bluray"), ("Audio CD", "cdda"), ("Video CD", "vcd") })
            {
                var item = new MenuFlyoutItem { Text = $"{name} in {d.Name.TrimEnd('\\')}" };
                item.Click += (_, _) => App.Window.Open([$"{scheme}:///{d.Name.Replace('\\', '/')}"]);
                menu.Items.Add(item);
            }
        menu.ShowAt((FrameworkElement)s);
        await Task.CompletedTask;
    }
    private void OnCamera(object s, RoutedEventArgs e) => App.Window.Open(["dshow://"]);
    private void OnScreen(object s, RoutedEventArgs e) => App.Window.Open(["screen://"]);

    private readonly List<LibVLCSharp.Shared.MediaDiscoverer> _finders = [];
    private async void OnFind(object s, RoutedEventArgs e)
    {
        await App.Window.ReadyAsync();
        if (App.Player.Engine is not { } engine || _finders.Count > 0) return;
        foreach (var category in new[] { LibVLCSharp.Shared.MediaDiscovererCategory.Lan })
            foreach (var d in engine.MediaDiscoverers(category))
            {
                var finder = new LibVLCSharp.Shared.MediaDiscoverer(engine, d.Name!);
                if (!finder.Start()) { finder.Dispose(); continue; }
                _finders.Add(finder);
                finder.MediaList!.ItemAdded += (_, a) => { var item = new NetItem(a.Media.Meta(LibVLCSharp.Shared.MetadataType.Title) ?? a.Media.Mrl, a.Media.Mrl); DispatcherQueue.TryEnqueue(() => Devices.Items.Add(item)); };
            }
        FindNote.Text = "Looking. Devices and shares appear here as they answer.";
    }
    private async void OnDevice(object s, ItemClickEventArgs e)
    {
        var item = (NetItem)e.ClickedItem;
        using var media = new LibVLCSharp.Shared.Media(App.Player.Engine!, item.Address, LibVLCSharp.Shared.FromType.FromLocation);
        await media.Parse(LibVLCSharp.Shared.MediaParseOptions.ParseNetwork, 8000);
        using var children = media.SubItems;
        if (children.Count == 0) { App.Window.Open([item.Address]); return; }
        Devices.Items.Clear();
        foreach (var c in children) Devices.Items.Add(new NetItem(c.Meta(LibVLCSharp.Shared.MetadataType.Title) ?? c.Mrl, c.Mrl));
    }
    protected override void OnNavigatedFrom(NavigationEventArgs e) { var old = _finders.ToArray(); _finders.Clear(); Task.Run(() => { foreach (var f in old) f.Dispose(); }); }

    private static void Play(string address)
    {
        address = address.Trim();
        if (address.Length == 0) return;
        if (!address.Contains("://")) address = "https://" + address;
        App.Settings.RecentStreams.Remove(address);
        App.Settings.RecentStreams.Insert(0, address);
        if (App.Settings.RecentStreams.Count > 20) App.Settings.RecentStreams.RemoveAt(20);
        App.SaveSettings();
        App.Window.Open([address]);
    }
}

