using WinVLC.Core;
public sealed class StoreTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("winvlc").FullName;
    string F(string n) => Path.Combine(_dir, n);
    public void Dispose() => Directory.Delete(_dir, true);

    [Fact] public void Json_round_trips()
    {
        new JsonStore<AppSettings>(F("a.json")).Save(new AppSettings { Volume = 3 });
        Assert.Equal(3, new JsonStore<AppSettings>(F("a.json")).Load().Volume);
    }
    [Fact] public void Damaged_file_gives_defaults_and_keeps_backup()
    {
        File.WriteAllText(F("a.json"), "{oops");
        Assert.Equal(100, new JsonStore<AppSettings>(F("a.json")).Load().Volume);
        Assert.Equal("{oops", File.ReadAllText(F("a.json.bad")));
    }
    [Theory]
    [InlineData(5_000, 600_000, false)]
    [InlineData(300_000, 600_000, true)]
    [InlineData(590_000, 600_000, false)]
    [InlineData(30_000, 60_000, false)]
    public void Resume_only_keeps_useful_positions(long pos, long len, bool kept)
    {
        var r = new ResumeStore(F("r.json"));
        r.Update("X.mkv", pos, len);
        Assert.Equal(kept ? pos : 0, r.Get("x.MKV"));
        Assert.Equal(kept ? 1 : 0, r.Recent(10).Count);
    }
    [Fact] public void Scanner_finds_media_recursively_with_unicode_names()
    {
        Directory.CreateDirectory(F("sub"));
        File.WriteAllText(F("sub/映画 – ünï.MKV"), ""); File.WriteAllText(F("song.flac"), ""); File.WriteAllText(F("note.txt"), "");
        var found = LibraryScanner.Scan([_dir, F("missing")]).OrderBy(x => x.Kind).ToList();
        Assert.Equal([MediaKind.Video, MediaKind.Audio], found.Select(x => x.Kind));
        Assert.Equal("映画 – ünï", found[0].Title);
    }
}
