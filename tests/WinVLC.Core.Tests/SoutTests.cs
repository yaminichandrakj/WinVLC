using WinVLC.Core;
public class SoutTests
{
    [Fact] public void Convert_quotes_the_destination()
        => Assert.Equal(@":sout=#transcode{vcodec=h264,vb=2000,acodec=mp4a,ab=192,channels=2,samplerate=44100}:std{access=file,mux=mp4,dst='C:\\My ''Films\\it\'s.mp4'}".Replace("''", "\\'"),
            SoutBuilder.Convert(ConvertProfile.Mp4, @"C:\My 'Films\it's.mp4"));
    [Fact] public void Audio_only_profile_drops_video()
        => Assert.Contains("vcodec=none", SoutBuilder.Convert(ConvertProfile.Mp3, @"C:\a.mp3"));
    [Fact] public void Http_stream_uses_port_and_path()
        => Assert.EndsWith(":std{access=http,mux=ts,dst=:8080/live}", SoutBuilder.Http(ConvertProfile.Mp4, 8080, "/live"));
}
