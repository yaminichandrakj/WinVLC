using System.ComponentModel;
using WinVLC.Core;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage;
using Windows.Storage.FileProperties;

namespace WinVLC.Services;

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class MediaItem(string path, string title, MediaKind kind, DateTime added) : INotifyPropertyChanged
{
    private bool _requested;
    public string Path { get; } = path;
    public string Title { get; } = title;
    public MediaKind Kind { get; } = kind;
    public DateTime Added { get; } = added;
    public string Subtitle { get; init; } = "";
    public double Progress { get; init; }
    /// <summary>What screen readers announce for a tile.</summary>
    public override string ToString() => Title;
    public bool HasProgress => Progress > 0;
    public string Glyph => Kind == MediaKind.Video ? "\uE714" : "\uE8D6";
    public ImageSource? Thumbnail { get; private set; }
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Uses Windows' own thumbnail cache, so nothing is decoded here and scrolling stays cheap.</summary>
    public async void LoadThumbnail()
    {
        if (_requested) return;
        _requested = true;
        try
        {
            var file = await StorageFile.GetFileFromPathAsync(Path);
            using var thumb = await file.GetThumbnailAsync(Kind == MediaKind.Video ? ThumbnailMode.VideosView : ThumbnailMode.MusicView, 320);
            if (thumb is not { Type: ThumbnailType.Image }) return;
            var image = new BitmapImage();
            await image.SetSourceAsync(thumb);
            Thumbnail = image;
            PropertyChanged?.Invoke(this, new(nameof(Thumbnail)));
        }
        catch (Exception) { /* No picture is fine: the tile shows an icon instead. */ }
    }

    public static MediaItem From(MediaFile f) => new(f.Path, f.Title, f.Kind, f.Added)
    { Subtitle = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(f.Path)) ?? "" };
}

public sealed class LibraryService
{
    public IReadOnlyList<MediaItem> Items { get; private set; } = [];
    private bool _tidied;
    public bool IsScanning { get; private set; }
    public event Action? Changed;

    public async Task RefreshAsync()
    {
        if (IsScanning) return;
        IsScanning = true;
        try
        {
            var folders = App.Settings.Folders.ToArray();
            Items = await Task.Run(() => LibraryScanner.Scan(folders).DistinctBy(f => f.Path).OrderBy(f => f.Title, StringComparer.CurrentCultureIgnoreCase).Select(MediaItem.From).ToArray());
        }
        finally { IsScanning = false; }
        Changed?.Invoke();
        if (_tidied) return;
        _tidied = true;
        // Opening the app leaves a lot behind that is never used again; hand it back once things settle.
        await Task.Delay(2500);
        _ = Task.Run(() => GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true));
    }
}
