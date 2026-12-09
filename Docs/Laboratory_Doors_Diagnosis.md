# Laboratory doors: diagnosis (2026-12-09)

## Code (fixed)
- `DoorController`: a door asked to open while it was still closing (or the reverse) ignored the request
  until the 5 s safety check. A robot arriving behind another one waited up to 5 s in front of a closed door.
  The door now turns around at once.
- `PositionTriggerZone` ignored the room scale. `ROOM Upgrades Player` (ROOM_Laboratory_4) is stretched 1.6x
  in the scene, so its door zones were narrower than its doors. Zone size and offset now follow the scale.

## Scene (not changed, to decide)
Room heights in `Level_Laboratory.unity` differ, so the floor makes a small step at each doorway:

| Row    | Room                         | y      |
|--------|------------------------------|--------|
| top    | ROOM Collection cube whites  | 20.00  |
| top    | ROOM_lift_labo               | 19.67  |
| top    | ROOM Stats                   | 19.80  |
| bottom | ROOM Collection cube colors  | 6.99   |
| bottom | ROOM_lift_labo (1)           | 6.67   |
| bottom | ROOM Upgrades Player (x1.6)  | 6.78   |

Steps of 0.1 to 0.33 units: the wheels (round, low) catch on them more than feet do. Aligning every room of
a row on the same y (for example the lift's) should remove the step. Rooms also sit at different z
(-0.76, 0, 0.51), which only changes drawing order.
