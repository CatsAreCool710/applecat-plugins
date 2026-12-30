# ChannelGuard

Looks after channels where you are an operator. It works by itself, and everything is off until you turn it on for a channel. For what you do by hand, AppleCat has Channel tools.

- `/protect on` warns, kicks and then bans people who flood, repeat themselves, write in capitals or use words you don't want. What counts, how many times, and what happens each time are in its settings, and the words can be different in every channel. Operators and people with voice are left alone, and so is what a bridge passes on.
- `/autoop add ann` and `/autovoice add ann` give ann op or voice whenever ann joins. People are known by their account, or by a mask with a host such as `*!*@example.org`, and never by the nick alone, since anyone can take that.
- `/modelock +nt-s` puts the modes back when someone changes them. Use each letter only once. Give values only for the modes you add, as in `/modelock -s+l 50`. When someone keeps changing them back, it stops and tells you after two quick quarrels or ten changes in an hour. Type the same again to go on. `/modelock off` ends it.
- `/clones` lists people with the same address. `/find_clones` does the same, for when a script has a command `/clones` too. With the finduser script, `/user_clones -all` looks in all your channels on this network. **Tell me when several people here have the same address** says it as they join.

`/autoop remove` and `/autovoice remove` take away exactly the account or mask that you name. With a nick, it is the entry that fits that person, and when several do you are asked which one.

All of this is in Buffer settings too. **Protect this channel**, **Tell me about clones** and **Find clones** are also in the Buffer menu, under Channel guard, and **Always give op here** and **Always give voice here** in the menu of a nick. The modes to keep are only in Buffer settings and `/modelock`. A channel's key can't be one of them, since it would be saved with your settings.

## Settings

They are in Settings, under Scripts and plugins, Channel guard, and they hold for every channel that is protected.

- **Messages** and **Within**: how many messages in how many seconds are a flood. **Repeats** and **Repeated within** are the same for one message over and over.
- **Capital letters** and **Only in messages with at least this many letters**: how much of a message may be in capitals.
- **Words that aren't wanted in any protected channel, one per line**. The settings of a channel can have more.
- **The first time**, **The second time** and **After that**: a warning, a kick, or a kick and a ban. If others in the channel share the address, AppleCat bans only the account. If the person isn't logged in or the server can't ban an account, AppleCat just kicks them and tells you why. **Lift a ban after** says how long a ban stays, and **Start over after this long without trouble** when someone's count begins anew. When someone comes back, the count goes on for the same account, or for the same nick and address if there's no account.
- **Leave people with voice alone**: operators always are.
- **The same address counts as clones from this many people**.
