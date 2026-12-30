# FileServers

For channels where bots offer files. It collects what they offer, to search through, and gets what you want one after another.

- `/packs` lists up to 2000 files. Find looks through the files shown. `/packs cat song` looks for both words in all offers. Get asks for the chosen ones.
- `/packs get Bot 3, 5-8` asks for packs by their number.
- `/packs list Bot` asks a bot for the list of all its files, and adds them when the list comes. Files of others in it are left out, and you hear how many. `/packs read FILE` does the same with a list that you have. One of numbered packs doesn't say whose they are, so add that: `/packs read FILE from BOT`.
- `/packs wanted` shows what you are waiting for, and `/packs stop` gives up on all of it.
- `/packs quiet` stops the offers in this channel from being read out. They are still collected.

AppleCat takes the files that you asked for without asking you again, when they come from that bot and have that name, with the same ending. Only spaces may have become underscores. A setting turns this off. A file is asked for in the channel where the bot offered it, and never in another one.

## Settings

- **Take the files that I asked a bot for without asking me**: on at first. A file that you ask for by a number, and whose name isn't known, is always asked about.
- **Files at once from each bot** and **Files at once in all**: the rest wait for their turn.
- **Give up on a bot that sends nothing for**: how many minutes a request stays open. If the network, channel or bot goes away, a file waits that long for it to come back.
