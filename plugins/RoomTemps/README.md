# RoomTemps

Tells others how warm your rooms are, from the Sensibo controllers of your air conditioners.

## Before the first time

It needs an API key of your Sensibo account, which is free:

1. Type `/roomtemp signin`, or choose **Sign in to Sensibo** in the Extras menu. It opens [the page of Sensibo](https://home.sensibo.com/me/api) in your browser. `/roomtemp` does the same while there is no key.
2. Sign in there, add an API key and copy it.
3. Go back to AppleCat, paste the key in the window that waits there, and choose Save. It tells you whether the key works.

Keep the key to yourself: whoever has it can control your air conditioners. AppleCat keeps it as it keeps your passwords. You can delete it on the same page of Sensibo at any time.

## Commands

- `/roomtemp` tells this conversation how warm your rooms are, such as 23.4°C in Lounge room and 21°C in Bedroom. `/roomtemp -me` tells only you.
- `/roomtemp bedroom` is about that room. A part of its name is enough.
- `/roomtemp list` shows all that is known about every room: temperature, humidity, what it feels like, what the air conditioner is set to and how fast it blows, whether Climate React is on and at what limits, and whether the filter needs cleaning. For a controller that isn't connected it says when its last reading was. Only you see it.
- `/roomtemp auto on` announces it in this channel or private chat, once an hour. `/roomtemp auto off` ends it, and `/roomtemp auto list` shows where it is on. **Announce your room temperatures here**, in Conversation settings, does the same.
- `/roomtemp signin` opens the page of Sensibo, to get a first key or another one.
- `/roomtemp settings` opens its settings. The key can be changed there too.

**Hear your room temperatures**, **Tell your room temperatures** and **Sign in to Sensibo** are in the Extras menu, and can have keys.

## Settings

- **What /roomtemp says**: choose one of the presets, or write your own. Put a part in brackets to leave it out when there is nothing to fill in.
- **Temperatures in**: what the Sensibo app uses, Celsius, Fahrenheit or both.
- **Rooms never to tell about**: their names, with commas between them. Only `/roomtemp list` shows them.
- **When announcing is turned on, minutes between announcements**: 60 at first, and 10 at least. It announces nothing until you turn that on in a conversation.

What your air conditioner is set to can show others whether you are at home. It is only told when you choose a format with `$roomac` in it.

## Variables

They work in aliases, messages and scripts too. They are about 15 minutes old at most while Sensibo can be reached, and empty without a reading from the last half hour.

- `$roomtemps`: how warm the rooms are. Rooms with the same are named together, here and in the others, such as 21°C in Bedroom and Lounge room
- `$roomtoday`: how warm they are, with the lowest and highest of today, such as Bedroom is 21°C, between 18°C and 24°C today
- `$roomhumidity`: how humid they are
- `$roomclimate`: both
- `$roomfeels`: how warm they feel
- `$roomac`: what the air conditioners are set to, such as cooling to 25°C in Bedroom

## What it asks

It asks `home.sensibo.com`, with your key, for the names of your rooms, what was measured there, what the air conditioners and Climate React are set to, and whether a filter needs cleaning. It does when you use a command, when it announces, and every 15 minutes for the variables. For `$roomtoday` it also asks for the readings of the last day, once for each room, at most every 15 minutes. It does so only for a format that has it, and for an hour after a message or script had it. The first one in a message can be without the lowest and highest. It doesn't ask for your address, changes nothing in your account, and asks nothing before there is a key. You sign in in your browser, so AppleCat never sees your Sensibo password. It asks directly, also when AppleCat connects to a network through a proxy.

It isn't made by Sensibo. It works on Windows, Linux and Mac.
