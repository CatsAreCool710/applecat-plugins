# NowPlaying

`/np` tells this channel or chat what is playing in Spotify, Brave, VLC or nearly any other player or browser. On the Mac there are fewer, [which are named below](#on-the-mac). `/np -me` tells only you.

- `/np auto` announces each new track in this channel or private chat, until you type it again. **Announce new tracks here**, in Buffer settings, does the same. `/np auto list` shows where it is on.
- `/np all` tells every place where announcing is on.
- A track is only announced once it has played for 30 seconds, so none that you skip is, and in each place at most every 3 minutes. The Announcing tab in its settings changes both.
- `/np list` shows what every player has open.
- `/np settings` opens its settings.

- **What /np says** starts as `/me is listening to $track[ on $playedon]`. Choose one of the presets, with the album, the time or everything, or write your own. With `/me` in front it is an action. Videos have a format of their own, which starts as `/me is watching $track[ on $playedon]`.
- **More sites where I watch rather than listen, such as YouTube**: browsers call everything music, so the site decides. Netflix, Disney+ and the like are watched. YouTube is listened to, since nothing there tells music from other videos. Name it here if you mostly watch it.
- **Players to ignore** leaves those apps out of announcements and the lists in `$np.players` and `$np.others`. Only `/np list` shows them, marked as ignored.
- **Titles to ignore** leaves out advertisements, for example.
- **Include what is paused** also takes what you just paused.
- Variables: `$np.track` (artist and title), `$np.artist`, `$np.title`, `$np.subtitle`, `$np.album`, `$np.albumartist`, `$np.composer`, `$np.genre`, `$np.year`, `$np.disc`, `$np.number`, `$np.tracks`, `$np.length`, `$np.position`, `$np.remaining`, `$np.progress`, `$np.percent`, `$np.endsat`, `$np.speed`, `$np.shuffle`, `$np.repeat`, `$np.type`, `$np.state`, `$np.volume`, `$np.bitrate`, `$np.samplerate`, `$np.channels`, `$np.format`, `$np.bpm`, `$np.publisher`, `$np.comment`, `$np.site`, `$np.playedon`, `$np.place`, `$np.link`, `$np.player` (the app), `$np.players` (every app that has something open and isn't ignored) and `$np.others` (those besides the one that is told). What the player doesn't tell is read from the file, such as the bitrate, year and composer. Which file it is can only be known from Winamp, WACUP, and players on Linux. On the Mac, Apple Music tells most of those itself.

On Windows it knows every player that works with the media keys. VLC, foobar2000, Winamp, WACUP, mpv, SMPlayer, MPC-HC, MPC-BE and PotPlayer are read from the title of their window when they don't, which has no times. Winamp and WACUP answer more, so they have everything. On Linux it asks the players over D-Bus, as nearly all of them can be.

## On the Mac

It knows Apple Music, Spotify, Apple TV, VLC and QuickTime Player, and what Chrome, Brave, Edge, Vivaldi, Opera and Chromium play.

- When you first use `/np`, turn on announcements in a buffer or turn on the status bar, macOS asks for each player that is open whether AppleCat may control it. It has no smaller permission for asking what plays. Without your answer nothing is asked, and nothing is started. If a player needs permission later, AppleCat tells only you. Type `/np` to ask for permission.
- If you say no, `/np` tells you so. You can change it in System Settings, Privacy & Security, Automation.
- Apple Music and Spotify also announce each new song to every program, so new songs of theirs are known without the permission. What played before AppleCat was opened isn't.
- In macOS 26, Apple Music doesn't answer about songs that aren't in your library. AppleCat goes by what it announces then.
- Browsers don't tell which tab makes the sound, and a video that you paused could be taken for what plays. So AppleCat only names a song or video when a browser is heard and has nothing else open: no other page, no private window and no site that is installed as an app. It knows the usual sites, such as YouTube, Netflix and Twitch, but not all that it can name. Otherwise it tells you, and nobody else, that the browser plays something.
- What Apple Music and Spotify announced is forgotten when they are closed, and when the song should be over and nothing new was announced.
- `$np.subtitle`, `$np.channels`, `$np.format`, `$np.publisher` and `$np.place` aren't there, since no player tells them and AppleCat can't know which file plays. The presets are without them too.
- Other players aren't known, since macOS has nothing that tells what every program plays.
- Safari and Firefox aren't asked: Safari doesn't tell which of its windows are private, and Firefox takes no questions.

`$np.site` is the site that a browser plays from, such as YouTube, YouTube Music, Netflix, Disney+, Hulu or Spotify. It is found by the names of the tabs, so on Windows it also works for one in the background. Only well-known sites for music and videos are named, and nothing in a private window is. `$np.playedon` is the site, or the app when there is none. A site that you installed as an app goes by its own name.

`$np.link` only uses what is on this computer. On Windows it has the page that Firefox, Chrome, Brave or Edge plays from, and nothing for Spotify's app, which doesn't tell its link. On the Mac, Spotify and the browsers named above do. On Linux, Firefox and Spotify tell theirs, and Chrome and its relatives do with Plasma's browser integration. It is empty when it isn't sure which page plays, for a private window, for a page on your own network, and for a link with something like a password, a session, an invitation or a long key in it, also behind the `#`, and for a video on Vimeo that isn't listed. A YouTube video is always told as `https://www.youtube.com/watch?v=` and the video, with nothing after it: no time, no list and nothing about you. The presets **Track, site and link**, **Only the track and link** and **Everything** have the link.

## Writing a format

A player doesn't always know the album. Put such a part in brackets, and it is left out when there is nothing to fill in: `/me is listening to $track[ from $album][ ($player)]`.

The variables work in aliases, messages, CTCP replies and scripts too, while the plugin is loaded.

Where a file is on your computer is never told. Some players only show the name of a file that has no title in it, and then that name is the title. `/np` and `/np all` tell it like any other. What goes out by itself doesn't, since the name of a file can say more than you want: such a track isn't announced, and the variables, which can be in your CTCP replies, are about another player or empty. Turn on **Tell a title that is only the name of a file by itself too** if you want them to. `/np -me` tells only you, so you can look first.

## Settings

`/nowplaying` is another name for `/np`.

- **What /np says**, and **What /np says for a video, or blank for the same**.
- **Players to prefer when several play, first to last, such as Spotify, VLC**.
- **Players to ignore, such as Brave, Edge**, and **Titles to ignore, one per line**.
- **Announce a track once it has played** for some seconds, so that skipping through songs tells nothing.
- **Announce at most once every** some minutes.
- **Tell a title that is only the name of a file by itself too**: off at first.
- **What is playing in the status bar**, on the tab Status bar: off at first. **What the status bar shows** is its format, and Say status reads it.

In its own format, `$track` is enough. In aliases, messages and scripts it is `$np.track`.
