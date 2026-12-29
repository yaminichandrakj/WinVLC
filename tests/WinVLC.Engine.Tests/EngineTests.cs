using System.Diagnostics;
using System.Text.Json;
using LibVLCSharp.Shared;
using WinVLC.Core;

/// <summary>Runs the real engine. WINVLC_SAMPLE is a short clip with video and audio; ffprobe must be on PATH.</summary>
public sealed class OutputTests : IDisposable
{
    static readonly string Sample = Environment.GetEnvironmentVariable("WINVLC_SAMPLE")!;
    readonly string _dir = Directory.CreateTempSubdirectory("winvlc it's ü").FullName;
    readonly LibVLC _vlc = new("--no-skip-frames");
    public void Dispose() { _vlc.Dispose(); Directory.Delete(_dir, true); }

    async Task<bool> Run(string source, params string[] options)
    {
        using var player = new MediaPlayer(_vlc);
        using var media = new Media(_vlc, source, source.Contains("://") ? FromType.FromLocation : FromType.FromPath);
        foreach (var o in options) media.AddOption(o);
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        player.EndReached += (_, _) => done.TrySetResult(true);
        player.EncounteredError += (_, _) => done.TrySetResult(false);
        player.Play(media);
        var ok = await Task.WhenAny(done.Task, Task.Delay(40_000)) == done.Task && done.Task.Result;
        await Task.Run(player.Stop);
        return ok;
    }

    static string Probe(string file)
    {
        var info = new ProcessStartInfo("ffprobe") { RedirectStandardOutput = true, ArgumentList = { "-v", "error", "-show_entries", "stream=codec_name:format=duration", "-of", "csv=p=0", file } };
        using var p = Process.Start(info)!; var text = p.StandardOutput.ReadToEnd(); p.WaitForExit(); return text;
    }

    [Theory]
    [InlineData(0, "h264", "aac")] [InlineData(1, "hevc", "aac")] [InlineData(2, "theora", "vorbis")]
    [InlineData(3, null, "mp3")] [InlineData(4, null, "flac")] [InlineData(5, null, "pcm_s16le")]
    public async Task Converts(int profile, string? video, string audio)
    {
        var p = ConvertProfile.All[profile]; var target = Path.Combine(_dir, "out" + p.Extension);
        Assert.True(await Run(Sample, SoutBuilder.Convert(p, target), ":no-sout-all", ":sout-keep"));
        var probe = Probe(target);
        if (video is null) Assert.DoesNotContain("h264", probe); else Assert.Contains(video, probe);
        Assert.Contains(audio, probe);
    }

    [Fact] public async Task Records_a_section_without_reencoding()
    {
        var target = Path.Combine(_dir, "clip.mkv");
        Assert.True(await Run(Sample, SoutBuilder.Copy(target), ":sout-all", ":start-time=2", ":stop-time=5"));
        var probe = Probe(target);
        Assert.Contains("h264", probe); Assert.Contains("aac", probe);
        var length = probe.Split('\n').Select(l => double.TryParse(l, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : 0).Max();
        Assert.InRange(length, 2, 5.5);
    }

    [Fact] public async Task Streams_over_http()
    {
        using var player = new MediaPlayer(_vlc);
        using var media = new Media(_vlc, Sample, FromType.FromPath);
        media.AddOption(SoutBuilder.Http(ConvertProfile.Mp4, 18080, "/live")); media.AddOption(":no-sout-all"); media.AddOption(":sout-keep");
        player.Play(media);
        await Task.Delay(1500);
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        await using var stream = await http.GetStreamAsync("http://127.0.0.1:18080/live");
        var buffer = new byte[188]; await stream.ReadExactlyAsync(buffer);
        Assert.Equal(0x47, buffer[0]); // Every MPEG transport packet starts with this byte.
        await Task.Run(player.Stop);
    }
}

public class OptionTests
{
    sealed record Option(string Name, string Type, string[]? Choices, double? Min);
    static bool Accepts(IEnumerable<string> o) { try { using var _ = new LibVLC([.. o]); return true; } catch (VLCException) { return false; } }

    [Fact] public void Every_listed_option_is_accepted()
    {
        using var s = typeof(OptionTests).Assembly.GetManifestResourceStream("vlc-options.json")!;
        var all = JsonSerializer.Deserialize<Option[]>(s, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        // Only the name is under test, so values are neutral: engines are created but nothing plays.
        string Arg(Option o) => o.Type switch { "bool" => $"--no-{o.Name}", "integer" or "float" => $"--{o.Name}={(long)Math.Ceiling(o.Min ?? 0)}", "choice" => $"--{o.Name}={o.Choices![0]}", _ => $"--{o.Name}=" };
        var bad = all.Chunk(60).AsParallel().WithDegreeOfParallelism(4).SelectMany(c => Accepts(c.Select(Arg)) ? [] : c.Where(o => !Accepts([Arg(o)])).Select(o => o.Name)).Order().ToArray();
        if (Environment.GetEnvironmentVariable("WINVLC_REJECTED") is { Length: > 0 } f) File.WriteAllLines(f, bad);
        Assert.True(bad.Length == 0, $"{bad.Length} of {all.Length} rejected: {string.Join(' ', bad.Take(60))}");
    }
}
