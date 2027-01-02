# Changes in BrowserExtras

## 1.5.2

- An address that you are still typing in Chrome, Brave, Edge and the like isn't told as the address of the page

## 1.5.1

- Browsers that you ignore don't hold up the others
- A text with something slow in it doesn't ask the browsers twice
- The Extras menu works also when another command has the name

## 1.5.0

- /help plugin BrowserExtras, /help www and /help pages tell how to use it, with examples. They have its settings, texts and variables too
- /set -preset BrowserExtras.format lists the texts that it offers, and takes one of them

## 1.4.2

- Keys and aliases with its variables, such as $www.title, no longer hold up AppleCat while the browsers are asked

## 1.4.1

- Refresh in the list of /pages cat keeps to the pages with that word

## 1.4.0

- Works on the Mac with Chrome, Brave, Edge, Vivaldi, Opera and Chromium, with the link of every tab. macOS asks you once for each of them whether AppleCat may, when you first use a command
- Safari can be included on the Mac. It is left out at first, since it doesn't tell which of its windows are private

## 1.3.0

- What /browsers says has the preset Everything too, with the sites and pages
- It knows many more sites, such as Disney+, Paramount+, Peacock and BBC iPlayer

## 1.2.0

- A YouTube video is told as its link and nothing after it, without the time too
- Presets called Everything, for /www and /pages all

## 1.1.2

- Links with something like a key anywhere in them, such as in a link to reset a password, an invitation or behind the #, are told to nobody
- A YouTube video is told without the list that it is in
- -me tells only you beside a comma too, as in /www link,-me

## 1.1.1

- With the setting known_only on, /pages all leaves out tabs whose address the browser doesn't tell, since they could be on your own network
- Pages such as localhost:3000 or router/ count as your own network, also when no screen reader runs

## 1.1.0

- Its variables are $www.title, $www.link, $www.site and so on now, and only $title in its own formats
- /www names the browser too, and takes one, such as /www firefox, or only parts, such as /www title or /www link
- /pages all tells the conversation every open page, without those that Now playing tells of when it is installed
- /browsers tells which browsers are open, with how many tabs, with a format and presets of its own
- More presets, and the variables $browsers and $browsertabs
- Private windows are known in every language, and no tab of theirs is counted
- Links with anything that looks like a session, key or password are told to nobody
- A slow browser gets more time without holding up AppleCat, and AppleCat says so when it doesn't answer
- A video in a small window above the others isn't taken for the page

## 1.0.0

- The first version: /www, /pages, and variables such as $pagetitle and $pageurl
