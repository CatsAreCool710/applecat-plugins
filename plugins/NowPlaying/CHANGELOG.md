# Changes in NowPlaying

## 1.11.2

- $np.link and $trackurl have the link in Chrome, Brave, Edge and the like also when only their address bar tells it

## 1.11.1

- Showing what plays in the status bar doesn't hold up typing
- Tells when the players couldn't be asked
- Lists of players leave out those you ignore
- Media Player, Movies & TV, Apple Music and Apple TV have their names
- A notice of Firefox about playing isn't taken for a track
- Sleep doesn't announce a track at once, and setting the clock back doesn't stop announcements
- The end of a track is right when the clock changes
- Two open players don't read the same files over and over
- Reaches a channel that was moved into a buffer
- On the Mac, its settings ask for the permission too
- The Extras menu works also when another command has the name

## 1.11.0

- /help plugin NowPlaying and /help np tell how to use it, with examples. They have its settings, texts and variables, and so has /help NowPlaying.format
- /set -preset NowPlaying.format lists the texts that it offers, and takes one of them
- Settings with several lines can be changed by command, with ; between the lines or with /set -add and -remove

## 1.10.2

- Keys and aliases with its variables, such as $np.track, no longer hold up AppleCat while the players are asked

## 1.10.1

- The link of a page that you closed isn't told for one with the same title in another window

## 1.10.0

- Works on the Mac: it asks Apple Music, Spotify, Apple TV, VLC and QuickTime Player, and macOS asks you once for each of them whether AppleCat may. That only happens when you use /np
- New songs of Apple Music and Spotify are known without that permission
- On the Mac it knows what Chrome, Brave, Edge and their relatives play when a song or video is the only page that is open, on sites such as YouTube, Netflix and Twitch. They don't tell which tab makes a sound, so with other pages or a private window open it tells nothing
- The Mac isn't offered $np.subtitle, $np.channels, $np.format, $np.publisher and $np.place, since no player there tells them

## 1.9.0

- It says watching instead of listening to for films and shows on Netflix, Disney+, HBO Max, Hulu, Prime Video and many more, although browsers call all of them music
- YouTube is still listened to, since nothing there tells music from other videos. The setting More sites where I watch changes that
- It knows many more sites for films, shows, sports and TV, such as Paramount+, Peacock, discovery+, STARZ, MUBI, Sling TV, ITVX and CBC Gem, and the apps of Netflix, Prime Video, Disney+ and Hulu
- The name of the site is left out of the title, as in Film | Netflix
- The artist is no longer told as Ann - Topic, which is what YouTube calls the channels of record companies, or twice when the title begins with it
- The preset Everything only names the other apps that are open, in the new variable $np.others
- The preset Everything says how long until it is over, and no longer the time by your clock, which means little to people in other time zones

## 1.8.0

- The link of a YouTube video is always https://www.youtube.com/watch?v= and the video, with no time, list or anything else after it. Short videos, live ones and youtu.be links become the same
- New presets have the link: with the site, or only the track and its link. There are the same for videos
- The preset Everything has everything now, also the link, what is left, when it will be over, the volume and the comment, and there is one for videos
- With announcing on and $link in what it says, the link is looked up as soon as a track starts, so that it is still told when you go to another tab before the announcement

## 1.7.1

- A track whose title is only the name of a file isn't announced by itself, unless you turn on Tell a title that is only the name of a file by itself too. /np tells it as before
- Links with something like a key in them are told to nobody, and a link is left out when it isn't sure which page plays
- /np all says where the track couldn't be told
- -me tells only you beside a comma too, as in /np,-me
- AppleCat goes on while /np waits for a player, and new tracks are announced on two networks with the same name

## 1.7.0

- What is playing can be in the status bar, in a format of your own. Turn it on under Status bar in the Extras menu, or with /set NowPlaying.statusbar on
- With -me, the answer is a line in the message list too, and no longer only spoken

## 1.6.0

- Its variables are $np.track, $np.artist and so on now, and only $track in its own formats. $trackurl is $link, $trackyear $year, $tracknumber $number, $trackcomment $comment, $audiochannels $channels, $audioformat $format, $mediatype $type, $playstate $state and $listposition $place
- The link of a track is never taken from a private window, in any language
- /np all -me tells only you, and a word that /np auto doesn't know changes nothing
- A track isn't lost when you are offline as it begins

## 1.5.0

- Says which site plays something in a browser, such as YouTube, YouTube Music, Netflix or Spotify, also from a tab in the background. The new variables are $site and $playedon, and there are formats with them to choose from
- Names a site that you installed as an app from Chrome, Brave or Edge by its own name, and Firefox's relatives too
- Hear what is playing and Tell what is playing in the Extras menu, which you can give keys of your own

## 1.4.1

- Names the app that plays something, instead of Msedgewebview2, when the app shows web pages with a part of Edge

## 1.4.0

- Players to prefer when several play at once, in your order, on its page in the settings
- $trackurl works on Windows: the link of what plays in the tab that Firefox, Chrome, Brave, Edge and the like show. There are formats with it to choose from
- Links are without what a site adds to them about you
- An announcement is about the track that it is for, also when the next one has just begun
- Doesn't tell what played a while ago when the players don't answer, and one that is stuck no longer hides the others
- Tells the name of more apps from the Microsoft Store, instead of App
- Works with Winamp when it runs its title along the taskbar

## 1.3.0

- Works with VLC, foobar2000, Winamp, WACUP, mpv, SMPlayer, MPC-HC, MPC-BE and PotPlayer too
- Works on Linux, with every player that tells what it plays there
- Announce new tracks here, in the settings of each channel and private chat. /np auto turns it on and off there as before, and /np auto list says where it is on. Turn it on again where you had it
- Turning it on announces what plays already too
- /np all tells every place where announcing is on
- Titles to ignore, such as advertisements
- New variables when the file is known, as with Winamp and on Linux: $bitrate, $samplerate, $audiochannels, $audioformat, $bpm, $publisher, $trackcomment, $composer, $trackyear and $disc
- New variables: $volume, $listposition with Winamp, and $trackurl on Linux
- No longer controls the player. /np play, pause, next and previous are gone

## 1.2.0

- Says which app plays it
- Presets for what it says
- A format of its own for videos
- New variables: $percent, $endsat, $shuffle, $repeat and $players

## 1.1.0

- The first version: /np, with a format and variables
- Announces new tracks by itself, if you want that
- Controls the player, such as with /np next
