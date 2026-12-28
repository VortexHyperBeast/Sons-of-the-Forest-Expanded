# Test: markings on the GPS map

First **solo** on one PC, and only when that works **co-op** on both. `console X` means `powershell -ExecutionPolicy Bypass -File .\console.ps1 X` in the unzipped `ExpandedTest.zip`, `ally X` the same with `ally.ps1`. New world only, private, only the two test accounts. Console commands only, no clicking. `SKIP` lines belong to the FAIL above them. Only if old saves changed (`ally check`): stop at once.

## Solo, one PC
1. Game closed, unzip into a new folder, `console install`, `ally check`: PASS.
2. `console host alone`: PASS. `console report` shows `PASS loaded: ... 0.8.0`.
3. `console run map-solo.txt` (needs nobody, about 5 minutes). Take four small pictures while it waits 10 to 15 seconds: the big map in part 1, the GPS in the hand in part 2, the big map at the end of part 3 (after `map screen`), and the full map in part 5.
4. Save this test world with the console or the game's own way, back to the main menu, load **this same new test world**, then `console hold GPS Tracker`, `console core map count 2`, `console core map has After loading`. If saving needs a click, leave this step out and say so.
5. Close the game, `ally check`, `console report`.

## Co-op, both PCs (after the solo part)
1. Both: game closed, unzip into a new folder, `console install`, `ally check`: PASS.
2. Host `console host`, guest `console guest`.
3. Both in the game, at the same time: host `console run map-host.txt`, guest `console run map-guest.txt` (about 5 minutes). One picture of the big map on each PC while it waits.
4. Late joiner: the guest goes to the main menu and joins again, then `console core map has Late`.
5. Both: close the game, `ally check`, `console report`.

## What it means
- `map device N`: every marking is drawn on the GPS in the hand, at least N of them near enough to be seen.
- `map open`, `map screen`: the picture of the island was found, and all markings are drawn on the big map. On a FAIL copy the `map` lines of `core.log`.
- `map dump` writes how the GPS is built, into `core.log`. Always send that log after the first run.
- Part 3 goes through the same code as a player's mouse and gamepad, only the hands are pretended.
- `map garbage`: nonsense that a broken guest could send changes nothing. `map flood` stops at 200 markings.
- `core cost`: with a full map, and then with the big map closed.

## What to look at on the pictures
- Is the picture of the island there, the right way up, and does the white arrow stand where the player is? Do the game's own pins lie at the right places?
- GPS in the hand: do the house and the texts stand upright and inside the screen, not too big or too small?
- Is anything cut off, too dark or on top of each other?

Not tested here: a real mouse, a real gamepad, holding the zoom button, and typing on a real keyboard. Somebody has to do these by hand once.
