# BrowserExtras

Tells others about the page that you have open in Firefox, Chrome, Brave, Edge or another relative of theirs, and lists your tabs. It is for Windows.

- `/www` tells this conversation the title and link of the page in the browser window that you used last, and which browser that is. `/www -me` tells only you.
- `/www firefox` takes the page of that browser, and `/www title`, `/www link`, `/www site`, `/www browser` and `/www tabs` tell only that part.
- `/pages all` tells this conversation your open pages, up to 10 at first. Only those whose address is known are told, which is the one that each window shows. It says how many were left out. `/pages all -me` tells only you, with all of them, which is good to do before. When Now playing is installed, YouTube and other sites that it knows are left out.
- `/browsers` tells which browsers are open, with how many tabs.
- `/pages` lists the open tabs of every browser, with which of them plays sound. `/pages cat` has only those with that word. You can tell this conversation about one, or copy its link or title. Only you see the list.
- Its settings are **What /www says**, **What /pages all says** and **What /browsers says**, each with presets, **Most pages that /pages all names**, **Leave YouTube and the like out of /pages all when Now playing is installed**, and **Browsers to ignore, such as Edge, Brave**.
- The variables are `$www.title`, `$www.link`, `$www.site` and `$www.browser` for the page, and `$www.pages`, `$www.links`, `$www.sites`, `$www.tabs`, `$www.browsers` and `$www.browserswithtabs` for all of them.
- All are in the Extras menu, under Browser, and can have keys.

Browsers give the names of all their tabs, but only the link of the one that each window shows. Links are told without what sites add to follow you. A page in a private window is never told, and neither is one on your own network, or with something in its link that looks like a password, a key or a session. Where a browser doesn't tell the link, nobody can know that. So those tabs are left out of `/pages all` and its variables, and others only get the title of one when you tell about it yourself, from the list of `/pages` or with `/www`. No program can know every site, though, so have a look with `/www -me` before you tell others about a page that you are logged in to. Nothing is asked of any website or service.

In its own format, `$title` is enough. In aliases, messages and scripts it is `$www.title`.
