# Test: sprung traps are reset while the players sleep

Rules as in `TEST-ROUND7.md`: new world only, private, only the two test accounts, console commands only. Only if old saves changed (`ally check`): stop at once.

## Solo, one PC
1. Game closed, unzip into a new folder, `console install`, `ally check`: PASS.
2. `console host alone`: PASS.
3. `console run traps-solo.txt` (about 15 minutes, needs nobody). It sleeps eight times; the short sleeping scene belongs to it.

## Co-op, both PCs (after solo works)
Both in the game (`console host`, `console guest`), then at the same time: host `console run traps-host.txt`, guest `console run traps-guest.txt` (about 5 minutes).

At the end on each PC: close the game, `ally check`, `console report`.

## What it means
- `trap place`, `trap trigger`, `trap catch`, `trap take`, `trap lure`, `trap stand`, `trap away`, `sleep` only set up the test. A FAIL there is a fault of the test: copy the line. A kind of trap that cannot be placed only takes its own lines with it.
- `sleep`: "enemies broke it off" can happen by chance, because the game's own checks run. Then the lines below it are skipped; run that part again.
- `core traps slept 1`: the end of the night was noticed. On a FAIL the rest means nothing.
- Part 2: every sprung trap is set, the one reset by hand before the night was not touched, and the caught animal is still in its trap.
- `core traps quiet`: no trap went off within 5 seconds after it was reset. On a FAIL `core.log` says who was in it.
- Part 3: the trap whose animal was taken is set after the next night.
- Part 4: nobody gets hit by the reset: while the player is in the trap it waits (up to 2 minutes), then it is set.
- Part 5: a trap that waits and is reset by hand meanwhile is none of our business any more, even if it goes off again.
- Part 6: a real cannibal and what is left of him. Nothing to pass: copy `core traps list` and `core traps status`. "InTheWay" means the game would let the trap go off again because of the body, so it is left alone.
- Part 7: too far away and switched off, nothing is reset.
- Co-op: the guest's reset by hand reaches the host, and after the night the guest sees the same traps set.

Not tested here: a real save and reload, lying down in a real bed or tent, two players sleeping far apart, a trap that somebody resets in the very moment of waking up.

Report: the FAIL lines, all lines `traps:` of `core.log`, and `core.log` and `console.log` as files.
