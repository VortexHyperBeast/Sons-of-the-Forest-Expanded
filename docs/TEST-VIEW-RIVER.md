# View distance and faster river logs

`console X` and `ally X` as in `TEST-ROUND7.md`. New world only, private, console commands only. Only if old saves changed (`ally check`): stop at once.

## Solo, one PC
1. Game closed, unzip into a new folder, `console install`, `ally check`: PASS.
2. `console host alone`: PASS.
3. `console run view-solo.txt` (about 5 minutes), then `console run river-solo.txt` (about 3 minutes). Neither needs anybody.
4. Close the game, `ally check`, `console report`.

## Co-op (river only, the view distance is for each PC alone)
Both in the game, both `god on`. Host: `console do "core river fast"`, `console do "river"`. Guest: `console do "goto partner"`, `console do "river log 2"`. After 10 s on both: `console do "core river status"`. On one of the two PCs the logs must go about 3 m/s, that one owns them; the other says "no log of this PC in a river".

## What it means
- `core view seen`: how many pieces of the house the camera really draws from there. `core view further` is the result: PASS when 2x or 4x showed the house at least 1.4 times as far as the game does.
- `base seen` looks at the house and asks `core view seen`. Every line says how many pictures were found by looking, and how many are enlarged: at 2x and 4x "found by looking" must not be 0, and nearly all known ones must be at that number.
- `core view limits`: the three distances at which the game hides a piece (circle of the grid, too small on the screen, layer of the camera). If the house is hidden too early, the smallest of them says why.
- FAIL of `further` with the same distance at 1x and 4x: copy both `limits` lines.
- `core view fps` at the end: the cost. Compare the lines, buildings and world 1x is the game.
- A line `view distance: grid of ...` in `core.log` is needed once in the report.
- `core river status`: speed, way, height and "fastest up". Fast must be clearly quicker than part 1. "Fastest up" over 1.5 m/s in part 2 or 3 = still jumping.
- `river` tries 8 real rivers one after the other (places from the game's files) and takes the first that is 0.6 m deep for 16 m; `river log 2` lays the logs there. Every place tried is a line `river StreamC at ...`: report them.
- `river moves 2`: one log was that fast for about a second; `river went 12`: one came 12 m far. Trips that are over are listed with the reason; "out of the water" = it was carried onto the bank, report the line.
- `river` says that no known river is deep enough: report its lines, then part 2 and 3 prove nothing.
- "lies against something" is fine for a log that got stuck; it is tried again.

Not tested here: how it looks (trees hide the house in pictures), a really large base, a guest's view of far buildings.

Report: every FAIL line, all lines of `core view` and `core river`, and `core.log` and `console.log` as files.
