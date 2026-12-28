# Changes in RoomTemps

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
