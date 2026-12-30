# Changes in ChannelGuard

## 1.2.1

- People who come from the same address without an account, such as guests of a web page, are told apart, so that nobody gets the warnings of someone else. Someone who takes another nick begins again too
- A delay on the way, or a server whose clock is ahead, doesn't make ordinary messages look like a flood
- /modelock keeps the right limit, explains modes that are unknown or there twice, and stops after ten changes in an hour
- /clones explains how to look in every channel

## 1.2.0

- /help plugin ChannelGuard and /help protect tell how to use it, with examples of its commands and settings
- Settings with several lines can be changed by command, with ; between the lines or with /set -add and -remove

## 1.1.3

- People who are there from the same address without an account, such as guests of a web page, are never told off for what another one said, also when that one has left
- /find_clones does the same as /clones, for when a script has a command /clones too, and Find clones in the menu is always the one of Channel guard

## 1.1.2

- Op and voice go only to the account that someone has at that moment, and not to one that they left
- /autoop remove and /autovoice remove take away exactly what you name, and ask when someone is on the list more than once
- A channel key that an old version kept with /modelock is deleted from the settings, and you are told of it
- Nobody is told off for what someone with another account did from the same address, and a new nick starts nothing over
- Nothing is given any more once the plugin is unloaded, and what was said in a channel is forgotten when you close it

## 1.1.1

- /modelock works again after it gave up on a quarrel about the modes, when you type the same modes again, and a quarrel is forgotten after an hour
- When many people have to be looked up for automatic op and voice, all of them are, and not only the first five

## 1.1.0

- Automatic op and voice wait a moment for the server to say who someone is, ask when it doesn't, and go to everyone who fits, also after a netsplit, a new nick or a login
- /autovoice add works for people without an account, by their address, and /autovoice add * gives voice to everyone who joins
- Op or voice that another operator took isn't given back, and nobody gets it twice
- /autoop and /autovoice remove takes away every entry that fits, and the masks and modes that you type are checked first
- /modelock gives up when someone keeps changing the modes back, instead of fighting for ever
- Only words, not parts of them, count as unwanted, and what services and bridges say is left alone

## 1.0.1

- The names for keys are auto_op and auto_voice, with underscores

## 1.0.0

- The first version: /protect, /autoop, /autovoice, /modelock and /clones
