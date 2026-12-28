# Test: night vision and thermal goggles

Rules as in `TEST-ROUND7.md`: new world only, private, only the two test accounts, console commands only. Only if old saves changed (`ally check`): stop at once.

## Solo, one PC
1. Game closed, unzip into a new folder, `console install`, `ally check`: PASS.
2. `console host alone`: PASS.
3. `console run goggles-solo.txt` (about 6 minutes, needs nobody). The game must stay in front, otherwise the pictures are black.

## Co-op, both PCs (after solo works)
Both in the game (`console host`, `console guest`), then at the same time: host `console run goggles-host.txt`, guest `console run goggles-guest.txt` (about 3 minutes).

At the end on each PC: close the game, `ally check`, `console report`.

## What it means
The game takes the pictures itself: `UserData/ExpandedTestConsole/pictures`. They matter most here, a PASS does not say that it looks good.
- `core goggles found`: the game's goggles and all our parts are there. It says whether warm ones are drawn as `paint` (wanted) or `glow` (the fallback).
- Pictures 1 to 6: 3 must show clearly more than 1 and 2, with a black rounded edge, wide in the corners and thin at the sides. 6 has no edge. 4 is with the lamp, which is otherwise only on under the ground.
- Pictures 7 to 9: cannibals orange, Kelvin blue, nothing else painted, nobody visible through a hill or tree, no glare. If bodies are black or everything is painted, the paint does not work: then say how 8 (`glow`) looks.
- `marked`: they were marked, not that it is visible. That is what the pictures are for. "hidden behind something" in `enemies ahead` explains somebody missing.
- `frames`: time per frame without a frame limit. `frames turns 1 A or B` switches between A and B eight times in the same place and fails if B costs more than the limit: only this says what something costs. `frames compare` of measurements minutes apart does not (test-run352: 1.91 ms more after 13 steps and 2.5 hours of game time, goggles off both times).
- `enemies ahead` turns the player if there is water or no room ahead; so 7 to 10 may show another place than 1 to 6.
- `core goggles clean`: taken off, nothing of it is left. On the guest: the host's goggles do not change the guest's view.
- `core goggles seen` (co-op): the game's model is on the other player's head. The line lists its parts and how high they are; the head is about 1.6 m above the feet.

Not tested here: the N key, both bumpers of a gamepad, the settings page, caves, an empty battery.

Report: the FAIL lines, all lines with `goggles` or `frames`, `core.log` and `console.log` as files, and the pictures (in small, about 960 wide).
