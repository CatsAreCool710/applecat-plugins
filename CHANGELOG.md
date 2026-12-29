# Changes

Every plugin has a version of its own, in its `package.json`, with what changed in it. That is what people see before they update.

## Unreleased

### Added

- A category for every plugin. `/plugin find -category` lists them.
- CONTRIBUTING leads to a guide about writing plugins, with what goes wrong most often.
- NowPlaying 1.10.0, MediaControl 1.3.0, BrowserExtras 1.4.0 and SystemInfo 1.10.0 work on the Mac. macOS asks once for each player or browser whether AppleCat may, and only when you use a command that needs it.
- System info: /netstats, /appstats, /diskspace, /sysmem and /screens.
- Variables of every plugin begin with whose they are, such as `$np.track` and `$sysinfo.cpu`. In the plugin's own formats `$track` is enough.
- Every plugin has a README and a changelog of its own, and new ones need them.
- BrowserExtras 1.1.0: `/www` names the browser, takes one, and tells single parts; `/browsers` is new; private windows are known in every language.
- FileServers 1.1.0: requests go to the right channel, and only files with the name that was asked for are taken by themselves.
- NowPlaying 1.6.0, MediaControl 1.2.0 and SystemInfo 1.6.0: many smaller fixes.
- AiUsage 1.1.0: `/aiusage` tells single parts too, with 30 of them, 12 presets, more settings, and numbers that match what the tools write down.
- ChannelGuard 1.1.0: automatic op and voice reach the right people, also by address, after netsplits, and never against another operator.
- RoomTemps 1.0.0: `/roomtemp` tells others how warm your rooms are, from your Sensibo controllers, in formats and variables of your own, and can announce it.
- AiUsage 1.0.0: `/aiusage` tells others how much you have used Claude Code or Codex, and can announce it while you work.
- BrowserExtras 1.0.0: `/www` tells others the page that is open in your browser, and `/pages` lists the open tabs to tell about or copy one.
- NowPlaying 1.5.0: names the site that plays, such as YouTube or Netflix, and sites that are installed as an app. It is in the Extras menu too.
- MediaControl 1.1.0: Stop, Louder and Quieter in its menu.
- SystemInfo 1.5.0: caches, socket, bus and multiplier of the processor; temperature, power, fan and speed of the graphics; space on each drive; the parts of the main board and firmware; traffic now; and the longest that the computer was on.
- FileServers 1.0.0: `/packs` searches the files that bots offer, gets them one after another, reads the lists that bots send, and can keep offers from being read out.
- ChannelGuard 1.0.0: looks after channels where you have op. `/protect` warns, kicks and bans for floods, repeats, capitals and unwanted words, `/autoop` and `/autovoice` know people by their account, `/modelock` keeps the modes, and `/clones` finds people with the same address. All of it is off until you turn it on for a channel.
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

### Changed

- MediaControl 1.1.0: its menu is in Extras instead of Tools.
- MediaControl 1.1.0 and ChannelGuard 1.0.1: names for keys have underscores, such as `media_next`.

### Removed

- RoomTemps: it is the script roomtemps now. Remove the plugin first, then type `/script install roomtemps` and sign in again.
- NowPlaying 1.3.0: `/np play`, `/np pause`, `/np next` and `/np previous`.

### Fixed

- AiUsage 1.2.6: a full limit is told of while your usage is in the status bar, and Codex conversations count right in every order.
- ChannelGuard 1.1.3: guests with the same address are never told off for each other, and `/find_clones` is there for when a script has `/clones` too.
- FileServers 1.1.4: declining a file doesn't hold up the others from that bot.
- NowPlaying 1.10.1 and BrowserExtras 1.4.1: the link of a closed page isn't told for one in another window, and refreshing the list of pages keeps to your words.
- AiUsage 1.2.2, BrowserExtras 1.1.2, NowPlaying 1.7.1, RoomTemps 1.1.2 and SystemInfo 1.8.2: `-me` tells only you beside a comma too, as in `/www link,-me`. Before, that went to the conversation.
- BrowserExtras 1.1.2 and NowPlaying 1.7.1: links with something like a key anywhere in them are told to nobody.
- NowPlaying 1.7.1: a title that is only the name of a file isn't told to others unless you allow it, and `/np all` says where it couldn't be told.
- ChannelGuard 1.1.2: op and voice go only to the account that someone has at that moment, `/autoop remove` takes away exactly what you name, and a channel key that an old version kept is deleted.
- FileServers 1.1.3: only a file with exactly the name that you asked for is taken by itself, and a file is only asked for where it was offered.
- RoomTemps 1.1.2: after signing out nothing is told of your rooms any more, and rooms with a comma in their name can be kept private.
- AiUsage 1.2.2: Codex conversations that go on from another count once, and nothing is lost at midnight.
- MediaControl 1.2.2: the volume of a site that is installed as an app is never that of another program with the same name.
- SystemInfo 1.8.2: counts how often AppleCat was open rightly when it is opened twice at once.
- BrowserExtras 1.1.1: `/pages all` leaves out tabs whose address isn't known, since they could be on your own network, and says how many.
- ChannelGuard 1.1.1: `/modelock` works again after a quarrel about the modes, and automatic op and voice reach everyone, also when many have to be looked up.
- FileServers 1.1.2: nobody can offer files in the name of another bot.
- MediaControl 1.2.1: the volume of a site that is installed as an app can be changed.
- SystemInfo 1.8.1: drives on Linux are named without your user name.
- RoomTemps 1.1.1 and AiUsage 1.2.1: Sensibo isn't asked each minute after trouble, and a full limit is told of once.
- The checks before a push look at exactly what is pushed.
- NowPlaying 1.4.1 and MediaControl 1.0.1: name the app that plays something, instead of Msedgewebview2, when it shows web pages with a part of Edge.
- SystemInfo 1.4.0: names a second graphics card that no screen uses, and long names of sound devices in full.
- NowPlaying 1.4.0: an announcement is about its own track, old answers aren't told as new, and one stuck player doesn't hide the others.
- NowPlaying 1.4.0: the names of more apps from the Microsoft Store, and Winamp's title when it runs along the taskbar.
- SystemInfo 1.4.1: a slow desktop on Linux doesn't hold up AppleCat.
