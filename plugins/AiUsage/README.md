# AiUsage

Tells others how much you have used the AI coding tool that you work with. It knows Codex and Claude Code, and takes the one that is open, or that you used last when both are.

## Commands

- `/aiusage` tells this conversation the tool, its model, how much of your limits you have used, and how many tokens it read and wrote today. `/aiusage -me` tells only you. When neither is open, you are told so, and nothing is sent.
- `/aiusage codex` and `/aiusage claude` are about that one, when it is open.
- `/aiusage list` shows every tool that you used in the last 7 days. Only you see it.
- `/aiusage auto on` announces it in this channel or private chat while you work, at most once an hour and only when you used the tool since. `/aiusage auto off` ends it, and `/aiusage auto list` shows where it is on. **Announce your AI usage here while you work**, in Conversation settings, does the same.
- `/aiusage settings` opens its settings.

**Hear your AI usage** and **Tell your AI usage** are in the Extras menu, and can have keys.

## Settings

- **What /aiusage says**: choose one of the presets, or write your own. Put a part in brackets to leave it out when there is nothing to fill in.
- **Which AI tool to tell about**: whichever is open, or always the same.
- **Announce at most once every (minutes)**: 60 at first, and 10 at least.

## Variables

They work in aliases, messages and scripts too. They are at most 5 minutes old, and empty when no tool is open.

- `$aiagent`: the tool, such as Codex
- `$aimodel`: its model
- `$aiusage`: how much of your limits you have used, such as 49% of this week's limit
- `$aireset`: how long it is until the first of them starts again
- `$aitokens`: how many tokens it read and wrote today
- `$airepeated`: how many it read again today, which count for much less

## What it reads

The files that these tools keep in your own folder, and whether one of them is open. It takes only numbers, times and the name of the model from the files. What you say to a tool and the names of your folders are never told or kept. It never starts a tool, and asks no website or service.

Codex writes down how much of your limits you have used after every answer. Claude Code does when it looks, such as when you type `/usage` in it, and what is over an hour older than your last use isn't told. With the extension [plain-usage](https://github.com/liseo21/plain-usage), it is written down more often when **Save the figures for other programs** is on.

It works on Windows, Linux and Mac.
