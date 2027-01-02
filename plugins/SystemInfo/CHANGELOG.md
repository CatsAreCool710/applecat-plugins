# Changes in SystemInfo

## 1.12.2

- The programs that it asks on Linux can't take keys that you type in the terminal version

## 1.12.1

- Counts the traffic of networks that you removed
- On Linux, the name and the numbers are those of the same graphics card, and the processor is told better
- Knows Windows Server
- Tells when a drive has no space left
- Keeps the longest time that the computer was on when the file can't be written
- The time since restart is right when the clock changes
- A text with something slow in it doesn't measure everything twice

## 1.12.0

- /help plugin SystemInfo and /help sysinfo tell how to use it, with examples. They have its settings, texts and variables, and so has /help SystemInfo.format
- /set -preset SystemInfo.format lists the texts that it offers, and takes one of them

## 1.11.3

- Keys and aliases with its variables, such as $sysinfo.gpu, no longer hold up AppleCat while the computer is asked

## 1.11.2

- Everything doesn't tell the names that you gave to your drives. /sysinfo drivespace still does
- /sysinfo list says that the names of your drives can say something about you

## 1.11.1

- The most memory that AppleCat used is counted on a Mac as Activity Monitor does too
- On Linux, the memory of AppleCat leaves out what all programs share

## 1.11.0

- Everything tells the space once when there is only one drive. $alldrives has that of each drive and of all together
- On a Mac, the memory of AppleCat is what Activity Monitor shows, and not also what all programs share
- Times below a minute are told in seconds, such as how long AppleCat has been open

## 1.10.0

- Works on the Mac: the system, model, processor, graphics, screens, memory, drives, sound, battery, theme and packages of Homebrew. macOS tells all of it without a permission
- Knows VoiceOver as a screen reader
- The time since restart counts the time that a Mac was asleep
- The Mac isn't offered what it doesn't tell, such as the main board, temperatures, what is connected and /apps

## 1.9.0

- /apps tells which programs are open. Like the other short commands, it tells only you with -me
- /appstats has the most memory and the processor time that AppleCat used, and /netstats applecat has the IRC traffic and lines of every time that AppleCat was open, not only since it was opened
- New parts for what is connected: camera, mouse, keyboard, game controller, Bluetooth, HDR, brightness and the Wi-Fi signal on Linux
- New parts for the computer: UEFI or BIOS, its security chip, the kinds of cores, processor features, a neural processor, and what it is a virtual machine of
- New parts for how busy it is: how fast the drives read and write, threads, open handles, and the battery's power and size
- New parts for you: your time and time zone, AppleCat's version, and the terminal that it runs in
- The presets How busy it is now and What is connected
- The preset Everything says how long the computer has been on, and no longer since when by your clock

## 1.8.2

- -me tells only you beside a comma too, as in /sysinfo cpu,-me, and the short commands refuse words that they don't know
- How often AppleCat was open is right when it is opened twice at once
- Unloading the plugin while the graphics card is being asked can't close AppleCat any more
- AppleCat goes on while the computer is measured for a command

## 1.8.1

- On Linux, the names of drives such as /run/media/jane/Photos are told without your user name

## 1.8.0

- How busy the computer is can be in the status bar, in a format of your own. Turn it on under Status bar in the Extras menu, or with /set SystemInfo.statusbar on
- With -me, the answer is a line in the message list too, and no longer only spoken

## 1.7.0

- /netstats tells how much the network received and sent since the computer was started, for each of Ethernet, Wi-Fi and the like, and how fast it does now. /netstats applecat tells how much of it was IRC
- /appstats tells how long AppleCat has been open, how often it was opened, and what it used
- /diskspace, /sysmem and /screens are short for what is asked for most
- New: $adaptertraffic, $appuptime, $appruns, $appruntime, $apptraffic and $applines

## 1.6.0

- Its variables are $sysinfo.cpu, $sysinfo.memory and so on now, and only $cpu in its own format. $sysname is $os, $sysrelease $release, $sysedition $edition, $sysversion $version, $sysbuild $build and $sysarch $arch, also as parts of /sysinfo
- /sysinfo takes commas between parts, such as /sysinfo cpu, memory
- The private address is only one that means nothing outside your own network
- On Linux: laptops with two batteries, drives of ZFS, and the scale of the desktop
- /sysinfo list no longer holds up AppleCat

## 1.5.0

- New for the processor: $cpucache, $cpusocket, $cpubus and $cpumultiplier
- New for the graphics: $gputemp, $gpupower, $gpufan and $gpuspeed
- New for the memory: $memorymaker and $memorymost
- New for the drives: $drivespace, $storagefree, $storagetotal, $filesystem and $opticaldrives
- New for the computer: $case, $boardmaker, $boardname, $boardversion, $biosmaker, $biosversion and $biosdate
- New for the network: $networkadapter, $bandwidth, $download, $upload, $received and $sent
- $uptimerecord is the longest that the computer was on
- What a program only shows as a drive, such as a place on the web, isn't counted as one

## 1.4.1

- Doesn't hold up AppleCat on Linux while the desktop is slow to answer

## 1.4.0

- Works on Linux
- New for the processor: $physicalcores, $cpuspeednow, and on Linux $cputemp and $loadaverage
- New for the graphics: $gpuload and $gpumemoryused
- New for the memory: $memorytype, $memorymodules, $swap and $swapused
- New for what is connected: $disks, $monitors and $microphone
- New for the battery: $batteryhealth, $batterycycles and $powerplan
- New for the system: $installed, $secureboot, $language and $username, and on Linux $packages and $desktop
- Names a second graphics card that no screen uses, and long names of sound devices in full

## 1.3.0

- A preset for everything, and one that has what says something about you too

## 1.2.0

- Large sizes in TB and small ones in MB, or always in the unit you choose
- Presets for what it says

## 1.1.0

- The first version: /sysinfo, with a format and variables, or for one part at a time
