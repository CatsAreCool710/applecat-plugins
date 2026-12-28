# SystemInfo

`/sysinfo` tells the conversation about your computer. `/sysinfo -me` tells only you.

- `/sysinfo cpu memory` tells only those parts, and `/sysinfo list` shows you every part with its name.
- Some parts say something about you, such as your screen reader or the name of the computer. The list marks them, and none of them is in what it says at first.
- `/sysinfo settings` opens its settings.

- **What /sysinfo says** decides which details are in it, and in what order.
- **Units** writes sizes in MB, GB or TB, whichever fits, or always in the one you choose.
- **Sizes**, **Decimal places of sizes**, **Time since restart** and **Storage** decide how they are written.
- Variables:
  - The system: `$sysname`, `$sysrelease`, `$sysedition`, `$sysversion`, `$sysbuild`, `$sysarch`, `$installed`, `$packages`, `$desktop`, `$theme`, `$scale`, `$secureboot`, `$uptime`, `$uptimerecord`, `$started` and `$processes`.
  - The computer: `$model`, `$case`, `$board`, `$boardmaker`, `$boardname`, `$boardversion`, `$bios`, `$biosmaker`, `$biosversion` and `$biosdate`.
  - The processor: `$cpu`, `$physicalcores`, `$cores` (threads), `$cpuspeed`, `$cpuspeednow`, `$cpusocket`, `$cpubus`, `$cpumultiplier`, `$cpucache`, `$cpuload`, `$cputemp` and `$loadaverage`.
  - The graphics: `$gpu`, `$gpumemory`, `$gpumemoryused`, `$gpuload`, `$gpuspeed`, `$gputemp`, `$gpupower`, `$gpufan`, `$gpudriver`, `$screen`, `$screens` and `$monitors`.
  - The memory: `$memory`, `$memoryused`, `$memoryfree`, `$memoryload`, `$memorytype`, `$memorymodules`, `$memorymaker`, `$memorymost`, `$swap` and `$swapused`.
  - Drives and sound: `$storage`, `$drivespace`, `$storagefree`, `$storagetotal`, `$filesystem`, `$disks`, `$opticaldrives`, `$audio` and `$microphone`.
  - The battery: `$battery`, `$batterytime`, `$batteryhealth`, `$batterycycles` and `$powerplan`.
  - AppleCat: `$dotnet` and `$appmemory`.
  - What says something about you: `$screenreader`, `$contrast`, `$language`, `$connection`, `$networkadapter`, `$traffic`, `$received`, `$sent`, `$bandwidth`, `$download`, `$upload`, `$computername`, `$username` and `$privateaddress`.

It works on Windows and Linux. What a computer doesn't tell is blank, such as the temperature of the processor on Windows, which only an administrator can read.

## Writing a format

Not every computer has a battery. Put such a part in brackets, and it is left out when there is nothing to fill in: `$sysname[, $battery battery]`.

The variables work in aliases, messages, CTCP replies and scripts too, while the plugin is loaded.
