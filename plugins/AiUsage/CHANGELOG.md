# Changes in AiUsage

## 1.3.1

- Counts archived conversations, and more kinds of searches and tools
- Counts answers that are copied into another conversation once, on the day they came
- A damaged line doesn't stop the report
- Leaving out helpers leaves them out of the current conversation too
- Knows the full number of a model, and warns when a raised limit is near
- Counts from the start of the day, and tells waits under two days in hours
- Gives the number of tokens when the size of the context isn't known
- Reading older answers keeps the latest version
- Reaches a channel that was moved into a buffer
- The Extras menu works also when another command has the name

## 1.3.0

- /help plugin AiUsage and /help aiusage tell how to use it, with examples. They have its settings, texts and variables, and so has /help AiUsage.format
- /set -preset AiUsage.format lists the texts that it offers, and takes one of them

## 1.2.6

- You are warned of a full limit while your AI usage is in the status bar or is asked for often. Before, that could put the warning off for as long as it went on
- Codex conversations that go on from another count right whatever their files are called, and those that have nothing to do with each other all count
- Models today and Time worked today also have what older versions of Codex wrote down
- A Codex conversation in which nothing was answered yet isn't taken for the last one
- What wasn't used for a week, and isn't needed for anything newer, takes no memory any more

## 1.2.5

- /aiusage claude usage says why your limits aren't known and what to do, instead of only that Claude Code doesn't tell them

## 1.2.4

- Codex and Claude Code are called AI apps, since what they use while they work is called tools too

## 1.2.3

- It is only for Windows for now
- The preset Everything has everything now, such as what is left of your limits, the tokens in detail, your plan and every tool that you used today

## 1.2.2

- The tokens of today are right for Codex conversations that go on from another, whichever is read first, also at midnight and when a file gets shorter
- -me tells only you beside a comma too, as in /aiusage tokens,-me
- $aiusage.all is empty while no tool is open, like the others
- Codex counts as used as soon as it answered, and what was only read again isn't lost
- $aiusage.hours and $aiusage.week go by how long a limit is, and $aiusage.chattokens counts what was read again when the tokens of today do

## 1.2.1

- You are told only once when a limit gets full, also when the tool gives a slightly different time for when it starts again

## 1.2.0

- Your AI usage can be in the status bar, in a format of your own. Turn it on under Status bar in the Extras menu, or with /set AiUsage.statusbar on
- With -me, the answer is a line in the message list too, and no longer only spoken

## 1.1.0

- Its variables are $aiusage.agent, $aiusage.tokens and so on now, and only $tokens in its own format
- /aiusage takes parts, such as /aiusage context answers, and /aiusage parts shows all 30 of them
- Many more variables: context, effort, what is left, each limit by itself, tokens read, written, thought and read again, answers, conversations, time worked, tools used, searches, cost and more
- 12 presets, such as The work of today, What is left of the limits and Everything
- New settings: which limits to tell, how tokens are written, what counts, and being told when a limit gets full
- The model is the one that you talk with, not that of a helper that the tool starts
- Codex: tokens are counted from its record of each answer, so what shortening a long conversation took counts too, and the limits of single models no longer replace those of your plan
- Claude Code: limits can come from its status line, which has them after every answer

## 1.0.0

- The first version: /aiusage, with a format and variables, for Claude Code and Codex
- Announces your usage by itself in the channels where you want that
