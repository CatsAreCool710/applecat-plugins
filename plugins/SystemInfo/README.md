# SystemInfo

`/sysinfo` tells the conversation about your computer. `/sysinfo -me` tells only you.

- `/sysinfo cpu memory` tells only those parts, and `/sysinfo list` shows you every part with its name.
- Some parts say something about you, such as your screen reader or the name of the computer. The list marks them, and none of them is in what it says at first.
- `/sysinfo settings` opens its settings.

For what is asked for most there are short commands. With `-me` after them, only you get the answer. Words that they don't know are refused, and nothing is told then:

- `/netstats`: how much the network received and sent since the computer was started, for each of Ethernet, Wi-Fi and the like, and how fast it does now. `/netstats applecat` tells how much of it was IRC, and shows only you how much each network took.
- `/appstats`: how long AppleCat has been open, how often it was opened, and what it used.
- `/diskspace`: how much is free on each drive.
- `/sysmem`: how much of the memory is in use.
- `/screens`: how large your screens are.

- **What /sysinfo says** decides which details are in it, and in what order.
- **Units** writes sizes in MB, GB or TB, whichever fits, or always in the one you choose.
- **Sizes**, **Decimal places of sizes**, **Time since restart** and **Storage** decide how they are written.
- Variables:
  - The system: `$sysinfo.os`, `$sysinfo.release`, `$sysinfo.edition`, `$sysinfo.version`, `$sysinfo.build`, `$sysinfo.arch`, `$sysinfo.installed`, `$sysinfo.packages`, `$sysinfo.desktop`, `$sysinfo.theme`, `$sysinfo.scale`, `$sysinfo.secureboot`, `$sysinfo.uptime`, `$sysinfo.uptimerecord`, `$sysinfo.started` and `$sysinfo.processes`.
  - The computer: `$sysinfo.model`, `$sysinfo.case`, `$sysinfo.board`, `$sysinfo.boardmaker`, `$sysinfo.boardname`, `$sysinfo.boardversion`, `$sysinfo.bios`, `$sysinfo.biosmaker`, `$sysinfo.biosversion` and `$sysinfo.biosdate`.
  - The processor: `$sysinfo.cpu`, `$sysinfo.physicalcores`, `$sysinfo.cores` (threads), `$sysinfo.cpuspeed`, `$sysinfo.cpuspeednow`, `$sysinfo.cpusocket`, `$sysinfo.cpubus`, `$sysinfo.cpumultiplier`, `$sysinfo.cpucache`, `$sysinfo.cpuload`, `$sysinfo.cputemp` and `$sysinfo.loadaverage`.
  - The graphics: `$sysinfo.gpu`, `$sysinfo.gpumemory`, `$sysinfo.gpumemoryused`, `$sysinfo.gpuload`, `$sysinfo.gpuspeed`, `$sysinfo.gputemp`, `$sysinfo.gpupower`, `$sysinfo.gpufan`, `$sysinfo.gpudriver`, `$sysinfo.screen`, `$sysinfo.screens` and `$sysinfo.monitors`.
  - The memory: `$sysinfo.memory`, `$sysinfo.memoryused`, `$sysinfo.memoryfree`, `$sysinfo.memoryload`, `$sysinfo.memorytype`, `$sysinfo.memorymodules`, `$sysinfo.memorymaker`, `$sysinfo.memorymost`, `$sysinfo.swap` and `$sysinfo.swapused`.
  - Drives and sound: `$sysinfo.storage`, `$sysinfo.drivespace`, `$sysinfo.storagefree`, `$sysinfo.storagetotal`, `$sysinfo.filesystem`, `$sysinfo.disks`, `$sysinfo.opticaldrives`, `$sysinfo.audio` and `$sysinfo.microphone`.
  - The battery: `$sysinfo.battery`, `$sysinfo.batterytime`, `$sysinfo.batteryhealth`, `$sysinfo.batterycycles` and `$sysinfo.powerplan`.
  - AppleCat: `$sysinfo.dotnet`, `$sysinfo.appmemory` and `$sysinfo.appuptime`.
  - What says something about you: `$sysinfo.screenreader`, `$sysinfo.contrast`, `$sysinfo.language`, `$sysinfo.connection`, `$sysinfo.networkadapter`, `$sysinfo.traffic`, `$sysinfo.adaptertraffic`, `$sysinfo.apptraffic`, `$sysinfo.applines`, `$sysinfo.appruns`, `$sysinfo.appruntime`, `$sysinfo.received`, `$sysinfo.sent`, `$sysinfo.bandwidth`, `$sysinfo.download`, `$sysinfo.upload`, `$sysinfo.computername`, `$sysinfo.username` and `$sysinfo.privateaddress`.

It works on Windows, Linux and the Mac. What a computer doesn't tell is blank, such as the temperature of the processor on Windows, which only an administrator can read.

## On the Mac

Nothing needs a permission. `$sysinfo.packages` counts those of Homebrew, and `$sysinfo.installed` is when the Mac was set up. A Mac with a processor of Apple's own leaves the speed of the processor, the graphics memory and the memory modules blank, since it doesn't have them or doesn't tell.

These parts aren't there at all, neither as variables nor in the list and the presets:

- `$sysinfo.edition`, `$sysinfo.desktop` and `$sysinfo.secureboot`
- of the main board and firmware: `$sysinfo.board`, `$sysinfo.boardmaker`, `$sysinfo.boardname`, `$sysinfo.boardversion`, `$sysinfo.biosdate` and `$sysinfo.memorymost`
- of the processor: `$sysinfo.cpuspeednow`, `$sysinfo.cpusocket`, `$sysinfo.cpubus`, `$sysinfo.cpumultiplier` and `$sysinfo.cputemp`
- of the graphics: `$sysinfo.gpumemoryused`, `$sysinfo.gpuspeed`, `$sysinfo.gputemp`, `$sysinfo.gpupower`, `$sysinfo.gpufan` and `$sysinfo.gpudriver`

## In the status bar

Turn on **How busy this computer is in the status bar** on the tab Status bar of the settings, or under Status bar in the Extras menu. **What the status bar shows** is its format. Say status reads it.

## Writing a format

Not every computer has a battery. Put such a part in brackets, and it is left out when there is nothing to fill in: `$os[, $battery battery]`.

The variables work in aliases, messages, CTCP replies and scripts too, while the plugin is loaded.

In its own format, `$cpu` is enough. In aliases, messages and scripts it is `$sysinfo.cpu`.
