# AiUsage

Tells others how much you have used the AI coding app that you work with. It knows Codex and Claude Code, and takes the one that is open, or that you used last when both are. It is only for Windows.

## Commands

- `/aiusage` tells this channel or chat the app, its model, how much of your limits you have used, and how many tokens it read and wrote today. `/aiusage -me` tells only you. When neither is open, you are told so, and nothing is sent.
- `/aiusage codex` and `/aiusage claude` are about that one, when it is open.
- `/aiusage context answers` tells only those parts, and `/aiusage claude context` those of one app. A part has the name of its variable without "ai", and `/aiusage parts` shows you all of them with their values.
- `/aiusage list` shows every AI app that you used in the last 7 days. Only you see it.
- `/aiusage auto on` announces it in this channel or private chat while you work, at most once an hour and only when you used the app since. `/aiusage auto off` ends it, and `/aiusage auto list` shows where it is on. **Announce your AI usage here while you work**, in Buffer settings, does the same.
- `/aiusage done on` tells you when an app is done, needs your answer, or stopped with a problem, so that you don't have to go and look. Only you are told, also while you are in another window. `/aiusage done off` ends it.
- `/aiusage done` tells you what they do now, such as "Claude Code has worked for 5 minutes and 10 seconds". It has every conversation in which something happened in the last hour.
- `/aiusage settings` opens its settings.

**Hear your AI usage**, **Tell your AI usage** and **Hear whether your AI app is done** are in the Extras menu, and can have keys.

## Settings

- **What /aiusage says**: choose one of the 12 presets, such as **The work of today**, **What is left of the limits** or **Everything**, or write your own. Put a part in brackets to leave it out when there is nothing to fill in.
- **Which AI app to tell about**: whichever is open, or always the same.
- **Tell me when I have used this much of a limit**: only you are told, once for each limit until it starts again. It is off at first.
- **Tell me when an AI app is done or needs my answer**: the same as `/aiusage done on`. It is off at first.
- **Tell that it is done only when it took at least (seconds)**: 30 at first, and 0 tells it every time. A question to you is always told.
- **Limits to tell**: all of them, only the one that is used most, or only the one that starts again first.
- **Tokens are written**: short, such as 12.4K, or in full.
- **Count what it read again in the tokens of today**: off at first, since that counts for much less. It holds for the tokens of a conversation too.
- **Count the helpers that an AI app starts by itself**: on at first.
- **Announce at most once every (minutes)**: 60 at first, and 10 at least.
- **Your AI usage in the status bar**, on the tab Status bar: off at first. **What the status bar shows** is its format, and Say status reads it. It is only there while one is open.

## Variables

They work in aliases, messages and scripts too. They are at most 5 minutes old, and empty when none is open.

- `$aiusage.agent`: the app that is open, such as Codex
- `$aiusage.all`: every AI app that you used today, with its tokens
- `$aiusage.model`: the model that it used
- `$aiusage.models`: every model that answered today, with those of helpers
- `$aiusage.effort`: how hard the model was told to think, such as high
- `$aiusage.usage`: how much of its limits you have used, such as 49% of this week's limit
- `$aiusage.left`: how much of its limits you have left, such as 51% of this week's limit
- `$aiusage.reset`: how long it is until the first of these limits starts again, such as 5 days
- `$aiusage.hours`: how much of the limit of a few hours you have used, such as 12%
- `$aiusage.hoursreset`: how long it is until the limit of a few hours starts again
- `$aiusage.week`: how much of the limit of days, a week or a month you have used, such as 49%
- `$aiusage.weekreset`: how long it is until the limit of days, a week or a month starts again
- `$aiusage.context`: how full its context is in your last conversation, such as 46% of 1M
- `$aiusage.contexttokens`: how many tokens your last conversation has in it now
- `$aiusage.tokens`: how many tokens it read and wrote today, such as 1.2M
- `$aiusage.chattokens`: how many of them your last conversation took
- `$aiusage.read`: how many tokens it read today for the first time
- `$aiusage.written`: how many tokens it wrote today
- `$aiusage.thinking`: how many of those were thinking
- `$aiusage.repeated`: how many tokens it read again today, which count for much less
- `$aiusage.cached`: how much of all that it read was read again, such as 95%
- `$aiusage.answers`: how many answers it gave today, such as 20 answers
- `$aiusage.helpers`: how many answers the helpers that it started gave today, such as 5 answers
- `$aiusage.chats`: in how many conversations you used it today, such as 3 conversations
- `$aiusage.time`: how long it worked today, without breaks of over 5 minutes, such as 2 hours 5 minutes
- `$aiusage.tools`: how often it ran a command, read a file or used another tool today, such as 40 tools used
- `$aiusage.searches`: how often it searched the web today, such as 2 searches
- `$aiusage.shortened`: how often a conversation got too long today and was made shorter, such as 3 times
- `$aiusage.cost`: what today would cost if you paid by use instead of a plan, such as $12.40. Only Claude Code keeps the prices
- `$aiusage.plan`: the plan that you have, such as Pro
- `$aiusage.version`: the version of the app
- `$aiusage.last`: how long ago it answered last, such as 5 minutes

Some are blank when the app doesn't write them down: Codex tells no prices, and Claude Code not always its limits.

## What it reads

The files that these apps keep in your own folder, and whether one of them is open. From them it takes only numbers, times, the names of the model and the plan, the ids of answers, conversations and the account, which it needs to count nothing twice, and when they begin to work, ask you something and are done. What you say to a tool and the names of your folders are never told or kept. It never starts a tool, and asks no website or service.

The numbers are of this computer. Only the limits also count what you used elsewhere.

## When one is done

The apps write down when they begin and when they are done, and it looks there every 5 seconds while you want to be told.

- Claude Code writes down that it asks you a question or wants you to look at a plan. When it only asks whether it may use a tool, it writes nothing, so you aren't told of that. `/aiusage done` then says that it works.
- What their helpers do, and what other programs ask Claude Code by themselves, isn't told.
- When several conversations are at work, you hear in how many others it still works. Which ones those are isn't told.

## Limits of Claude Code

Codex writes down how much of your limits you have used after every answer. Claude Code does only when you type `/usage` in its terminal version, and what is over an hour older than your last use isn't told. In the Claude app it doesn't write them down at all, so they are left out.

In the terminal, its status line has them after every answer. To have them written to a file for this plugin, add this to `settings.json` in the folder `.claude`:

```json
"statusLine": { "type": "command", "command": "cat > ~/.claude/applecat-status.json" }
```

If you have a status line already, let its command write what it gets to that file as well.

With the extension [plain-usage](https://github.com/liseo21/plain-usage), it is written down more often when **Save the figures for other programs** is on.

It works on Windows only for now.

In its own format, `$agent` is enough. In aliases, messages and scripts it is `$aiusage.agent`.
