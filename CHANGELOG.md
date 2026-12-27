# Changes

Every plugin has a version of its own, in its `package.json`, with what changed in it. That is what people see before they update.

## Unreleased

### Added

- MediaControl 1.0.0: `/media` plays, pauses, goes to the next or previous track, seeks, and changes the volume, shuffle, repeat and speed of the player that is open.
- NowPlaying 1.4.0: `$trackurl`, the link of what plays, works with browsers on Windows.
- NowPlaying 1.4.0: players to prefer when several play at once.
- NowPlaying 1.3.0: works with VLC, foobar2000, Winamp, WACUP, mpv, SMPlayer, MPC-HC, MPC-BE and PotPlayer too.
- NowPlaying 1.3.0: works on Linux, with every player that tells what it plays there, and has `$trackyear`, `$disc`, `$composer` and `$trackurl`.
- NowPlaying 1.3.0: **Announce new tracks here** in the settings of each channel and private chat, `/np auto list` and `/np all`. Turning it on announces what plays already too.
- NowPlaying 1.3.0: titles to ignore, the volume, and what only the file knows, such as the bitrate.
- SystemInfo 1.4.0: works on Linux.
- SystemInfo 1.4.0: far more to tell, such as the memory's type, the drives and monitors by name, how busy the graphics are, and the health of the battery.
- SystemInfo 1.3.0: a preset for everything, and one that has what says something about you too.
- NowPlaying 1.2.0: says which app plays it, has presets and a format for videos, and more variables: `$percent`, `$endsat`, `$shuffle`, `$repeat` and `$players`.
- SystemInfo 1.2.0: large sizes in TB and small ones in MB, or always in the unit you choose, and presets.
- NowPlaying 1.1.0: `/np`, with a format and variables. It can announce new tracks.
- SystemInfo 1.1.0: `/sysinfo`, with a format and variables, or for one part at a time.

### Removed

- NowPlaying 1.3.0: `/np play`, `/np pause`, `/np next` and `/np previous`.

### Fixed

- SystemInfo 1.4.0: names a second graphics card that no screen uses, and long names of sound devices in full.

### Fixed

- NowPlaying 1.4.0: an announcement is about its own track, old answers aren't told as new, and one stuck player doesn't hide the others.
- NowPlaying 1.4.0: the names of more apps from the Microsoft Store, and Winamp's title when it runs along the taskbar.
- SystemInfo 1.4.1: a slow desktop on Linux doesn't hold up AppleCat.
