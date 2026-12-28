# Test: carry four logs

Rules as in `TEST-ROUND7.md`: new world only, private, only the two test accounts, console commands only. Only if old saves changed (`ally check`): stop at once.

## Solo, one PC
1. Game closed, unzip into a new folder, `console install`, `ally check`: PASS.
2. `console host alone`: PASS.
3. `console run logs-solo.txt` (about 6 minutes, needs nobody).
4. The script ends with four logs on the shoulder, all drawn. Take one screenshot, then `console do "core logs show off"` and a second one.

## Co-op, both PCs (after solo works)
Both in the game (`console host`, `console guest`), then at the same time: host `console run logs-host.txt`, guest `console run logs-guest.txt` (about 5 minutes). When the script says `core logs show on` on the host, the guest stands there with four logs: one screenshot on the host's PC.

At the end on each PC: close the game, `ally check`, `console report`.

## What it means
- `core logs carried 4`: the game itself counts four. `room 4`: there is place for four.
- `logs same`, `logs dropall`, `logs knock`, `logs swim`: no log was lost and none was doubled. A FAIL here is the most important finding: copy the line.
- `logs refuse`: a fifth log (or a third when it is switched off) stays on the ground.
- `core logs saved`: the game's own functions for saving and loading keep all four, also when there was only room for two at first.
- `core logs carried 4` right after `core logs off`: whoever carries four keeps them.
- `core logs partner 4`: the number arrives over the network. If it says another number, the game's network has no room for a 4: copy the line.
- `logs holder`, `logs plan` only set up the test. A FAIL there is a fault of the test and lists the blueprints: copy it.
- `core logs status`: `most` is how many logs the game allows of the item. The line `logs: the game's two are ... apart` in `core.log` says where the new ones lie.

Pictures: do the four logs lie neatly together, do they float or stick into the head, and how much of the view do they hide? If it looks right, four can be drawn by default.

Not tested here: a real save and reload with four logs, dying, the log sled, leaving a game with logs in hand and coming back, picking up with the real button, free building with four logs in hand (place one fence rail and one floor log by hand and count with `core logs status`: each may cost only one log; players of another mod lost all logs at a fence).

Report: the FAIL lines, both lines `core logs status`, all lines `logs:` of `core.log`, the pictures, and `core.log` and `console.log` as files.
