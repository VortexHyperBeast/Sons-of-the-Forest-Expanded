# Test round 5: rescue, guns, Virginia

Core 0.5.0, console 0.7.0. `console X` means `powershell -ExecutionPolicy Bypass -File .\console.ps1 X` in the unzipped `ExpandedTest.zip`, `ally X` the same with `ally.ps1`. New world only, private, only the two test accounts. Console commands only, no clicking. Only what is still open is tested.

There is one turn between the PCs: **A** (both in the game). A step fails: the script goes on by itself, and `SKIP` lines belong to the FAIL above them. Only if old saves changed (`ally check`): stop at once.

## Host
1. Game closed, unzip into a new folder, `console install`, `ally check`: PASS. Then `console host` (the guest runs `console guest`). `console report` shows `PASS loaded: ... 0.5.0` and no line `stay as in the game` or `stays as in the game`. Tell the guest: **A**.
2. `console run round5-host.txt` (needs nobody).
3. Close the game, `ally check`, `console report`.

## Guest
1. Game closed, unzip into a new folder, `console install`, `console guest`.
2. On **A**, at the same time as the host: `console run round5-guest.txt` (needs nobody). One small screenshot of a cannibal on the ground after a leg shot, if it is easy.
3. Close the game, `ally check`, `console report`.

## What it means
Part 1, rescue. The game never holds these two with walls, so the console takes their steps away while they want to walk. They run on the spot as against a rock until something puts them elsewhere.
- `rescued kelvin nudge`, `hop`, `teleport`: PASS only when the core freed them and that was the last step it needed.
- `got out before any rescue`: the game itself was faster. After `map` that is no bug, for the others copy the line.
- `0 steps taken away`: the game moves them in another way than expected. The `put back` number shows whether they were held in spite of that.
- `core rescue quiet`: PASS (nobody is rescued without a reason).

Part 2, guns:
- `core guns fell`: he was brought to the ground by a leg shot. The answer says by which way of the game, after how long, and when he was up again.
- `until 80 guns fallen`: three ways (`Slip`, `Blast`, `BlastDirect`) are tried on one enemy, one after the other. PASS if at least one works. One that says `no` is a finding, not a bug. Big ones may only stagger: copy the lines `by Blast`, they say how low the head went.
- `shoot pistol leg lives`: one leg shot never kills somebody healthy, also in a tree.
- `shoot pistol plate lives`, then `body 1-2`: armour costs one shot more. The `guns: shot at` line must say `armour True`.
- `too late, the host is already at ...`: the guest was slower than the host's wait.

Part 3, Virginia. Fighting, guarding, going down, being helped and getting up alone work. Open are her aim and what a fall looks like.
- `core virginia aims`: PASS when at 8 of 10 shots her body (within 25 degrees) and her gun (within 35) pointed at the enemy. On a FAIL copy all `virginia: off the target` lines: they say whether it is her body, her arms, or the way of measuring.
- `core virginia lies`, on both PCs: how high her head is above the ground. PASS below 0.8 m.
- `until 20 virginia up`: within 20 s of help.
- `core cost`: about 1.5 to 2.6 ms in "shows a message" is the text on the screen itself, once per message.

All parts: `core cost` fails when a feature's own part of a frame is over 1 ms: a finding, copy the line.

## Report, one per PC
- The lines that are FAIL (not the SKIP ones), and in one sentence how a fall after a leg shot looks: natural, or does he snap or slide?
- One small still picture of Virginia while she shoots, if it is easy: does she hold the gun at the enemy?
- `core.log` and `console.log` as files.
