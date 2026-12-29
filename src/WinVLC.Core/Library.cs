namespace WinVLC.Core;

public enum MediaKind { Video, Audio }
public sealed record MediaFile(string Path, string Title, MediaKind Kind, DateTime Added, long Size);

public static class LibraryScanner
{
    public static readonly HashSet<string> Video = Set("3g2 3gp amv asf avi divx dv f4v flv m1v m2t m2ts m2v m4v mkv mov mp4 mpeg mpg mts mxf ogm ogv rm rmvb ts vob webm wmv");
    public static readonly HashSet<string> Audio = Set("aac ac3 aiff amr ape dts flac it m4a m4b mid mka mod mp2 mp3 mpc oga ogg opus ra s3m spx tta wav wma wv xm");
    public static readonly HashSet<string> Subtitles = Set("srt ass ssa sub idx vtt smi txt");
    public static readonly HashSet<string> Playlists = Set("m3u m3u8 pls xspf asx wpl cue");

    public static MediaKind? KindOf(string path)
    {
        var ext = System.IO.Path.GetExtension(path);
        return Video.Contains(ext) ? MediaKind.Video : Audio.Contains(ext) ? MediaKind.Audio : null;
    }

    public static IEnumerable<MediaFile> Scan(IEnumerable<string> folders)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        foreach (var folder in folders.Where(Directory.Exists))
            foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*", options))
                if (KindOf(file.Name) is { } kind)
                    yield return new(file.FullName, System.IO.Path.GetFileNameWithoutExtension(file.Name), kind, file.CreationTimeUtc, file.Length);
    }

    private static HashSet<string> Set(string names) => new(names.Split(' ').Select(n => "." + n), StringComparer.OrdinalIgnoreCase);
}
