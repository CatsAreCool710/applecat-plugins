# Changes in RoomTemps

## 1.3.0

- /help plugin RoomTemps and /help roomtemp tell how to use it, with examples. They have its settings, texts and variables, and so has /help RoomTemps.format
- /set -preset RoomTemps.format lists the texts that it offers, and takes one of them

## 1.2.0

- A preset called Everything for all rooms, and the one for each room has the lowest and highest of today too

## 1.1.2

- After signing out, or with another key, nothing is told of the rooms any more, also when Sensibo was being asked
- Rooms with a comma in their name can be kept private, and you are told of names on that list that are no room of yours
- Your own words for each room are about the network that they go to
- -me tells only you beside a comma too, as in /roomtemp office,-me
- An answer of Sensibo that isn't complete is told of as such

## 1.1.1

- When Sensibo can't be reached, the status bar asks it again after 5 minutes, and not each minute

## 1.1.0

- Your room temperatures can be in the status bar, in a format of your own. Turn them on under Status bar in the Extras menu, or with /set RoomTemps.statusbar on
- With -me, the answer is a line in the message list too, and no longer only spoken

## 1.0.0

- The first version: /roomtemp, for all rooms or one, in one of seven formats or your own
- Rooms with the same are named together, such as 21°C in Bedroom and Kitchen
- The lowest and highest of today, with $roomtemp.today, $roomtemp.low and $roomtemp.high
- /roomtemp list also tells you the fan, Climate React, when the filter needs cleaning, and when a controller was last connected
- Your own words for each room, with 24 variables, such as $roomtemp.temps, $roomtemp.average and $roomtemp.humidity
- Announces your room temperatures by itself in the channels where you want that
- /roomtemp signin asks for the key of your Sensibo account and tries it, and /roomtemp signout deletes it here
