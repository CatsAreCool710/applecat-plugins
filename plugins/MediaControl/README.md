# MediaControl

`/media` controls the music or video that plays on this computer. On Windows and Linux that is in Spotify, Brave, VLC or nearly any other player or browser, and on the Mac in Apple Music, Spotify, Apple TV, VLC and QuickTime Player. Only you hear of it.

- `/media` tells what plays, how far it is, and how loud.
- `/media play`, `pause`, `toggle`, `stop`, `next` and `prev`.
- `/media forward` and `back` go 10 seconds, or as far as you type: `/media back 1:00`. `/media seek 2:30` goes to a place, and `/media seek 50%` to the middle.
- `/media volume 40`, `up`, `down` or `+5` changes the player's own volume, not that of the computer. Up stops at 100% and leaves a higher volume alone. `/media mute` turns its sound off and back on. `/media unmute` turns it back on.
- `/media shuffle`, `/media repeat off`, `track` or `all`, and `/media speed 1.5`. Winamp and WACUP have repeat off and all.
- `/media list` has every player that is open. When two have the same name, use the number in the list, as in `/media use Chrome 2` or `/media pause -player "Chrome 2"`. `/media use VLC` always controls that one, and `/media use auto` goes back to whichever plays. `/media next -player VLC` is for once.
- `/media settings` opens its settings: the player, those to leave alone, how far forward and back go, how much the volume changes, and what you hear after a command.

**Media** in the Extras menu has play or pause, next, previous, stop, louder and quieter. They have no keys at first, and Keyboard shortcuts in Settings can give them some.

A player decides what other programs can do with it, and you are told when it doesn't let them. On Windows, players that work with the media keys usually take play, pause, next and previous, and some of them the rest. VLC, foobar2000, Winamp, WACUP, mpv, SMPlayer, MPC-HC, MPC-BE and PotPlayer are controlled through their window when they don't. That has play, pause, next and previous, and also seeking in Winamp, WACUP and PotPlayer, and shuffle and repeat in the first two. The volume is there while the player makes sound. On Linux it goes over D-Bus, and most players take nearly everything.

On the Mac it controls Apple Music, Spotify, Apple TV, VLC and QuickTime Player. When you first use `/media`, macOS asks for each of them that is open whether AppleCat may control it. If you say no, `/media` tells you so, and you can change it in System Settings, Privacy & Security, Automation. What they can't do from outside:

- Apple Music: speed.
- Spotify: speed, stop and repeat of one track. `/media repeat` goes between off and all there.
- Apple TV and VLC: shuffle, repeat and speed.
- QuickTime Player: next, previous and shuffle. It has one video at a time, so repeat is off or track.
- Browsers can't be controlled at all. They don't let other programs play, pause or seek there.

## Settings

- **Player to control, such as Spotify**: blank takes the one that plays.
- **Players to leave alone, such as Brave, Edge**. On the Mac the examples are VLC and Spotify.
- **Forward and back go by** and **Volume up and down change it by**: how far one step goes.
