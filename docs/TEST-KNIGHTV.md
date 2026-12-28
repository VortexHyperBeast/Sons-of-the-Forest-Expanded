# Test: Strength holds you on the Knight V

Rules as in `TEST-ROUND7.md`: new world only, private, only the two test accounts, console commands only. Only if old saves changed (`ally check`): stop at once.

## Solo, one PC
1. Game closed, unzip into a new folder, `console install`, `ally check`: PASS.
2. `console host alone`: PASS.
3. `console run knightv-solo.txt` (about 6 minutes, needs nobody).

## Co-op, both PCs (after solo works)
Both in the game (`console host`, `console guest`), then at the same time: host `console run knightv-host.txt`, guest `console run knightv-guest.txt` (about 2 minutes).

At the end on each PC: close the game, `ally check`, `console report`.

## What it means
- `core knightv status`: PASS with the Strength level and the factors. At Strength 0 all factors are x1.00, at 30 they are x1.60 (hit), x1.50 (speed and air).
- `knightv limit hit` / `landing`: the jolt that throws. It must be clearly higher at Strength 30 than at 0. In co-op the host (30) and the guest (0) differ the same way.
- `knightv riding` after `strength 30`: still on, a level-up throws nobody.
- `knightv drop H [speed]` and `stop speed`: real physics, each line says "fell off" or "stayed on" and the health lost. The two `knightv count` lines are the result: fewer falls, or as many, at Strength 30; never more. A drop where both stayed on and lost no health means nothing.
- Health lost after a fall at Strength 30 should be like at Strength 0.

Not tested here: steering into a real wall or tree, a knock-down by an enemy (it throws as in the game), the settings page, the feel of it while riding by hand.

Report: every FAIL line, all lines from `knightv` and `strength` commands, the lines `knight v:` of `core.log`, and `core.log` and `console.log` as files.
