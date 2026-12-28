# Changes in AiUsage

## 1.1.0

- The model is the one that you talk with, not that of a helper that the tool starts
- Codex: tokens are counted from its record of each answer, so what shortening a long conversation took counts too, and limits of single models no longer replace those of your plan
- New variables: $aicontext, $aieffort, $aileft, $airead, $aiwritten, $aithinking, $aianswers, $aichats, $aicost and $aiplan, with three new presets that use them
- /aiusage list shows all of it
- Claude Code: limits can come from its status line, which has them after every answer

## 1.0.0

- The first version: /aiusage, with a format and variables, for Claude Code and Codex
- Announces your usage by itself in the channels where you want that
