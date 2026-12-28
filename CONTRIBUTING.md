# Adding a plugin

Thank you for sharing one. Plugins that are taken in show up under **Get more** in AppleCat and on [the website](https://dev.terrible.fail/applecat/), for everyone to install.

A plugin can do anything that a program can. If a script can do the same, [write a script](https://github.com/CatsAreCool710/applecat-scripts/blob/dev/CONTRIBUTING.md): it is smaller, safer and works on every system.

You don't have to send a plugin here to share it. The [plugin template](https://github.com/CatsAreCool710/applecat-plugin-template) makes a package that you can put wherever you like.

## One plugin per pull request

A pull request adds, changes or removes **one** plugin, so that every change can be read in full. For a new one, open an issue first and say what it is for. That saves you work if it doesn't fit.

1. Fork this repository, make a branch from `dev`, and run `scripts/setup-dev.sh` once (on Windows, in Git Bash). You need the .NET 11 SDK.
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
  "needs": "0.1.0, API 4",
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
- `systems` is only for a plugin that doesn't work on all of them.

## README.md and CHANGELOG.md

Every plugin has both in its own folder, and a test looks for them.

- `README.md` tells people who use it what it does, with every command, setting and variable that it adds, what it sends to others or to a website, and on which systems it works.
- `CHANGELOG.md` has a heading for every version, such as `## 1.1.0`, the newest first, with the same lines as `changes` in `package.json`.

How plugins are written is in [AppleCat's guide](https://github.com/CatsAreCool710/applecat.core/blob/dev/docs/scripting.md#plugins).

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

- It works with windows and in a terminal, unless `"apps": ["gui"]` in its `package.json` says that it makes no sense there. AppleCat shows lists, buttons, questions and pages in both. [Windows and terminals](https://github.com/CatsAreCool710/applecat.core/blob/dev/docs/scripting.md#windows-and-terminals) has more.
- It says nothing to others unless the user asks, and nothing private goes into what a command says unless the user puts it in the format.
- Its settings are AppleCat's own, made with `AddSetting`. What it shows is a list, a page or a question from AppleCat, which work with a screen reader on every system. It has no windows of its own.
- What it does has a command, so that it can have a key.
- Its variables are in a space of their own: `$roomtemp.temps`, with the plugin's name or its command before the dot (`VariableSpace`), and a short word after it that doesn't say the same again. In its own formats `$temps` is enough. The README lists the full names. [Names of variables](https://github.com/CatsAreCool710/applecat.core/blob/dev/docs/scripting.md#names-of-variables) has the rules.
- What it says can be changed: a format with variables and some presets, instead of one fixed sentence.
- Variables can be asked for by any thread, and have to be quick.
- Counts, lists, sizes, times, temperatures and units come from `Phrases` and `Units`, which every plugin has, so that all of them say it in the same way.
- Long work happens on other threads, and everything ends when the plugin is unloaded.
- It uses few libraries, and says why it needs each.

## What isn't taken in

- Nothing that hides what it does, or gets more code to run.
- Nothing that sends what people read or type to a site that they didn't choose or weren't told about. Say in the first lines, and in the README's list, what is sent and where.
- Nothing that bothers a channel by itself: answers that nobody asked for, floods, colors on everything.
- No copy of another plugin with small changes. Make that one better instead.
- Only code that you wrote or may pass on. Other people's code keeps their name and license.
- Text in English, with no other IRC client named in it.

## Changing someone else's plugin

Ask whoever wrote it first, in an issue, unless it is broken and you fix that.

# Working on this repository

- **`scripts/check.sh`** runs every check and test. Tests that need Windows only run there.
- **`dev`** is where work happens. **`main`** is stable and only takes merges from `dev`, when `scripts/check.sh` passes.
- **Commits:** the first line is a plain sentence of 72 characters at most that says what changes for someone, such as `Tell the genre of what is playing`. After an empty line, say why and how it was tried.
- **What people would notice** gets a line in `CHANGELOG.md`, and a new version in the plugin's `package.json` and `CHANGELOG.md`.
- **The license** of the repository is the GNU General Public License, version 3 or later. `scripts/headers.sh --add` writes its notice into new files.

To keep builds from taking the whole processor, `git config applecat.jobs 4` lets the scripts use four at a time.
