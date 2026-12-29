using System.Text.Json;
using System.Text.Json.Serialization;
using LibVLCSharp.Shared;
using WinVLC.Core;
using WinVLC.Services;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.System;
using Windows.UI.Core;

namespace WinVLC.Pages;

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(VlcOption[]))]
internal sealed partial class OptionsJson : JsonSerializerContext;

public sealed partial class VlcOption
{
    public string Name { get; set; } = ""; public string Module { get; set; } = ""; public string Section { get; set; } = "";
    public string Label { get; set; } = ""; public string Text { get; set; } = ""; public string Type { get; set; } = "text";
    public string[] Choices { get; set; } = []; public string? Default { get; set; } public double? Min { get; set; } public double? Max { get; set; }

    private static VlcOption[]? _all;
    /// <summary>Loaded only when Settings is opened, so it costs nothing at startup.</summary>
    public static VlcOption[] All => _all ??= JsonSerializer.Deserialize(typeof(VlcOption).Assembly.GetManifestResourceStream("vlc-options.json")!, OptionsJson.Default.VlcOptionArray)!;
}

public sealed partial record SettingRow(string Label, string Detail, string Value, object Source) { public override string ToString() => $"{Label}: {Value}"; }

public sealed partial class SettingsPage : Page
{
    private static readonly string[] Common = ["avcodec-hw", "file-caching", "network-caching", "disc-caching", "audio-language", "sub-language", "sub-autodetect-file", "sub-autodetect-path", "subsdec-encoding", "freetype-font", "freetype-rel-fontsize", "freetype-color", "freetype-outline-thickness", "sub-margin", "spdif", "audio-replay-gain-mode", "audio-filter", "video-filter", "deinterlace", "deinterlace-mode", "postproc-q", "audio-visual", "http-proxy", "snapshot-path", "snapshot-format"];
    private static bool _needsRestart;
    private bool _loading = true;

    public SettingsPage()
    {
        InitializeComponent();
        Theme.SelectedItem = App.Settings.Theme;
        ResumeSwitch.IsOn = App.Settings.ResumePlayback;
        PauseSwitch.IsOn = App.Settings.PauseWhenMinimized;
        FinishSwitch.IsOn = App.Settings.CloseWhenFinished;
        UpdateSwitch.IsOn = App.Settings.AutoUpdate;
        Versions.Text = $"WinVLC {UpdateService.AppVersion} with VLC engine {UpdateService.EngineVersion}";
        Loaded += (_, _) => { App.Updates.Changed += ShowUpdate; ShowUpdate(); };
        Unloaded += (_, _) => App.Updates.Changed -= ShowUpdate;
        Folders.ItemsSource = App.Settings.Folders.ToArray();
        RestartBar.IsOpen = _needsRestart;
        _loading = false;
    }

    private int Tab => Tabs.Items.IndexOf(Tabs.SelectedItem);
    private void OnTab(SelectorBar s, SelectorBarSelectionChangedEventArgs e) => Fill();
    private void OnFilter(object s, TextChangedEventArgs e) { if (Tab == 0 && Filter.Text.Length > 0) Tabs.SelectedItem = Tabs.Items[1]; else Fill(); }

    private void Fill()
    {
        if (Rows is null) return;
        General.Show(Tab == 0); Rows.Show(Tab != 0);
        var words = Filter.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        bool Match(string text) => words.All(w => text.Contains(w, StringComparison.OrdinalIgnoreCase));
        if (Tab == 1)
        {
            // Unfiltered, show changed options and the ones people actually look for; searching covers everything.
            var options = words.Length > 0
                ? VlcOption.All.Where(o => Match($"{o.Label} {o.Name} {o.Module} {o.Section} {o.Text}")).OrderByDescending(o => Match($"{o.Label} {o.Name}"))
                : VlcOption.All.Where(o => App.Settings.Engine.ContainsKey(o.Name)).Concat(Common.Select(n => VlcOption.All.FirstOrDefault(o => o.Name == n)).OfType<VlcOption>()).Distinct();
            Rows.ItemsSource = options.Select(o => new SettingRow(o.Label, $"{o.Module} · {o.Name}", App.Settings.Engine.TryGetValue(o.Name, out var v) ? v switch { "true" => "On", "false" => "Off", _ => v } : "Standard", o)).ToArray();
        }
        else if (Tab == 2)
            Rows.ItemsSource = Enum.GetValues<Command>().Select(c => new SettingRow(Words(c.ToString()), "", ShortcutMap.KeysFor(c, App.Settings.Shortcuts), c)).Where(r => Match(r.Label + " " + r.Value)).ToArray();
    }

