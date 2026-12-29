using LibVLCSharp.Shared;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Velopack;
using WinVLC.Services;

namespace WinVLC;

public static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args is ["--check-engine", var folder]) return StartsEngine(folder);
        // The installer runs the app for a moment to finish installing, updating or removing it.
        VelopackApp.Build().SetAutoApplyOnStartup(false)
            .OnAfterInstallFastCallback(_ => OpenWith.Register()).OnAfterUpdateFastCallback(_ => OpenWith.Register())
            .OnBeforeUninstallFastCallback(_ => OpenWith.Remove()).Run();
        WinRT.ComWrappersSupport.InitializeComWrappers();
        Application.Start(_ =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
            new App();
        });
        return 0;
    }

    private static int StartsEngine(string folder)
    {
        try { LibVLCSharp.Shared.Core.Initialize(folder); using var engine = new LibVLC("--no-video-title-show"); using var player = new MediaPlayer(engine); return 0; }
        catch (Exception) { return 1; }
    }
}
