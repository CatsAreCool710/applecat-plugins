# BrowserExtras

Tells others about the page that you have open in Firefox, Chrome, Brave, Edge or another relative of theirs, and lists your tabs. It is for Windows and the Mac, where [Firefox can't be asked](#on-the-mac).

- `/www` tells this channel or chat the title and link of the page in the browser window that you used last, and which browser that is. `/www -me` tells only you.
- `/www firefox` takes the page of that browser, and `/www title`, `/www link`, `/www site`, `/www browser` and `/www tabs` tell only that part.
- `/pages all` tells this channel or chat your open pages, up to 10 at first. `/pages all -me` tells only you, which is good to do before. When Now playing is installed, YouTube and other sites that it knows are left out. Only you hear how many pages are left out.
- `/browsers` tells which browsers are open, with how many tabs.
- `/pages` lists the open tabs of every browser, on Windows with which of them plays sound. `/pages cat` has only those with that word. The title names the channel or private chat where you can tell others about a page. You can also copy a link or title. Only you see the list.
- Its settings are **What /www says**, **What /pages all says** and **What /browsers says**, each with presets, **Most pages that /pages all names**, **Leave YouTube and the like out of /pages all when Now playing is installed**, **Leave tabs whose address isn't known out of /pages all** (only on Windows), and **Browsers to ignore, such as Edge, Brave**. The Mac has one more, **Include Safari**.
- The variables are `$www.title`, `$www.link`, `$www.site` and `$www.browser` for the page, and `$www.pages`, `$www.links`, `$www.sites`, `$www.tabs`, `$www.browsers` and `$www.browserswithtabs` for all of them.
- All are in the Extras menu, under Browser, and can have keys.

On Windows, browsers give the names of all their tabs, but only the link of the one that each window shows. Links are told without what sites add to follow you. A page in a private window is never told, and neither is one on your own network. Where a browser doesn't tell the link, nobody can know that. So `/pages all` can tell the title of a page on your own network that is open in the background. Turn on **Leave tabs whose address isn't known out of /pages all** to have only the tab that each window shows, and be told how many were left out.

No program can know every site, though, so have a look with `/www -me` before you tell others about a page that you are logged in to. Nothing is asked of any website or service.

A page isn't told either when its link has something that could let others in, or that only you should have:

- a name and password, or something called token, session, password, key, code or the like
- what follows reset, session, token, password, invite or the like in the path, such as `/reset/token/EXAMPLE`
- the key of a video on Vimeo that isn't listed, such as `vimeo.com/123456789/0a1b2c3d4e`
- a long mix of letters and digits, as in a link that was shared with you, in the path or behind the `#`

Ordinary links stay as they are: articles, headings such as `#installation`, and the lines, comments and commits of code. A YouTube video is told with nothing after it, neither its time nor the list that it is in.

## On the Mac

- It works with Chrome, Brave, Edge, Vivaldi, Opera and Chromium, which give the link of every tab, so there is no setting to leave out those without. They don't tell which one plays sound. Firefox takes no questions there.
- When you first use one of the commands, macOS asks for each browser that is open whether AppleCat may control it. It has no smaller permission for asking about pages. If you say no, the commands tell you so, and you can change it in System Settings, Privacy & Security, Automation.
- `/www` tells the page of the browser that you used last. When that one can't be read, since you said no, or since it is Firefox, or Safari without the setting below, nothing is told and you hear why. The same goes when no window of your browsers is on the screen. The page of another browser is only told when you name it, such as `/www brave`.
- When a tab is moved or goes to another page while it is asked about, AppleCat asks again, and tells nothing when that goes on.
- Of a private window, only that there is one is known. Nothing in it is asked for.
- Safari doesn't tell which of its windows are private, so it is left out. **Include Safari** in the settings changes that, and then nothing keeps a page of a private window from being told. Have a look with `/www -me` first.

In its own format, `$title` is enough. In aliases, messages and scripts it is `$www.title`.
