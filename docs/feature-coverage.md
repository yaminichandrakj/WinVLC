# What happened to each VLC feature

Checked against VLC 3.0.24's menus and dialogs. "WinVLC" means built in. "Opens in VLC" means the
engine does not offer it to other apps, so WinVLC sends you to your installed VLC
(More > Open in VLC, or Settings > Open VLC).

| VLC feature | Where it is now |
|---|---|
| Open files, folder, disc, network address, capture device, screen | WinVLC: Home, Network |
| Network devices and shares | WinVLC: Network > Find devices |
| Save playlist | WinVLC: Play queue > Save as playlist |
| Convert, record, stream over HTTP | WinVLC: More |
| Speed, jumps, jump to time, bookmarks, chapters, titles, A-B loop, next frame | WinVLC: More, shortcuts |
| Audio track, device, stereo mode, equalizer, delay | WinVLC: More, Effects, Sync |
| Compressor, spatializer, stereo widener, visualizations | WinVLC: Settings > search by name, needs a restart |
| Video track, zoom, aspect ratio, crop, deinterlace, snapshot, always on top | WinVLC: More, Effects |
| Brightness, contrast, saturation, gamma, hue | WinVLC: Effects |
| Rotate, sharpen, wall, logo, text overlay and other filters | WinVLC: Settings > search by name, needs a restart |
| Subtitle file, track, delay, font and size | WinVLC: Subtitles button, Sync, Settings |
| Media information, codec details, statistics | WinVLC: More > Media information (tags are read-only) |
| Preferences | WinVLC: 1,339 engine options, searchable. Window, remote-control and service options are left out |
| Hotkeys | WinVLC: Settings > Keyboard shortcuts. System-wide hotkeys: media keys only |
| Cast to a device | WinVLC: More > Cast to device |
| Editing tags | Opens in VLC |
| Extensions, including VLSub subtitle download | Opens in VLC |
| Web, telnet and console remote control | Opens in VLC |
| Streams other than HTTP, and the VLM scheduler | Opens in VLC |
| Program guide, teletext, live picture effects without a restart, message log | Opens in VLC |
| Skins and toolbar editor | Replaced by WinVLC's own interface |
| WebM video export | Not possible: VLC 3.0.24 has no WebM video encoder either. Ogg Theora is offered |

## Tested and not tested
Tested in the running app or on the real engine: playback, seek, pause, queue, resume, damaged and missing
files, equalizer panel, media information, snapshot, file recording, bookmarks, mini player, full screen,
light and dark mode, all six convert formats, HTTP streaming, and that the engine accepts all 1,339 options.

- **Subtitles:** built-in tracks, a file next to the film, a file added by hand, and turning them off.
- **Keyboard shortcuts:** every default one, with real key presses. Left and Right skip 5 seconds. Another program can claim keys such as
  Ctrl+Alt+Left for the whole PC, and then WinVLC never sees them. Change them in Settings.
- **Casting:** finding a device, playing H.264 video, pausing and returning to the PC, using a simulated
  Chromecast. Not tried on a real TV, or with video that has to be converted first.
- **Updates:** downloading, checking and playing with an engine from VideoLAN.

Built but not tested: discs, cameras, network shares, recording a live stream, media keys and drag and drop.
