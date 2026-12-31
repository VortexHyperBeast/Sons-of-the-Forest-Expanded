# Loose items: more logs, sticks, rocks, fish and bones

`console X` and `ally X` as in `TEST-ROUND7.md`. New world only, private. Only if old saves changed (`ally check`): stop at once.

Before: VSync off and no frame rate cap (note the old values and restore them after). Same spot, do not move or turn while measuring.

## Solo (`console host alone`, then `console run items-solo.txt`)
1. No FAIL lines. "the game counts none of them": the limit was not tested, whatever the frame times say. After each `scatter`, note the `items:` line: the number kept per kind must reach the game's limit, then 5x of it.
2. Report every `frames:` line with the `items:` line before it. Compare milliseconds at the same spot, not frames per second.
3. `ally command save`, wait 10 s. Report the save folder's size. Then load it (`title`, load the newest test world) and report how long loading takes and the `items count` after it.
4. Look once: do the scattered logs lie on the ground, not inside it?

## Co-op (`items-host.txt` and `items-guest.txt`)
5. The guest's `items:` line shows about the same logs and sticks as the host's. Report both PCs' `frames:` lines.

Default is 2x until these numbers say otherwise.
