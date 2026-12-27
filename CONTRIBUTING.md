# Working on the plugins

You need the .NET 11 SDK. After cloning, run `scripts/setup-dev.sh` once (on Windows, in Git Bash). It turns on the hooks, switches to `dev` and gets AppleCat's core, which is a submodule.

- **A plugin** is a folder in `plugins` with a project, a class that is an `IPlugin`, and a `package.json` with its version, what it does, its author and its license. Add the project to `applecat-plugins.slnx`.
- **`dev`** is where work happens. **`main`** is stable and only takes merges from `dev`, when `scripts/check.sh` passes.
- **Commits:** the first line is a plain sentence of 72 characters at most that says what changes for someone, such as `Tell the genre of what is playing`. After an empty line, say why and how it was tried.
- **What people would notice** gets a line in `CHANGELOG.md` and a new version in `package.json`, with a line for people who use it in `changes`.
- **Variables** can be asked for by any thread, and have to be quick.
- **Nothing private** goes into what a command says unless the user puts it in the format.
- **The license** is the GNU General Public License, version 3 or later. `scripts/headers.sh --add` writes its notice into new files.

To keep builds from taking the whole processor, `git config applecat.jobs 4` lets the scripts use four at a time.
