# WinVLC: a Windows 11 player on VLC's engine

WinVLC is an unofficial reskin built on VideoLAN's VLC engine.

## Why
VLC plays everything, but its interface is dated and hard to find your way around.
Keep what it can do and its speed; replace the interface with one that looks at least
as good as Windows Media Player and feels native to Windows 11.

## Goals
- Same engine as VLC 3.0.24, so the same formats and graphics-card decoding.
- Windows 11 look: Mica background, rounded corners, system light/dark mode and accent colour.
- Home, Videos, Music, Playlists, Network and Settings pages, with search and continue watching.
- Video fills the window; controls fade away. Subtitles, audio track and speed take one click.
- Equalizer, video effects, sync, streaming, conversion and recording in side panels.
- Searchable settings, VLC's keyboard shortcuts, drag and drop, mini player.
- Playback cost equal to VLC. Startup and memory measured against VLC and tuned.

## Not doing
- Changing, replacing or removing the installed VLC, or taking over file associations.
- Hiding gaps: any VLC feature the engine does not open to other apps is listed in
  `docs/feature-coverage.md` and opens in the installed VLC.

## Failure would be
Stuttering or slower playback than VLC, a VLC feature silently missing, or an
interface that looks like a web page instead of a Windows app.

## Approaches
1. VLC skin file: quick, but menus and settings stay old and Windows 11 effects are impossible.
2. New native app on VLC's engine: every screen is new, playback is the same. **Chosen.**
3. Modify VLC's own source: full access to everything, but a very heavy build and its
   older interface toolkit makes a true Windows 11 look hard.

## How it is made (builder's calls)
- C# on .NET 10 compiled to native code, WinUI 3 (Windows App SDK), LibVLCSharp, VideoLAN.LibVLC.Windows 3.0.24.
- The engine, video surface and tool panels load when first needed, not at startup.
- Building the release needs Microsoft's C++ build tools.
- Installed for one user by Velopack, with no admin rights. It adds itself to "Open with" and never takes over a file type.
- Two separate updates: the app from GitHub releases, and the VLC 3.0 engine from VideoLAN after its checksum and signatures are checked.
- Cast devices are found by WinVLC itself, because VLC only searches one network and WSL or a VPN is often the one it picks.
- Library, resume positions and settings are stored locally.
- Logic that needs no window lives in `WinVLC.Core`, with tests.
