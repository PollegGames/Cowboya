# Laboratory doors: diagnosis (2026-12-09)

## Code (fixed)
- `DoorController`: a door asked to open while it was still closing (or the reverse) ignored the request
  until the 5 s safety check. A robot arriving behind another one waited up to 5 s in front of a closed door.
  The door now turns around at once.
- `PositionTriggerZone` ignored the room scale. `ROOM Upgrades Player` (ROOM_Laboratory_4) is stretched 1.6x
  in the scene, so its door zones were narrower than its doors. Zone size and offset now follow the scale.

## Scene (fixed 2026-12-09)
The real floor tops did not match at the doorways (floors overlap there, so each mismatch was a step):
lift rooms 14.49 / 1.49, Collection whites 15.01 (+0.52), Stats 14.81 (+0.32), Collection colors 2.00 (+0.51),
Upgrades Player 1.79 (+0.30). The four lab rooms were moved down so every floor top equals the lift's
(14.49 top row, 1.49 bottom row). Lift rooms are unchanged; the doors inside each room move with it.

Root positions before the fix:

| Row    | Room                         | y      |
|--------|------------------------------|--------|
| top    | ROOM Collection cube whites  | 20.00  |
| top    | ROOM_lift_labo               | 19.67  |
| top    | ROOM Stats                   | 19.80  |
| bottom | ROOM Collection cube colors  | 6.99   |
| bottom | ROOM_lift_labo (1)           | 6.67   |
| bottom | ROOM Upgrades Player (x1.6)  | 6.78   |

Root y differences alone (0.1 to 0.33) understated the steps, because the lift floors sit lower in their prefab.
