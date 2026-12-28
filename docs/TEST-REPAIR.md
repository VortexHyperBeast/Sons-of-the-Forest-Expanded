# Test: bases repair themselves

Rules as in `TEST-ROUND7.md`: new world only, private, only the two test accounts, console commands only. Only if old saves changed (`ally check`): stop at once.

## Solo, one PC
1. Game closed, unzip into a new folder, `console install`, `ally check`: PASS.
2. `console host alone`: PASS.
3. `console run repair-solo.txt` (about 15 minutes, needs nobody).

## Co-op, both PCs (after solo works)
Both in the game (`console host`, `console guest`), then at the same time: host `console run repair-host.txt`, guest `console run repair-guest.txt` (about 7 minutes).

At the end on each PC: close the game, `ally check`, `console report`.

## What it means
- `build base`, `build fire`, `base hit`, `base hurt`, `hours` only set up the test. A FAIL there is a fault of the test: copy the line. If `build base` fails, everything about the house means nothing. Its lines name the blueprints and the kinds of pieces.
- `base bent`: the logs of hit pieces are crooked. In co-op the guest sees it too.
- `core repair begun`: after 2 hours some health is back, but not all.
- `core repair whole N`: at least N pieces were made whole and nothing of the base is damaged any more, 8 to 9 hours after the damage.
- `base straight`: every log is back at its old place. In co-op also on the guest's PC, that is the important one there.
- Every piece is hit in part 5 (and in the co-op test). `core repair whole` and `base straight` must PASS, also on the guest's PC. "planks on the place of another one" has to be 0. `repairs: FloorStructure ... part(s) were not back at their old place, now they are` in `core.log` is the correction at work.
- `repairs: the game cannot repair ...` in `core.log` is no fault by itself: the mod mends that piece itself. A feature that gets switched off is one.
- `core repair others`: the campfire keeps its damage, it is not part of a base.
- `core repair untouched`: switched off in the settings, nothing is repaired.
- `core repair saved`: only that the waiting time can be written and read.

Not tested here: a real save and reload in the middle of a repair, sleeping in a bed (the clock is set instead), damage by real cannibals, stone buildings, a very big base.

Report: the FAIL lines, the line `core repair status`, all lines `repairs:` of `core.log`, and `core.log` and `console.log` as files.
