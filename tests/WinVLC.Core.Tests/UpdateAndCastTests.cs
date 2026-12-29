using System.IO.Compression;
using System.Net;
using System.Text;
using WinVLC.Core;
using Xunit;

public class UpdateAndCastTests
{
    [Fact] public void ReadsVideoLansStatusFile() => Assert.Equal(new Version(3, 0, 25), EnginePackage.ReadStatus("3.0.25\nhttp://get.videolan.org/x.exe\nNews"));
    [Fact] public void AnErrorPageIsNotAVersion() => Assert.Null(EnginePackage.ReadStatus("<html>Not found</html>"));

    [Theory]
    [InlineData("3.0.25", true)] [InlineData("3.0.24.1", true)] [InlineData("3.0.24", false)] [InlineData("3.0.9", false)] [InlineData("4.0.0", false)] [InlineData("3.1.0", false)]
    public void OnlyNewerCompatibleEnginesFit(string version, bool fits) => Assert.Equal(fits, EnginePackage.Fits(Version.Parse(version), new Version(3, 0, 24)));

    [Theory]
    [InlineData("vlc-3.0.25/libvlc.dll", "libvlc.dll")] [InlineData("vlc-3.0.25/plugins/codec/a.dll", "plugins/codec/a.dll")]
    [InlineData("vlc-3.0.25/plugins/gui/qt.dll", null)] [InlineData("vlc-3.0.25/vlc.exe", null)] [InlineData("vlc-3.0.25/plugins/", null)]
    [InlineData("vlc-3.0.25/plugins/../../evil.dll", null)] [InlineData("vlc-3.0.25/plugins/..\\..\\evil.dll", null)]
    public void TakesOnlyWhatTheAppUses(string entry, string? target) => Assert.Equal(target, EnginePackage.Target(entry));

    [Fact]
    public void UsesTheNewestFinishedDownload()
    {
        var root = Directory.CreateTempSubdirectory().FullName;
        foreach (var v in new[] { "3.0.9", "3.0.25", "3.0.26", "3.0.27", "download" }) Directory.CreateDirectory(Path.Combine(root, v));
        foreach (var v in new[] { "3.0.9", "3.0.25", "3.0.26" }) EnginePackage.MarkReady(Path.Combine(root, v));
        Assert.Equal(new Version(3, 0, 26), EnginePackage.Newest(root, new(3, 0, 24))?.Version);
        Assert.Null(EnginePackage.Newest(root, new(3, 0, 26)));
        Directory.Delete(root, true);
    }

    [Fact]
    public void ChecksumMustMatch()
    {
        Assert.True(EnginePackage.Matches([0xAB, 0x01], "ab01  vlc-3.0.25-win64.zip\n"));
        Assert.False(EnginePackage.Matches([0xAB, 0x02], "ab01  vlc-3.0.25-win64.zip\n"));
        Assert.False(EnginePackage.Matches([0xAB, 0x02], ""));
    }

    private static byte[] Name(string n) => [.. n.Split('.').SelectMany(p => new[] { (byte)p.Length }.Concat(Encoding.UTF8.GetBytes(p))), 0];
    private static byte[] Record(byte[] name, byte type, byte[] data) => [.. name, 0, type, 0, 1, 0, 0, 0, 120, (byte)(data.Length >> 8), (byte)data.Length, .. data];
    private static byte[] Answer(string abilities)
    {
        byte[] service = Name("_googlecast._tcp.local"), instance = [7, .. Encoding.ASCII.GetBytes("Chrome1"), 0xC0, 12];
        string[] text = ["id=abc", "fn=Bedroom téle", "ca=" + abilities];
        byte[] txt = [.. text.SelectMany(t => new[] { (byte)Encoding.UTF8.GetByteCount(t) }.Concat(Encoding.UTF8.GetBytes(t)))];
        return [0, 0, 0x84, 0, 0, 0, 0, 4, 0, 0, 0, 0, .. Record(service, 12, instance), .. Record(instance, 33, [0, 0, 0, 0, 0x1F, 0x49, .. Name("tv.local")]), .. Record(instance, 16, txt), .. Record(Name("tv.local"), 1, [192, 168, 1, 9])];
    }

    [Fact]
    public void ReadsACastDevice()
    {
        var d = Assert.Single(CastFinder.Read(Answer("4101"), IPAddress.Loopback));
        Assert.Equal(new CastDevice("abc", "Bedroom téle", "192.168.1.9", 8009, true), d);
        Assert.Contains("no-video", Assert.Single(CastFinder.Read(Answer("4100"), IPAddress.Loopback)).Options[0]);
    }

    [Fact]
    public void DamagedAnswersAreIgnored()
    {
        var good = Answer("5");
        for (var i = 0; i < good.Length; i++) CastFinder.Read(good.AsSpan(0, i), IPAddress.Loopback);
        var random = new Random(1);
        for (var i = 0; i < 5000; i++) { var bad = (byte[])good.Clone(); for (var n = 0; n < 4; n++) bad[random.Next(3, bad.Length)] = (byte)random.Next(256); CastFinder.Read(bad, IPAddress.Loopback); }
        Assert.Empty(CastFinder.Read([0, 0, 0x84, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0xC0, 12], IPAddress.Loopback));
    }
}
