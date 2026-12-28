# Test: better flashlight

Rules as in `TEST-ROUND7.md`: new world only, private, only the two test accounts, console commands only. Only if old saves changed (`ally check`): stop at once.

## Solo, one PC
1. Game closed, unzip into a new folder, `console install`, `ally check`: PASS.
2. `console host alone`: PASS.
3. `console run flashlight-solo.txt` (about 5 minutes). At "take a picture now" in `console.log` take one background picture: one of the old light, one of the new.

## Co-op, both PCs (after solo works)
Both in the game (`console host`, `console guest`), then at the same time: host `console run flashlight-host.txt`, guest `console run flashlight-guest.txt`. One picture on each PC.

At the end on each PC: close the game, `ally check`, `console report`.

## What it means
- `flashlight`: the light is in the hand and shines. A FAIL with "waited 15 s for the flashlight to shine": copy the line and `core flashlight status`.
- `core flashlight status` / `others`: the values the game had and the ones the mod set (cone, range, dimmer, intensity, shadows). Report them whole.
- `core flashlight frames`: without a light, game light, mod light. Report all lines. The mod's light should cost about the same as the game's (2 ms more at most). With "vsync" or "cap" above 0 the averages can hide a difference.
- Pictures: the new cone is clearly wider, brighter and reaches further, and close ground is not a white spot.

Report: the lines above, FAIL lines, every `flashlight` line of `core.log`, the pictures, `core.log` and `console.log`.

Not tested by the scripts: walking up to a wall (glare), a flashlight on a gun, low battery, fog and rain.
