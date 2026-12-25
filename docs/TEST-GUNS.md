# Test of the guns, second time

`console X` means `powershell -ExecutionPolicy Bypass -File .\console.ps1 X` in the unzipped `ExpandedTest.zip`. New world only, private, only the two test accounts. Both PCs in the game, then at the same time:

- Host: `console run guns-host.txt` (about 10 minutes)
- Guest: `console run guns-guest.txt` (about 4 minutes)

Nobody has to do anything meanwhile. `SKIP` lines are not failures: the line above them failed. One small screenshot on the guest of a cannibal on the ground after a leg shot, if it is easy.

## What it means
- `core guns fell`: he was brought to the ground by a leg shot. The answer says by which way of the game, after how long, and when he was up again.
- `until 80 guns fallen`: four ways are tried on one enemy, one after the other. PASS if at least one works. One that says `no` is a finding, not a bug.
- `shoot pistol leg lives`: one leg shot never kills somebody healthy, also in a tree.
- `shoot pistol plate lives`, then `body 1-2`: armour costs one shot more. The `guns: shot at` line must say `armour True`.
- `too late, the host is already at ...`: the guest was slower than the host's wait. Go on.

## Report, one per PC
- The lines that are FAIL or SKIP.
- From `UserData\ExpandedCore\core.log`: all lines with `guns:`, and `time per frame` with the lines under it.
- In one sentence: how does the fall after a leg shot look, on each PC? Natural, or does he snap or slide?
