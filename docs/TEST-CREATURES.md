# Bears, old mutants, cannibals on ziplines: one PC

`console X` and `ally X` as in `TEST-ROUND7.md`. New world only, private, console commands only. Only if old saves changed (`ally check`): stop at once.

1. Game closed, unzip into a new folder, `console install`, `ally check`: PASS.
2. `console host alone`: PASS.
3. `console run creatures-solo.txt` (needs nobody, about 20 minutes).
4. The pictures come by themselves (`UserData/ExpandedTestConsole/pictures`), small copies of all of them into the report: `bear-near`, `bear-walk-1` to `6`, `bear-run-1` to `6`, `bear-roars-1` to `3`, `bear-attack-1` to `4`, `bear-dead`, `zipline-rider`. The rider's feet too high or too low: `core ziplines hang 2.2` with another number, and report the best one.
   From `core.log` every line with `walks:` and `ziplines:`.
5. Close the game, `ally check`, `console report`.

## What it means
- `bears look` also writes which of the looks it is, the height of the head, the posture, the speed and the movement that plays. Bears of different homes look different: grizzly, dark brown, cinnamon, black. Watch one walk: no foot may slide, no jerk when it starts, turns or stops.
- `bears look`: every part of the moose is hidden, ours is drawn with fur, 4 to 6 hides. "looks like a moose" = the shape is missing, `core.log` says why ("no material", "no bone").
- `bears stage` and `staged`: puts the player where nothing stands between them and a line 8 m ahead, and a bear onto that line. Bushes nobody can bump into may still be in the way: say so. `walks`, `runs`, `stands` tell the bear what to do there, `free` gives it its own mind back: it then warns and attacks.
- `bears smooth`: from every frame since `walks` or `runs`. The paw on the ground must stay (under 35 % of the bear's speed), under 5 % uneven frames.
- `walks probe` and `walks probed`: one cannibal walks in five ways for 5 s each. `core.log` says for each how far he came, whether he had a way and why the game ended it. PASS = the second way, the one the mod uses, works. If only a later one works, that is the answer to why allies, traders and riders stood still.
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
