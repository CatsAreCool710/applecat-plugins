# Plugins for AppleCat

Plugins for [AppleCat](https://github.com/CatsAreCool710/applecat.windows), an IRC client. Each comes as one file that ends in `.applecat`. Press Enter on it in File Explorer: AppleCat shows what it is, who made it and its license, and asks before installing it. `/plugin install FILE` does the same without asking.

Once a plugin is loaded, its settings have a page of their own in AppleCat's settings.

## AiUsage

Tells others how much you have used the AI coding tool that you work with. It knows Claude Code and Codex, and takes the one that you used last.

- `/aiusage` tells this conversation the tool, its model, how much of your limits you have used, and how many tokens it read and wrote today. `/aiusage -me` tells only you.
- `/aiusage claude` and `/aiusage codex` are about that one.
- `/aiusage auto on` announces it in this channel or private chat while you work, at most once an hour and only when you used the tool since. `/aiusage auto off` ends it, and `/aiusage auto list` shows where it is on. **Announce your AI usage here while you work**, in Conversation settings, does the same.
- `/aiusage list` shows every tool that you used in the last 7 days. Only you see it.
- Its settings have what `/aiusage` says, which tool it is about, and how often it is announced. The variables are `$aiagent`, `$aimodel`, `$aiusage`, `$aireset`, `$aitokens` and `$airepeated`.
- **Hear your AI usage** and **Tell your AI usage** are in the Tools menu, and can have keys.

It reads the files that these tools keep on this computer, and takes only numbers, times and the name of the model from them. What you say to a tool, and the names of your folders, are never told or kept. It asks no website or service itself, and never looks at how you are logged in.

Codex writes down how much of your limits you have used. Claude Code doesn't always, so the plugin starts it for a moment with its own command `/usage` when nothing new is known. Claude Code then asks its maker, as it does when you type that. It takes no tokens, and happens only when you use `/aiusage` or an announcement is due, at most every 10 minutes. **Ask Claude Code for your limits when nothing new is known about them**, in the settings, turns it off. It isn't needed with the extension [plain-usage](https://github.com/liseo21/plain-usage) when its **Save the figures for other programs** is on.

## BrowserExtras

Tells others about the page that you have open in Firefox, Chrome, Brave, Edge or another relative of theirs, and lists your tabs. It is for Windows.

- `/www` tells this conversation the title and link of the page in the browser window that you used last. `/www -me` tells only you.
- `/pages` lists the open tabs of every browser, with which of them plays sound. `/pages cat` has only those with that word. You can tell this conversation about one, or copy its link or title. Only you see the list.
- Its settings have what `/www` says, and browsers to ignore. The variables are `$pagetitle`, `$pageurl`, `$pagesite`, `$browser` and `$pagecount`.
- Both are in the Extras menu, under Browser, and can have keys.

Browsers give the names of all their tabs, but only the link of the one that each window shows. Links are told without what sites add to follow you. A page in a private window is never told, and neither is one on your own network, or with something like a password in its link. Nothing is asked of any website or service.

## ChannelGuard

Looks after channels where you are an operator. It works by itself, and everything is off until you turn it on for a channel. For what you do by hand, AppleCat has Channel tools.

- `/protect on` warns, kicks and then bans people who flood, repeat themselves, write in capitals or use words you don't want. What counts, how many times, and what happens each time are in its settings, and the words can be different in every channel. Operators and people with voice are left alone, and so is what a bridge passes on.
- `/autoop add ann` and `/autovoice add ann` give ann op or voice whenever ann joins. People are known by their account, or by a mask with a host such as `*!*@example.org`, and never by the nick alone, since anyone can take that.
- `/modelock +nt-s` puts the modes back when someone changes them. `/modelock off` ends it.
- `/clones` lists people with the same address. **Tell me when several people here have the same address** says it as they join.

All of this is in Conversation settings too, and under Channel guard in the Conversation menu.

## FileServers

For channels where bots offer files. It collects what they offer, to search through, and gets what you want one after another.

- `/packs` lists every file that was offered, and `/packs cat song` those with both words in their name. Get asks for the chosen ones.
- `/packs get Bot 3, 5-8` asks for packs by their number.
- `/packs list Bot` asks a bot for the list of all its files, and adds them when the list comes. `/packs read FILE` does the same with a list that you have.
- `/packs wanted` shows what you are waiting for, and `/packs stop` gives up on all of it.
- `/packs quiet` stops the offers in this channel from being read out. They are still collected.

AppleCat takes the files that you asked for without asking you again, when they come from that bot and have that name. A setting turns this off.

## MediaControl

`/media` controls the music or video that plays on this computer, in Spotify, Brave, VLC or nearly any other player or browser. Only you hear of it.

- `/media` tells what plays, how far it is, and how loud.
- `/media play`, `pause`, `toggle`, `stop`, `next` and `prev`.
- `/media forward` and `back` go 10 seconds, or as far as you type: `/media back 1:00`. `/media seek 2:30` goes to a place, and `/media seek 50%` to the middle.
- `/media volume 40`, `up`, `down` or `+5` changes the player's own volume, not that of the computer. `/media mute` turns its sound off and back on.
- `/media shuffle`, `/media repeat off`, `track` or `all`, and `/media speed 1.5`.
- `/media list` has every player that is open. `/media use VLC` always controls that one, and `/media use auto` goes back to whichever plays. `/media next -player VLC` is for once.
- `/media settings` opens its settings: the player, those to leave alone, how far forward and back go, how much the volume changes, and what you hear after a command.

**Media** in the Extras menu has play or pause, next, previous, stop, louder and quieter. They have no keys at first, and Keyboard shortcuts in Settings can give them some.

A player decides what other programs can do with it, and you are told when it doesn't let them. On Windows, players that work with the media keys usually take play, pause, next and previous, and some of them the rest. VLC, foobar2000, Winamp, WACUP, mpv, SMPlayer, MPC-HC, MPC-BE and PotPlayer are controlled through their window when they don't. That has play, pause, next and previous, and also seeking in Winamp, WACUP and PotPlayer, and shuffle and repeat in the first two. The volume is there while the player makes sound. On Linux it goes over D-Bus, and most players take nearly everything.

## NowPlaying

`/np` tells the conversation what is playing in Spotify, Brave, VLC or nearly any other player or browser. `/np -me` tells only you.

- `/np auto` announces each new track in this channel or private chat, until you type it again. **Announce new tracks here**, in Conversation settings, does the same. `/np auto list` shows where it is on.
- `/np all` tells every place where announcing is on.
- A track is only announced once it has played for 30 seconds, so none that you skip is, and in each place at most every 3 minutes. The Announcing tab in its settings changes both.
- `/np list` shows what every player has open.
- `/np settings` opens its settings.

- **What /np says** starts as `/me is listening to $track[ on $playedon]`. Choose one of the presets, with the album, the time or everything, or write your own. With `/me` in front it is an action. Videos have a format of their own, for players that tell which it is.
- **Players to ignore** keeps a browser out of it, for example.
- **Titles to ignore** leaves out advertisements, for example.
- **Include what is paused** also takes what you just paused.
- Variables: `$track` (artist and title), `$artist`, `$title`, `$subtitle`, `$album`, `$albumartist`, `$composer`, `$genre`, `$trackyear`, `$disc`, `$tracknumber`, `$tracks`, `$length`, `$position`, `$remaining`, `$progress`, `$percent`, `$endsat`, `$speed`, `$shuffle`, `$repeat`, `$mediatype`, `$playstate`, `$volume`, `$bitrate`, `$samplerate`, `$audiochannels`, `$audioformat`, `$bpm`, `$publisher`, `$trackcomment`, `$site`, `$playedon`, `$listposition`, `$trackurl`, `$player` (the app) and `$players` (every app that has something open). What the player doesn't tell is read from the file, such as the bitrate, year and composer. Which file it is can only be known from Winamp, WACUP, and players on Linux. The name of the file is never told to anyone. `$trackurl` is for Linux.

On Windows it knows every player that works with the media keys. VLC, foobar2000, Winamp, WACUP, mpv, SMPlayer, MPC-HC, MPC-BE and PotPlayer are read from the title of their window when they don't, which has no times. Winamp and WACUP answer more, so they have everything. On Linux it asks the players over D-Bus, as nearly all of them can be.

`$site` is the site that a browser plays from, such as YouTube, YouTube Music, Netflix or Spotify. It is found by the names of the tabs, so it also works for one in the background. Only well-known sites for music and videos are named, and nothing in a private window is. `$playedon` is the site, or the app when there is none. A site that you installed as an app goes by its own name.

`$trackurl` only uses what is on this computer. On Windows it has the page that Firefox, Chrome, Brave or Edge plays from, and nothing for Spotify's app, which doesn't tell its link. On Linux, Firefox and Spotify tell theirs, and Chrome and its relatives do with Plasma's browser integration.

## SystemInfo

`/sysinfo` tells the conversation about your computer. `/sysinfo -me` tells only you.

- `/sysinfo cpu memory` tells only those parts, and `/sysinfo list` shows you every part with its name.
- Some parts say something about you, such as your screen reader or the name of the computer. The list marks them, and none of them is in what it says at first.
- `/sysinfo settings` opens its settings.

- **What /sysinfo says** decides which details are in it, and in what order.
- **Units** writes sizes in MB, GB or TB, whichever fits, or always in the one you choose.
- **Sizes**, **Decimal places of sizes**, **Time since restart** and **Storage** decide how they are written.
- Variables:
  - The system: `$sysname`, `$sysrelease`, `$sysedition`, `$sysversion`, `$sysbuild`, `$sysarch`, `$installed`, `$packages`, `$desktop`, `$theme`, `$scale`, `$secureboot`, `$uptime`, `$uptimerecord`, `$started` and `$processes`.
  - The computer: `$model`, `$case`, `$board`, `$boardmaker`, `$boardname`, `$boardversion`, `$bios`, `$biosmaker`, `$biosversion` and `$biosdate`.
  - The processor: `$cpu`, `$physicalcores`, `$cores` (threads), `$cpuspeed`, `$cpuspeednow`, `$cpusocket`, `$cpubus`, `$cpumultiplier`, `$cpucache`, `$cpuload`, `$cputemp` and `$loadaverage`.
  - The graphics: `$gpu`, `$gpumemory`, `$gpumemoryused`, `$gpuload`, `$gpuspeed`, `$gputemp`, `$gpupower`, `$gpufan`, `$gpudriver`, `$screen`, `$screens` and `$monitors`.
  - The memory: `$memory`, `$memoryused`, `$memoryfree`, `$memoryload`, `$memorytype`, `$memorymodules`, `$memorymaker`, `$memorymost`, `$swap` and `$swapused`.
  - Drives and sound: `$storage`, `$drivespace`, `$storagefree`, `$storagetotal`, `$filesystem`, `$disks`, `$opticaldrives`, `$audio` and `$microphone`.
  - The battery: `$battery`, `$batterytime`, `$batteryhealth`, `$batterycycles` and `$powerplan`.
  - AppleCat: `$dotnet` and `$appmemory`.
  - What says something about you: `$screenreader`, `$contrast`, `$language`, `$connection`, `$networkadapter`, `$traffic`, `$received`, `$sent`, `$bandwidth`, `$download`, `$upload`, `$computername`, `$username` and `$privateaddress`.

It works on Windows and Linux. What a computer doesn't tell is blank, such as the temperature of the processor on Windows, which only an administrator can read.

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
