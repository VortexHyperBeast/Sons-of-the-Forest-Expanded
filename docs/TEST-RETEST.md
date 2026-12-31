# Solo retest after round 7: one PC

`console X` and `ally X` as in `TEST-ROUND7.md`. New world only, private, console commands only. Only if old saves changed (`ally check`): stop at once.

1. Game closed, unzip into a new folder, `console install`, `ally check`: PASS.
2. `console host alone`: PASS. `console report` shows `PASS loaded: ... 0.8.2`.
3. `console run retest-solo.txt` (needs nobody, about 5 minutes).
4. Close the game, `ally check`, `console report`.

## What it means
- Part 1 tests the tracking itself. If something fails there, no `track` line below proves anything: report that first.
- Part 2: `track check any away me for 5` = he himself really walked away from the player for 5 s. `all dead`: the stopped runner.
- Part 3: `began` = the tactics started because one of them went for the player, before anybody was hurt. Then a hurt one runs away and comes closer again. `helped` = he called somebody; `arrived` = a called one really came from far to within 12 m of the player. On a FAIL copy the line `comes back, 0 called to help (...)` of `core.log`: it says why nobody could come. If `enemies calm` fails, the lines about help prove nothing.
- Part 4: `track more attack` = all six together really began more attacks per minute with tactics than without. `bolder` counts choices, and only of those whose turn it is.
- Leg shots and armour are in `guns-solo.txt` now (`TEST-GUNS.md`): `core guns fell` passes only when his head was really down (below 45 % of its height). "no free line to the body" = the hit plate is still on him, a fault of the mod.
- `core cost`: a finding when a feature's own part of a frame is over 3 ms, copy the line. The time of the tracking is a line of its own.

## Report
The FAIL lines (not SKIP), `core.log`, `console.log` and the folder `UserData/ExpandedTestConsole/track/`.
