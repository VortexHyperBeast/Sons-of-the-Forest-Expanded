# Test: the lasting torch

Rules as in `TEST-ROUND7.md`: new world only, private, only the two test accounts, console commands only. Only if old saves changed (`ally check`): stop at once.

## Solo, one PC
1. Game closed, unzip into a new folder, `console install`, `ally check`: PASS.
2. `console host alone`: PASS.
3. `console run torch-solo.txt` (about 12 minutes). Where it says "take a picture now", take one background picture (three in all).
4. If it is possible without clicks: save this test world and load that same one again as in step 9 of `TEST-CORE.md`, then `console run torch-reload.txt`. Never another world. Otherwise report it as not done.

## Co-op, both PCs (after solo works)
Both in the game (`console host`, `console guest`), then at the same time: host `console run torch-host.txt`, guest `console run torch-guest.txt` (about 7 minutes). One picture on each PC.

At the end on each PC: close the game, `ally check`, `console report`.

## What it means
- `torch ...`, `core torch held`: the burning torch is in the left hand, the lighter is not drawn, the right hand is free. The line says how far the flame leans: more than about 45 degrees from upright standing still is wrong. A FAIL "the fist was not found": copy the line `torch: fingers not found` of `core.log`.
- Pictures: the handle goes through the closed left hand, the flame is above it, no lighter is seen. If it sits wrong, try `core torch pose X Y Z RX RY RZ` (metres and degrees, starts at 0 0 0 0 0 0) until it is right, and report the numbers.
- `core torch owned 1`: the torch was neither lost nor doubled.
- `torch lighter`: gives the lighter if the test world has none (its crash was skipped); every way of taking the torch out does it by itself.
- `torch swim`: out in the water, burning again by itself on land, and the hands are free.
- `torch dip`: the same, but out of the water at once: that left the player busy for ever in test-run352. The core frees them after 12 s, or 30 s if nothing waits for a hand; `core.log` then says `hands: stuck, set free` and what was wrong. Copy these lines.
- `torch hang`: makes the hands hang on purpose, the core must free them within 20 s.
- `torch build wall`: the wall torch stands in the air without a wall. If the game takes it away for that, the FAIL line says what is there instead.
- `placed fell`: with the mod's setting off the fuel goes down as in the game. If this FAILS, `placed kept` proves nothing.
- `placed forever`, `placed kept`: with it on, the fuel stays full.
- `placed walls`: wall torches shine; the game has no fuel for them, the mod does not touch them.
- `torch others`: this PC draws the other player's torch and its light.
- `core cost`: the lines "torch" and "placed torches".

Report: FAIL lines, all `core torch status` lines, the lines `torch` and `placed torches` of `core.log`, the pictures, `core.log` and `console.log`.

Not tested by the scripts: rain, going down, leaving and joining again with the torch in hand, reloading a gun while holding it, lighting a campfire with it.
