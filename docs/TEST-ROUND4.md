# Test round 4: Virginia fights, goes down and guards

Core 0.4.0, console 0.6.0. `console X` means `powershell -ExecutionPolicy Bypass -File .\console.ps1 X` in the unzipped `ExpandedTest.zip`, `ally X` the same with `ally.ps1`. New world only, private, only the two test accounts. This build holds everything of round 3 too: both rounds can be done in one game, round 3 first.

There is one turn between the PCs: **A** (both in the game). A step fails: go on, unless old saves changed (`ally check`), then stop at once.

## Host
1. Game closed, unzip into a new folder, `console install`, `ally check`: PASS. Then `console host` (the guest runs `console guest`). `console report` shows `PASS loaded: ... 0.4.0` and no line `stay as in the game` or `stays as in the game`. Tell the guest: **A**.
2. `console run round4-host.txt` (about 20 minutes, needs nobody). Two small screenshots: Virginia while she shoots (part 1), and Virginia next to the player on the ground (part 3).
3. Close the game, `ally check`, `console report`.

## Guest
1. Game closed, unzip into a new folder, `console install`, `console guest`.
2. On **A**, at the same time as the host: `console run round4-guest.txt` (needs nobody). One small screenshot of Virginia on the ground, when the script says `goto virginia`.
3. Close the game, `ally check`, `console report`.

## What it means
- `core virginia groups`: a FAIL means the names of her actions differ. She then fires without them. Copy the `virginia group: Combat` lines from `core.log`.
- `until ... virginia kills N`: she shot them, not the player. If it fails: `core virginia last` and `status` say why (no free line, no gun, walking).
- `core virginia quiet`: no shot while nothing attacks. If an enemy came by itself, it is no bug.
- `virginia knock`, then `down`: she must lie in state `Dying`, never `Dead`.
- `up` after `help`: up within 20 s. After `help1` the guest helped. The third time she gets up alone after 3 minutes.
- `virginia guards`: she stands within a few metres of the player on the ground. `guarded`: she was there until that player was helped up.
- `core virginia guards` right after the fight may FAIL while she moves to the other side. The `until` line before it counts.
- `core cost` fails when a feature's own part of a frame is over 1 ms: a finding, copy the line.

## Report, one per PC
- PASS or FAIL per command that is not PASS, with its line.
- Host, from `UserData\ExpandedCore\core.log`: all lines with `virginia`, `guns:` lines with `by Virginia`, `time per frame` (with the lines under it), all `long frame` lines.
- Host, in one line each: the answers of `core virginia last` and `core virginia status`.
- In one sentence each: does she raise the gun and look like she aims, or do bullets come from a gun that points elsewhere? Does she lie down and stand up properly, on both PCs? Did the guest see the messages about Virginia at the top of the screen?
