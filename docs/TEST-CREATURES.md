# Bears, old mutants, cannibals on ziplines: one PC

`console X` and `ally X` as in `TEST-ROUND7.md`. New world only, private, console commands only. Only if old saves changed (`ally check`): stop at once.

1. Game closed, unzip into a new folder, `console install`, `ally check`: PASS.
2. `console host alone`: PASS.
3. `console run creatures-solo.txt` (needs nobody, about 20 minutes).
4. Four small pictures, the only things a text cannot prove. Put the player so that he looks at it:
   - a bear in daylight at about 8 m (`core bears here 20`): fur, no antlers, no part of a moose;
   - `core bears show roars` and a picture after 1 s: it stands on its rear legs, mouth open;
   - `core bears kill`, then the dead bear;
   - a cannibal on the rope (`zipline 36`, `core ziplines watch`, `spawn MaleCannibal 3`): his hands at the rope. Feet too high or too low: `core ziplines hang 2.2` with another number, and report the best one.
5. Close the game, `ally check`, `console report`.

## What it means
- `bears look` also writes which of the looks it is, the height of the head, the posture, the speed and the movement that plays. Bears of different homes look different: grizzly, dark brown, cinnamon, black. Watch one walk: no foot may slide, no jerk when it starts, turns or stops.
- `bears look`: every part of the moose is hidden, ours is drawn with fur, 4 to 6 hides. "looks like a moose" = the shape is missing, `core.log` says why ("no material", "no bone").
- `bears seen`: a bear is drawn and on the screen right now (right after a `picture`). `bears heard`: its sounds were played; whether they sound right only a person can tell. `picture X at Moose` fails when the bear is not near the middle of the picture.
- `bears status`: only bears near a player have a body, the others of the 6 live elsewhere on the island. That is no fault.
- `ziplines ropes` fails: `ziplines status` says for each rope how high it hangs, point by point, "-" where nobody can stand. Up to 4.8 m at the start, 4.2 m at the end.
- `bears hitme`: the paw came down in front of the player and the game was told. Without god mode a blow costs about 26 health before armour; try once at the end with `god off`.
- `bears fled`: a small cannibal was told to run and does. `bears fought`: a big one or a group goes for it, or it hunts one. Both have chance in them: repeat once before reporting.
- `mutants none` on day 15 must PASS: they never come before day 21. `came` needs a player under the open sky.
- `core cost`: a finding when a feature's own part of a frame is over 3 ms.

## With two players (later, in the co-op round)
- The guest: `core bears look` and `core bears hitme` near the same bear, and a picture of a rider on the rope. `core ziplines` and the rest only on the host.

## Report
The FAIL lines (not SKIP), `core.log`, `console.log`, the pictures.
