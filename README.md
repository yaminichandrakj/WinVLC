# WinVLC

VLC media player with a Windows 11 look. It plays everything VLC plays, using VLC's own engine, in an app that feels at home on Windows 11.

WinVLC is an unofficial project. It isn't made by or connected to VideoLAN, the people behind VLC.

![Home, with a film to continue and recently added videos](docs/images/home.png)

## Features

- **Plays almost anything.** The same formats and graphics-card decoding as VLC 3.0, with about the same processor use.
- **Continue where you left off.** Long films and episodes carry on from the same place, and wait for you on Home.
- **Controls that get out of the way.** Video fills the window. Subtitles, audio tracks and speed are one click away.
- **Your library.** Videos and music from the folders you choose, with search, playlists and a play queue.
- **VLC's tools, easier to find.** Equalizer, picture effects, subtitle sync, bookmarks, recording, snapshots and converting.
- **VLC's keyboard shortcuts.** The ones you know still work, and you can change any of them.
- **Cast to your TV.** Finds Chromecast devices on every network your PC is on.
- **Over 1,300 settings.** Every playback option VLC has, in one searchable list.
- **Stays up to date.** Gets new versions by itself, and security fixes for the engine straight from VideoLAN.

![A video playing, with the controls showing](docs/images/player.png)

![Settings, with updates](docs/images/settings.png)

## Install

1. Download the installer from the [latest release](https://github.com/yaminichandrakj/WinVLC/releases/latest) and run it.
2. If Windows shows a blue warning, choose More info, then Run anyway. It appears because the installer isn't code-signed.
3. Open WinVLC. It shows what's in your Videos and Music folders. You can add others in Settings.
4. To open files with it, right-click a video and choose Open with. To make it your usual player, choose it in Windows Settings under Apps, Default apps.

You need Windows 11 on a 64-bit Intel or AMD PC. You don't need VLC installed, but the few VLC tools WinVLC can't include open in it if you have it. [See the full list](docs/feature-coverage.md).

The first time you cast, Windows asks whether to let WinVLC use the network. Choose Allow, because the TV fetches the video from your PC.

To uninstall, use Installed apps in Windows Settings. Your settings stay in `%LOCALAPPDATA%\WinVLC`, so delete that folder too if you want them gone.

## Updates

Once a day, WinVLC checks two places:

- **GitHub**, for a new version of WinVLC.
- **VideoLAN**, for a new VLC 3.0 engine. The download is only used if its checksum matches, every program file in it is signed by VideoLAN, and it starts correctly.

Updates download in the background and are used the next time you open the app. It skips metered connections. You can turn this off or check yourself in Settings.

## Privacy

There's no account, tracking or advertising. Your library, history and settings stay on your PC. WinVLC goes online to check for updates, and when you open a network address, look for devices or cast.

## Build from source

You need the .NET 10 SDK, Visual Studio's C++ build tools, and VLC 3.0.24 installed, which supplies a few engine modules.

    dotnet test tests/WinVLC.Core.Tests
    powershell -File tools/release.ps1 -Version 1.0.0

Set `WINVLC_DATA` to a folder to keep a separate copy of the settings while testing.

## Licence

WinVLC is free software under the [GNU GPL, version 2 or later](LICENSE). It includes VLC's engine by VideoLAN under the GPL and LGPL, whose source is at [videolan.org](https://www.videolan.org/vlc/download-sources.html). [Everything it uses](THIRD-PARTY.md).

VLC, VideoLAN and the traffic cone are trademarks of VideoLAN.
