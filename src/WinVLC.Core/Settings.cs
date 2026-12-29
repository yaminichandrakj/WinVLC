namespace WinVLC.Core;

public sealed class AppSettings
{
    public string Theme { get; set; } = "System";
    public List<string> Folders { get; set; } = [];
    public int Volume { get; set; } = 100;
    public bool ResumePlayback { get; set; } = true;
    public bool PauseWhenMinimized { get; set; }
    public bool AutoUpdate { get; set; } = true;
    public DateTime LastUpdateCheck { get; set; }
    public bool CloseWhenFinished { get; set; }
    public Dictionary<string, List<long>> Bookmarks { get; set; } = [];
    public List<string> RecentStreams { get; set; } = [];
    /// <summary>Engine options the user changed, by VLC option name.</summary>
    public Dictionary<string, string> Engine { get; set; } = [];
    /// <summary>Shortcuts the user changed: command name to key.</summary>
    public Dictionary<string, string> Shortcuts { get; set; } = [];
    /// <summary>Extra VLC options, one per line, exactly as VLC's command line takes them.</summary>
    public string ExtraOptions { get; set; } = "";
}

public static class EngineOptions
{
    public static string[] Build(AppSettings s)
    {
        // Skipping frames to catch up can drop the opening keyframe and garble the picture until the next one.
        var list = new List<string> { "--no-skip-frames", "--no-video-title-show" };
        foreach (var (name, value) in s.Engine)
            list.Add(value switch { "true" => $"--{name}", "false" => $"--no-{name}", _ => $"--{name}={value}" });
        list.AddRange(s.ExtraOptions.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Where(o => o.StartsWith("--")));
        return [.. list];
    }
}
