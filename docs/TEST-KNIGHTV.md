# Test: nobody falls off the Knight V

Rules as in `TEST-ROUND7.md`: new world only, private, only the two test accounts, console commands only. Only if old saves changed (`ally check`): stop at once.

## Solo, one PC
1. Game closed, unzip into a new folder, `console install`, `ally check`: PASS.
2. `console host alone`: PASS.
3. `console run knightv-solo.txt` (about 5 minutes, needs nobody).
4. `console run deaths-solo.txt` (its part 3 also checks that somebody who goes down gets off; this player dies, so run it last).

## Co-op, both PCs (after solo works)
Both in the game (`console host`, `console guest`), then at the same time: host `console run knightv-host.txt`, guest `console run knightv-guest.txt` (about 1 minute).

At the end on each PC: close the game, `ally check`, `console report`.

## What it means
- PART 1 (switched off): `knightv limit hit` / `landing` report a jolt that throws, and `knightv knockdown` says "fell off". If not, the test cannot tell anything about PART 2: report it.
- `knightv holds`: no jolt up to 200 throws the rider.
- `knightv knockdown`: "stayed on". The player must not look knocked down or stuck afterwards.
- `knightv nofalls`: PASS = no fall in all tries, at Strength 0 and at 30.
- Each drop and stop also says the health lost. **Note them**: a long fall while riding may now cost less health than on foot.
- `until 10 knightv walking`: getting off by choice still works.

Not tested here: steering into a real wall, tree or cliff, a real hit of an enemy, deep water (there the game still takes the rider off), the settings page, how it feels when ridden by hand.

Report: every FAIL line, all lines from `knightv` commands, the lines `knight v:` of `core.log`, and `core.log` and `console.log` as files.
