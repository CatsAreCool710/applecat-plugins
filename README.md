# Plugins for AppleCat

Plugins for [AppleCat](https://github.com/CatsAreCool710/applecat.windows), an IRC client. Each comes as one file that ends in `.applecat`. Open it in File Explorer, the Finder or the like: AppleCat shows what it is, who made it and its license, and asks before installing it. `/plugin install FILE` does the same without asking.

Where nothing else is said, a plugin works on every system that AppleCat does. AppleCat doesn't install one that isn't for yours.

Once a plugin is loaded, its settings have a page of their own in AppleCat's settings.

## AiUsage

`/aiusage` tells others how much you have used Codex or Claude Code, with its model, your limits and today's tokens. It can announce it while you work, and tell you when one is done or needs your answer. For Windows. [All about it](plugins/AiUsage/README.md).

## BrowserExtras

`/www` tells others about the page that is open in Firefox, Chrome, Brave, Edge or another relative of theirs, and `/pages` lists your tabs. For Windows and the Mac, without Firefox on the Mac. [All about it](plugins/BrowserExtras/README.md).

## ChannelGuard

Looks after channels where you are an operator: `/protect` against floods and unwanted words, `/autoop` and `/autovoice` for people you know, `/modelock` for the modes, and `/clones`. [All about it](plugins/ChannelGuard/README.md).

## FileServers

`/packs` searches the files that bots offer in channels, and gets what you want one after another. [All about it](plugins/FileServers/README.md).

## MediaControl

`/media` plays, pauses, seeks and changes the volume of the music or video that plays on this computer. Only you hear of it. For Windows, Linux and the Mac, where it can't control browsers. [All about it](plugins/MediaControl/README.md).

## NowPlaying

`/np` tells this channel or chat what is playing in Spotify, Brave, VLC or nearly any other player or browser, and can announce each new track. For Windows, Linux and the Mac, which has [fewer players](plugins/NowPlaying/README.md#on-the-mac). [All about it](plugins/NowPlaying/README.md).

## RoomTemps

`/roomtemp` tells others how warm your rooms are, from the Sensibo controllers of your air conditioners. It can announce it. It needs an API key of your Sensibo account. [All about it](plugins/RoomTemps/README.md).

## SystemInfo

`/sysinfo` tells this channel or chat about your computer, all of it or only the parts you choose, and `/netstats` how much the network was used. For Windows, Linux and the Mac, each with the parts that it can tell. [All about it](plugins/SystemInfo/README.md).

## Adding yours

[CONTRIBUTING.md](CONTRIBUTING.md) tells how to send a plugin, with one in each pull request. To begin one of your own, use the [plugin template](https://github.com/CatsAreCool710/applecat-plugin-template): it has an example that works and makes packages by itself.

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
