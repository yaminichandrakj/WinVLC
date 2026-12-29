using WinVLC.Core;
public class SettingsTests
{
    [Fact] public void Options_follow_vlc_syntax_and_ignore_junk()
    {
        var s = new AppSettings { ExtraOptions = "--verbose=2\r\n\r\nrm -rf\n--foo" };
        s.Engine["spdif"] = "true"; s.Engine["osd"] = "false"; s.Engine["network-caching"] = "3000";
        Assert.Equal(["--no-skip-frames", "--no-video-title-show", "--spdif", "--no-osd", "--network-caching=3000", "--verbose=2", "--foo"], EngineOptions.Build(s));
    }
    [Theory] [InlineData("90", 90_000L)] [InlineData("1:30", 90_000L)] [InlineData("1:02:03", 3_723_000L)] [InlineData("", null)] [InlineData("1:-2", null)] [InlineData("abc", null)]
    public void Reads_times(string text, long? ms) => Assert.Equal(ms, TimeInput.Parse(text));
    [Fact] public void Changed_shortcut_replaces_defaults_and_wins_conflicts()
    {
        var changes = new Dictionary<string, string> { ["Mute"] = "S" };
        Assert.Equal(Command.Mute, ShortcutMap.Find("S", false, false, false, changes));
        Assert.Null(ShortcutMap.Find("M", false, false, false, changes));
        Assert.Equal("S", ShortcutMap.KeysFor(Command.Mute, changes));
    }
    [Fact] public void Shortcuts_match_vlc()
    {
        Assert.Equal(Command.Back300, ShortcutMap.Find("Left", true, false, true));
        Assert.Equal(Command.Snapshot, ShortcutMap.Find("S", false, true, false));
        Assert.Equal(Command.Back5, ShortcutMap.Find("Left", false, false, false));
        Assert.Equal(Command.Forward5, ShortcutMap.Find("Right", false, false, false));
    }
}
