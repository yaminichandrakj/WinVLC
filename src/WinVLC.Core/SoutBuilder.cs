namespace WinVLC.Core;

public sealed record ConvertProfile(string Name, string Extension, string Mux, string Transcode)
{
    public static readonly ConvertProfile Mp4 = new("Video: H.264 + AAC (MP4)", ".mp4", "mp4", "vcodec=h264,vb=2000,acodec=mp4a,ab=192,channels=2,samplerate=44100");
    public static readonly ConvertProfile Hevc = new("Video: H.265 + AAC (MP4)", ".mp4", "mp4", "vcodec=hevc,vb=1500,acodec=mp4a,ab=192,channels=2,samplerate=44100");
    public static readonly ConvertProfile Ogg = new("Video: Theora + Vorbis (Ogg)", ".ogv", "ogg", "vcodec=theo,vb=2000,acodec=vorb,ab=128,channels=2,samplerate=44100");
    public static readonly ConvertProfile Mp3 = new("Audio: MP3", ".mp3", "dummy", "vcodec=none,acodec=mp3,ab=192,channels=2,samplerate=44100");
    public static readonly ConvertProfile Flac = new("Audio: FLAC", ".flac", "raw", "vcodec=none,acodec=flac,channels=2,samplerate=44100");
    public static readonly ConvertProfile Wav = new("Audio: WAV", ".wav", "wav", "vcodec=none,acodec=s16l,channels=2,samplerate=44100");
    public static readonly IReadOnlyList<ConvertProfile> All = [Mp4, Hevc, Ogg, Mp3, Flac, Wav];
}

/// <summary>Builds VLC stream-output options. File names are quoted the way VLC's option parser expects.</summary>
public static class SoutBuilder
{
    public static string Convert(ConvertProfile p, string path)
        => $":sout=#transcode{{{p.Transcode}}}:std{{access=file,mux={p.Mux},dst='{Escape(path)}'}}";

    public static string Http(ConvertProfile p, int port, string path)
        => $":sout=#transcode{{{p.Transcode}}}:std{{access=http,mux=ts,dst=:{port}/{path.TrimStart('/')}}}";

    /// <summary>Saves without re-encoding.</summary>
    public static string Copy(string path) => $":sout=#std{{access=file,mux={(path.EndsWith(".ts") ? "ts" : "mkv")},dst='{Escape(path)}'}}";

    public static string ShowAndSave(string path) => $":sout=#duplicate{{dst=display,dst=std{{access=file,mux=ts,dst='{Escape(path)}'}}}}";

    private static string Escape(string s) => s.Replace("\\", "\\\\").Replace("'", "\\'");
}
