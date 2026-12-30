# Changes in FileServers

## 1.2.1

- Files wait for the network, channel or bot to come back
- The files you want are kept with their pack number, and with the network when that matters
- The list says how many files it shows, and how to search all of them
- Reading back keeps newer offers, and leaves requests alone
- Tells when a list couldn't be asked for

## 1.2.0

- /help plugin FileServers and /help packs tell how to use it, with examples of its commands and settings

## 1.1.4

- When you decline a file, the next one from that bot has its turn. Before, all that you wanted from it waited forever

## 1.1.3

- A file with another ending or other signs in its name than the one that you asked for isn't taken by itself, and neither is one that you asked for by a number only
- A file is only asked for in the channel where it was offered, and you are told when that isn't possible any more
- Long lists take less memory, one line that can't be read doesn't spoil the rest, and you are told when a list is too long to read all of it

## 1.1.2

- An offer only counts when it comes from the bot that it names, so nobody can make you ask someone else for a file

## 1.1.1

- The menu item Files that bots offer is called file_offers as a command and for shortcuts, and not file-offers

## 1.1.0

- A request goes to the channel where the bot offered the file, and never to another that you share with it
- A file whose name isn't known is only taken when you say so
- /packs stop also gives up on lists, and lists that never come are forgotten
- A bot that says nothing is asked once more, and then the next file has its turn
- Lists in older encodings are read right, and /packs read takes from BOT for lists of numbered packs

## 1.0.0

- The first version: /packs, with a list to search, a queue, and lists that bots send
