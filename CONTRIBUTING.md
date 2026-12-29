# Adding a plugin

Thank you for sharing one. Plugins that are taken in show up under **Get more** in AppleCat and on [the website](https://dev.terrible.fail/applecat/), for everyone to install.

A plugin can do anything that a program can. If a script can do the same, [write a script](https://github.com/CatsAreCool710/applecat-scripts/blob/dev/CONTRIBUTING.md): it is smaller, safer and works on every system. [A script or a plugin?](https://github.com/CatsAreCool710/applecat.core/blob/dev/docs/plugins.md#a-script-or-a-plugin) helps you decide.

[Writing a plugin](https://github.com/CatsAreCool710/applecat.core/blob/dev/docs/plugins.md) tells how it is done, and what goes wrong most often. Read it before you begin.

You don't have to send a plugin here to share it. The [plugin template](https://github.com/CatsAreCool710/applecat-plugin-template) makes a package that you can put wherever you like.

## One plugin per pull request

A pull request adds, changes or removes **one** plugin, so that every change can be read in full. For a new one, open an issue first and say what it is for. That saves you work if it doesn't fit.

1. Fork this repository and clone your fork. Run `scripts/setup-dev.sh` once (on Windows, in Git Bash), which switches to `dev`, and only then make a branch from there. You need the .NET 11 SDK.
2. Put your plugin in `plugins/MyPlugin`: a project `MyPlugin.csproj`, a public class that is an `IPlugin`, a `package.json`, a `README.md` and a `CHANGELOG.md`. Add the project to `applecat-plugins.slnx`.
3. Try it: `scripts/pack.sh` makes `artifacts/packages/MyPlugin.applecat`, and `/plugin install FILE` installs it in AppleCat.
4. Write a test for what it does, in `tests/AppleCat.Plugins.Tests`.
5. Add a sentence or two about it to the `README.md` of the repository, with a link to its own, and a line to the `CHANGELOG.md` there.
6. Run `scripts/check.sh`, and open the pull request against `dev`. The form asks for what is needed.

Send the source, not a built library. The packages are always built here.

## package.json

```json
{
  "kind": "plugin",
  "name": "MyPlugin",
  "version": "1.0.0",
  "about": "What it does, in one sentence.",
  "author": "Ann Example",
  "license": "GPL-3.0-or-later",
  "needs": "0.1.0, API 10",
  "group": "Channel tools",
  "systems": ["windows"],
  "changes": [
    { "version": "1.0.0", "what": ["The first version"] }
  ]
}
```

- `version` goes up with every change, and `changes` says what is new in it, the newest first. People see it before they update.
- `author` is your name or nick. Whoever changes someone else's plugin keeps the name that is there and adds theirs, with a comma between.
- `license` is the GNU General Public License, version 3 or later, or one that goes with it, such as MIT, BSD-3-Clause, Apache-2.0 or MPL-2.0, by its [SPDX name](https://spdx.org/licenses/).
- `needs` is the oldest AppleCat it works with. The number after `API` goes up when AppleCat gets something new for scripts and plugins, and `ProgramVersion.Api` in the core is the newest. Someone with an older AppleCat is told to update it first, instead of getting a plugin that fails.
- `group` is the category that people find it under, one of `Channel games`, `Games for yourself`, `Fun`, `Text and faces`, `Channel tools`, `People`, `Look things up`, `Notes and reminders`, `Writing and sending`, `Music and computer`.
- `systems` is only for a plugin that doesn't work on all of them.

## README.md and CHANGELOG.md

Every plugin has both in its own folder, and a test looks for them.

- `applecat.Help` is what `/help plugin` and its name tell about your plugin, in windows and in a terminal. It needs an example for each command, and for each text that people write themselves unless it has presets. AppleCat tells the commands, settings and variables by itself. [The guide](https://github.com/CatsAreCool710/applecat.core/blob/dev/docs/scripting.md#help) shows how it is written, and the tests look for what is missing.
- `README.md` tells people who use it what it does, with every command, setting and variable that it adds, what it sends to others or to a website, and on which systems it works.
- `CHANGELOG.md` has a heading for every version, such as `## 1.1.0`, the newest first, with the same lines as `changes` in `package.json`.

## When it needs a key

Some sites want an API key of the user's own. AppleCat asks for it in the same way for every plugin, so a plugin makes nothing of its own for that:

- Declare it with `AddKey`, with the name of the site, the page where people get a key, and your command. The command then has `signin` and `signout`, such as `/roomtemp signin`. There is no command `/signin`: nobody would know which plugin it is about.
- Give it a `Check`, which tries the key before it is kept.
- Ask the site with `SendAsync`. It goes through the user's proxy, and sends the key to nobody else when the site leads elsewhere.
- Send the key over https, in a header and not in the address. Never show it, log it or put it in a mistake.
- Without a key, answer with `key.Missing` and ask the site nothing. When the site refuses it later, answer with `key.Refused`.
- Never ask for the password of an account. People sign in in their browser.
- Say in the README how to get a key, whether it costs something, what is asked and how often, and what someone who has the key could do.
- The tests use a made-up key and a made-up site: `new TestApp(web: …)` answers in its place.

[Keys for sites](https://github.com/CatsAreCool710/applecat.core/blob/dev/docs/scripting.md#keys-for-sites) has the details, and RoomTemps is an example.

## What a good plugin does

- It works in the desktop version of AppleCat and in the one for terminals, and `"apps": ["gui", "cli"]` in its `package.json` says so. One that makes no sense in a terminal has `["gui"]`. People see it before they install it, and are only offered what works where they are. AppleCat shows lists, buttons, questions and pages in both. [Windows and terminals](https://github.com/CatsAreCool710/applecat.core/blob/dev/docs/scripting.md#windows-and-terminals) has more.
- It says nothing to others unless the user asks, and nothing private goes into what a command says unless the user puts it in the format.
- Its settings are AppleCat's own, made with `AddSetting`. What it shows is a list, a page or a question from AppleCat, which work with a screen reader on every system. It has no windows of its own.
- What it does has a command, so that it can have a key.
- Its variables are in a space of their own: `$roomtemp.temps`, with the plugin's name or its command before the dot (`VariableSpace`), and a short word after it that doesn't say the same again. In its own formats `$temps` is enough. The README lists the full names. [Names of variables](https://github.com/CatsAreCool710/applecat.core/blob/dev/docs/scripting.md#names-of-variables) has the rules.
- What it says can be changed: a format with variables and some presets, instead of one fixed sentence.
- Variables can be asked for by any thread, and have to be quick.
- Counts, lists, sizes, times, temperatures and units come from `Phrases` and `Units`, which every plugin has, so that all of them say it in the same way.
- Nothing holds up AppleCat: long work happens on other threads, every question has an end, and what failed isn't tried again each second.
- What isn't known is never told as nothing. "The player didn't answer" isn't "nothing is playing".
- Names of files, drives and computers, private windows and keys in links stay out of what others read.
- Everything ends when the plugin is unloaded.
- It uses few libraries, and says why it needs each.

## What isn't taken in

- Nothing that hides what it does, or gets more code to run.
- Nothing that sends what people read or type to a site that they didn't choose or weren't told about. Say in `about` and in its README what is sent and where.
- Nothing that bothers a channel by itself: answers that nobody asked for, floods, colors on everything.
- No copy of another plugin with small changes. Make that one better instead.
- Only code that you wrote or may pass on. Other people's code keeps their name and license.
- Text in English, with no other IRC client named in it.

## Files that come with it

A plugin can bring data, such as a list of words, instead of asking a site each time. Name each file under `files` in `package.json`: what it is, where it is from, and its license. `FileOf("words.txt")` finds it. Only bring what its license lets you pass on, and say thank you in the `README.md`.

## Updating your plugin

People get your plugin from here, so a new version is a pull request too. A new version anywhere else doesn't reach them.

1. Get the newest `dev` into your fork, and make a branch from it. Someone may have fixed something in your plugin meanwhile.
2. Change it, and raise `version` in `package.json`:
   - 1.0.0 to 1.0.1 when you mended something.
   - 1.0.0 to 1.1.0 when there is something new.
   - 1.0.0 to 2.0.0 when people have to change something themselves. See [Changes that break things](#changes-that-break-things).
3. Say what is new in `changes` and in its `CHANGELOG.md`, and bring its `README.md` up to date.
4. Try it, as below.
5. Open the pull request against `dev`. Within a day after it is merged, AppleCat offers the new version to everyone who has it.

## Trying it

Try it in AppleCat itself before every pull request, also for a small change. The checks can't tell whether it is any good to use.

- Use every command, and those with wrong or missing words too. Each one should answer.
- Change every setting, and put it back.
- **For an update:** install the version that people have now, change its settings and formats, and then load yours over it. All that you had set has to work as before.
- Unload it and load it again, with `/plugin unload` and `/plugin load`. Nothing may be left running.
- Try it in a terminal as well, if it is for one, or say that you couldn't.
- Listen to it with a screen reader if you can. If you don't use one, say so, and someone else will.
- What it says in a channel goes to a channel of your own, or to one where people know about it.

Say in the pull request what you tried, on which system and with which AppleCat. "Not tried on Linux" is a good answer. Nothing at all isn't.

## Changes that break things

An update changes your plugin, but not what people have saved. Their formats, aliases, keys and quit messages still have the names from before. When `$song` became `$track`, others read "$song" in what they said.

- **Settings, variables, commands and choices keep their names.** What they are called on the screen can change at any time.
- **A better name comes beside the old one.** Keep the old one working, with the same value, and leave it out of the presets.
- **A setting keeps its meaning.** If "on" would mean something else, make a new setting.
- **The usual value** only counts for those who never changed it. A new one mustn't make plugins say more to others than before.
- **What it has stored** is read in the old form too.
- **When it can't be helped:** ask in an issue first. Raise the first number of the version, and begin what is new with what people have to do, such as "Choose your format again in its settings: $song is $track now".

`tests/saved-names.txt` has the names of all plugins here, `tests/saved-names-mac.txt` those of the plugins that offer other ones on a Mac, and a test fails when one goes away. `APPLECAT_WRITE_NAMES=1 scripts/check.sh` puts new ones in. Take one out only when that was agreed on.

## Changing someone else's plugin

Ask whoever wrote it first, in an issue, unless it is broken and you fix that. Then it is the same as [updating your own](#updating-your-plugin).

# Working on this repository

- **`scripts/check.sh`** runs every check and test. Tests that need Windows only run there.
- **`dev`** is where work happens. **`main`** is stable and only takes merges from `dev`, when `scripts/check.sh` passes.
- **Commits:** the first line is a plain sentence of 72 characters at most that says what changes for someone, such as `Tell the genre of what is playing`. After an empty line, say why and how it was tried.
- **What people would notice** gets a line in `CHANGELOG.md`, and a new version in the plugin's `package.json` and `CHANGELOG.md`.
- **The license** of the repository is the GNU General Public License, version 3 or later. `scripts/headers.sh --add` writes its notice into new files.

To keep builds from taking the whole processor, `git config applecat.jobs 4` lets the scripts use four at a time.
