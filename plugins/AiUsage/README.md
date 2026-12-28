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
- `$aileft`: how much of them you have left, such as 51% of this week's limit
- `$aireset`: how long it is until the first of them starts again
- `$aicontext`: how full the context of your last conversation is, such as 46% of 1M
- `$aieffort`: how hard the model was told to think, such as high
- `$aitokens`: how many tokens it read and wrote today, with its helpers
- `$airead`, `$aiwritten` and `$aithinking`: how many of them it read, wrote, and wrote while thinking
- `$airepeated`: how many it read again today, which count for much less
- `$aianswers`: how many answers it gave today, with its helpers
- `$aichats`: in how many conversations you used it today
- `$aicost`: what today would cost if you paid by use instead of a plan. Only Claude Code keeps the prices on this computer
- `$aiplan`: your plan, such as Pro

## What it reads

The files that these tools keep in your own folder, and whether one of them is open. From them it takes only numbers, times, the names of the model and the plan, and the ids of answers, conversations and the account, which it needs to count nothing twice. What you say to a tool and the names of your folders are never told or kept. It never starts a tool, and asks no website or service.

The numbers are of this computer. Only the limits also count what you used elsewhere.

## Limits of Claude Code

Codex writes down how much of your limits you have used after every answer. Claude Code does only when you type `/usage` in its terminal version, and what is over an hour older than your last use isn't told. In the Claude app it doesn't write them down at all, so they are left out.

In the terminal, its status line has them after every answer. To have them written to a file for this plugin, add this to `settings.json` in the folder `.claude`:

```json
"statusLine": { "type": "command", "command": "cat > ~/.claude/applecat-status.json" }
```

If you have a status line already, let its command write what it gets to that file as well.

With the extension [plain-usage](https://github.com/liseo21/plain-usage), it is written down more often when **Save the figures for other programs** is on.

It works on Windows, Linux and Mac.
