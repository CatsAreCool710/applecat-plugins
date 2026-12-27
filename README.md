# Plugins for AppleCat

Plugins for [AppleCat](https://github.com/CatsAreCool710/applecat.windows), an IRC client. Each comes as one file that ends in `.applecat`. Press Enter on it in File Explorer: AppleCat shows what it is, who made it and its license, and asks before installing it. `/plugin install FILE` does the same without asking.

Once a plugin is loaded, its settings have a page of their own in AppleCat's settings.

## NowPlaying

`/np` tells the conversation what is playing in Spotify, Brave or any other player or browser that works with the media keys of Windows. `/np -me` tells only you.

- `/np auto` announces each new track in this channel or private chat, until you type it again. The Announcing tab in its settings has all the places, how long a track plays first, and how often at most.
- `/np play`, `/np pause`, `/np next` and `/np previous` are for the player, and `/np list` shows what every player has open.
- `/np settings` opens its settings.

- **What /np says** starts as `/me is listening to $track[ on $player]`. Choose one of the presets, with the album, the time or everything, or write your own. With `/me` in front it is an action. Videos have a format of their own, for players that tell which it is.
- **Players to ignore** keeps a browser out of it, for example.
- **Include what is paused** also takes what you just paused.
- Variables: `$track` (artist and title), `$artist`, `$title`, `$subtitle`, `$album`, `$albumartist`, `$genre`, `$tracknumber`, `$tracks`, `$length`, `$position`, `$remaining`, `$progress`, `$percent`, `$endsat`, `$speed`, `$shuffle`, `$repeat`, `$mediatype`, `$playstate`, `$player` (the app) and `$players` (every app that has something open).

## SystemInfo

`/sysinfo` tells the conversation about your computer. `/sysinfo -me` tells only you.

- `/sysinfo cpu memory` tells only those parts, and `/sysinfo list` shows you every part with its name.
- Some parts say something about you, such as your screen reader or the name of the computer. The list marks them, and none of them is in what it says at first.
- `/sysinfo settings` opens its settings.

- **What /sysinfo says** decides which details are in it, and in what order.
- **Units** writes sizes in MB, GB or TB, whichever fits, or always in the one you choose.
- **Sizes**, **Decimal places of sizes**, **Time since restart** and **Storage** decide how they are written.
- Variables: `$sysname`, `$sysrelease`, `$sysbuild`, `$sysarch`, `$cpu`, `$cores`, `$gpu`, `$board`, `$memory`, `$memoryused`, `$memoryfree`, `$storage`, `$screen`, `$battery` and `$uptime`.

## Writing a format

A player doesn't always know the album, and not every computer has a battery. Put such a part in brackets, and it is left out when there is nothing to fill in: `/me is listening to $track[ from $album][ ($player)]`.

The variables of both work in aliases, messages, CTCP replies and scripts too, while the plugin is loaded.

## Building

```sh
scripts/setup-dev.sh
scripts/pack.sh
```

The packages are then in `artifacts/packages`. `scripts/check.sh` runs every check and test. How plugins are written is in [AppleCat's guide](applecat.core/docs/scripting.md).

## How these plugins are made

Much of the code and text of these plugins is written with AI coding tools, mainly Claude, directed by their maintainer, a programmer who uses a screen reader every day and decides what goes in and how they work. Changes are built and tested automatically before they are committed.

Even so, AI can get things wrong in ways that aren't obvious. If something is off, please [report it](https://github.com/CatsAreCool710/applecat-plugins/issues). If software made with AI isn't for you, that's completely fine, and no hard feelings: there are plenty of other good IRC clients.

## License

Copyright (C) 2026 Jeremiah Ticket. Free software under the [GNU General Public License](LICENSE), version 3 or, at your option, any later version. It comes without any warranty.