    private static string Words(string name) => System.Text.RegularExpressions.Regex.Replace(name, "(?<=[a-z])(?=[A-Z0-9])", " ");

    private async void OnRow(object s, ItemClickEventArgs e)
    {
        switch (((SettingRow)e.ClickedItem).Source) { case VlcOption o: await EditOption(o); break; case Command c: await EditShortcut(c); break; }
        Fill();
    }

    private async Task EditOption(VlcOption o)
    {
        var now = App.Settings.Engine.GetValueOrDefault(o.Name);
        FrameworkElement input; Func<string> read;
        switch (o.Type)
        {
            case "bool": var t = new ToggleSwitch { IsOn = (now ?? o.Default) == "true" }; input = t; read = () => t.IsOn ? "true" : "false"; break;
            case "choice": var c = new ComboBox { ItemsSource = o.Choices, SelectedItem = now, MinWidth = 240 }; input = c; read = () => c.SelectedItem as string ?? ""; break;
            case "integer" or "float": var n = new NumberBox { Value = double.TryParse(now, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : double.NaN, Minimum = o.Min ?? double.MinValue, Maximum = o.Max ?? double.MaxValue, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline }; input = n; read = () => double.IsNaN(n.Value) ? "" : o.Type == "integer" ? ((long)n.Value).ToString() : n.Value.ToString(System.Globalization.CultureInfo.InvariantCulture); break;
            default: var x = new TextBox { Text = now ?? "" }; input = x; read = () => x.Text.Trim(); break;
        }
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(input, o.Label);
        var panel = new StackPanel { Spacing = 12, Children = { new TextBlock { Text = o.Text, TextWrapping = TextWrapping.Wrap }, input } };
        var ask = new ContentDialog { XamlRoot = XamlRoot, RequestedTheme = ActualTheme, Title = o.Label, Content = new ScrollViewer { Content = panel }, PrimaryButtonText = "Save", SecondaryButtonText = "Use standard", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary };
        var result = await ask.ShowAsync();
        if (result == ContentDialogResult.None) return;
        var value = result == ContentDialogResult.Primary ? read() : "";
        if (value == (now ?? "")) return;
        if (value.Length == 0) App.Settings.Engine.Remove(o.Name);
        else
        {
            var trial = new AppSettings { Engine = { [o.Name] = value } };
            if (!await Task.Run(() => Accepts(EngineOptions.Build(trial)))) { App.Window.ShowOsd("The engine does not accept that value, so it was not saved"); return; }
            App.Settings.Engine[o.Name] = value;
        }
        App.SaveSettings();
        RestartBar.IsOpen = _needsRestart = true;
    }

    /// <summary>Starts a throwaway engine with the option, because one bad option would stop the real one.</summary>
    public static bool Accepts(string[] options) { try { WinVLC.Services.PlayerService.LoadEngine(); using var _ = new LibVLC(options); return true; } catch (VLCException) { return false; } }

    private async Task EditShortcut(Command c)
    {
        var keys = "";
        var shown = new TextBlock { Text = "Press the new keys", FontSize = 20, HorizontalAlignment = HorizontalAlignment.Center };
        var target = new Button { Content = shown, HorizontalAlignment = HorizontalAlignment.Stretch, MinHeight = 80 };
        target.PreviewKeyDown += (_, e) =>
        {
            static bool Down(VirtualKey k) => InputKeyboardSource.GetKeyStateForCurrentThread(k).HasFlag(CoreVirtualKeyStates.Down);
            if (e.Key is VirtualKey.Tab or VirtualKey.Escape or VirtualKey.Control or VirtualKey.Shift or VirtualKey.Menu) return;
            keys = ShortcutMap.Combine(MainWindow.KeyName(e.Key), Down(VirtualKey.Control), Down(VirtualKey.Shift), Down(VirtualKey.Menu));
            shown.Text = ShortcutMap.Find(MainWindow.KeyName(e.Key), Down(VirtualKey.Control), Down(VirtualKey.Shift), Down(VirtualKey.Menu), App.Settings.Shortcuts) is { } used && used != c ? $"{keys} (replaces {Words(used.ToString())})" : keys;
            e.Handled = true;
        };
        var ask = new ContentDialog { XamlRoot = XamlRoot, RequestedTheme = ActualTheme, Title = Words(c.ToString()), Content = target, PrimaryButtonText = "Save", SecondaryButtonText = "Use standard", CloseButtonText = "Cancel" };
        ask.Opened += (_, _) => target.Focus(FocusState.Programmatic);
        var result = await ask.ShowAsync();
        if (result == ContentDialogResult.Primary && keys.Length > 0)
        {
            foreach (var old in App.Settings.Shortcuts.Where(p => p.Value == keys).Select(p => p.Key).ToArray()) App.Settings.Shortcuts.Remove(old);
            App.Settings.Shortcuts[c.ToString()] = keys;
        }
        else if (result == ContentDialogResult.Secondary) App.Settings.Shortcuts.Remove(c.ToString());
        App.SaveSettings();
    }

    private void ShowUpdate() { UpdateStatus.Text = App.Updates.Status; UpdateStatus.Show(App.Updates.Status.Length > 0); UpdateButton.IsEnabled = !App.Updates.IsBusy; }
    private void OnAutoUpdate(object s, RoutedEventArgs e) { if (_loading) return; App.Settings.AutoUpdate = UpdateSwitch.IsOn; App.SaveSettings(); }
    private async void OnUpdate(object s, RoutedEventArgs e) => await App.Updates.CheckAsync();

    private void OnTheme(object s, SelectionChangedEventArgs e) { if (_loading) return; App.Settings.Theme = (string)Theme.SelectedItem; App.SaveSettings(); App.Window.ApplyTheme(); }
    private void OnResume(object s, RoutedEventArgs e) { if (_loading) return; App.Settings.ResumePlayback = App.Player.ResumePlayback = ResumeSwitch.IsOn; App.SaveSettings(); }
    private void OnPause(object s, RoutedEventArgs e) { if (_loading) return; App.Settings.PauseWhenMinimized = PauseSwitch.IsOn; App.SaveSettings(); }
    private void OnFinish(object s, RoutedEventArgs e) { if (_loading) return; App.Settings.CloseWhenFinished = FinishSwitch.IsOn; App.SaveSettings(); }
    private void OnClear(object s, RoutedEventArgs e) { App.Resume.Clear(); App.Window.ShowOsd("Watch history cleared"); }
    private void OnVlc(object s, RoutedEventArgs e) => App.Window.OpenInVlc();
    private async void OnAddFolder(object s, RoutedEventArgs e) { if (await App.Window.PickFolderAsync() is { } f && !App.Settings.Folders.Contains(f, StringComparer.OrdinalIgnoreCase)) { App.Settings.Folders.Add(f); await FoldersChanged(); } }
    private async void OnRemoveFolder(object s, RoutedEventArgs e) { if (Folders.SelectedItem is string f) { App.Settings.Folders.Remove(f); await FoldersChanged(); } }
    private async Task FoldersChanged() { App.SaveSettings(); Folders.ItemsSource = App.Settings.Folders.ToArray(); await App.Library.RefreshAsync(); }
    private void OnRestart(object s, RoutedEventArgs e) { App.SaveSettings(); App.Updates.Restart(); }
}
