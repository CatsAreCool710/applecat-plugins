# SystemInfo

`/sysinfo` tells the conversation about your computer. `/sysinfo -me` tells only you.

- `/sysinfo cpu memory` tells only those parts, and `/sysinfo list` shows you every part with its name.
- Some parts say something about you, such as your screen reader or the name of the computer. The list marks them, and none of them is in what it says at first.
- `/sysinfo settings` opens its settings.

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
  - AppleCat: `$sysinfo.dotnet` and `$sysinfo.appmemory`.
  - What says something about you: `$sysinfo.screenreader`, `$sysinfo.contrast`, `$sysinfo.language`, `$sysinfo.connection`, `$sysinfo.networkadapter`, `$sysinfo.traffic`, `$sysinfo.received`, `$sysinfo.sent`, `$sysinfo.bandwidth`, `$sysinfo.download`, `$sysinfo.upload`, `$sysinfo.computername`, `$sysinfo.username` and `$sysinfo.privateaddress`.

It works on Windows and Linux. What a computer doesn't tell is blank, such as the temperature of the processor on Windows, which only an administrator can read.

## Writing a format

Not every computer has a battery. Put such a part in brackets, and it is left out when there is nothing to fill in: `$os[, $battery battery]`.

The variables work in aliases, messages, CTCP replies and scripts too, while the plugin is loaded.

In its own format, `$cpu` is enough. In aliases, messages and scripts it is `$sysinfo.cpu`.
