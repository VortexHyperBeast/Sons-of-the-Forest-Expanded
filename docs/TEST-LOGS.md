# Test: carry four logs

Rules as in `TEST-ROUND7.md`: new world only, private, only the two test accounts, console commands only. Only if old saves changed (`ally check`): stop at once.

## Solo, one PC
1. Game closed, unzip into a new folder, `console install`, `ally check`: PASS.
2. `console host alone`: PASS.
3. `console run logs-solo.txt` (about 6 minutes, needs nobody).
4. The script takes the pictures itself: `logs-four`, `logs-three`, `logs-two` with the player's eyes, `-front`, `-right`, `-back` from outside. Only for them it switches the drawing of the third and fourth log on.

## Co-op, both PCs (after solo works)
Both in the game (`console host`, `console guest`), then at the same time: host `console run logs-host.txt`, guest `console run logs-guest.txt` (about 5 minutes). The host's script takes the pictures of the guest with four logs (`logs-guest-front`, `logs-guest-right`).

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

- `core logs fit` (`fit partner`): the logs touch each other, and head, right hand and arm are not in ours; it prints the metres.

Pictures: the third log lies on the two of the game, the fourth beside it on the outer side, above the right hand, which stays visible. Do they lie neatly together, does one float or stick into the head or hand, and how much more of the view at the top right does the third hide than in `logs-two`? If it looks right, four can be drawn by default (`show_four_logs` in `Settings.cs`). A black or too bright picture from outside is a fault of the test's camera (`SideView.cs`).

Not tested here: a real save and reload with four logs, dying, the log sled, leaving a game with logs in hand and coming back, picking up with the real button, free building with four logs in hand (place one fence rail and one floor log by hand and count with `core logs status`: each may cost only one log; players of another mod lost all logs at a fence).

Report: the FAIL lines, both lines `core logs status`, all lines `logs:` of `core.log`, the pictures, and `core.log` and `console.log` as files.
