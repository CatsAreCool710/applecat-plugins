# Notes for coding agents

Read [README.md](README.md) and [CONTRIBUTING.md](CONTRIBUTING.md) first. Their rules hold for every change.

- Work and commit on `dev`. Push, merge into `main`, tag or open pull requests only when the maintainer asks.
- Never bypass the hooks with `--no-verify`. Fix what they report.
- Run `scripts/check.sh` before saying something is done, and say plainly what you did not test.
- A failing test is a finding. Fix its cause; don't loosen it or rerun until it passes.
- Leave nothing running. Build with `-nodeReuse:false -p:UseSharedCompilation=false`, and with `-m:` and the number from `git config applecat.jobs` when it is set.
- Read [Writing a plugin](https://github.com/CatsAreCool710/applecat.core/blob/dev/docs/plugins.md) before you write one. If a script can do it, say so first.
- Write a failing test before you fix something. Without it you don't know whether you found the reason.
- Test the answer that never comes, the one that makes no sense, and the program or device that isn't there.
- Nothing waits on the thread of the window: no `.Result`, `.Wait()` or `Thread.Sleep`.
- A `catch` around everything hides mistakes. Catch what you expect, and test that the good case works too.
- Say on which systems it was tried, and never that it was when it wasn't.
- Tests never tell anyone what is playing or what is in this computer. Use `-me`.
- Never name other IRC clients in code, tests, documents or commit messages. Say what something does instead.
