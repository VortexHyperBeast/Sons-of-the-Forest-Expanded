# Test round 3: guns and headshots

Core 0.3.0, console 0.5.0. `console X` means `powershell -ExecutionPolicy Bypass -File .\console.ps1 X` in the unzipped `ExpandedTest.zip`, `ally X` the same with `ally.ps1`. New world only, private, only the two test accounts. The scripts give the guns, aim and fire by themselves; the bullets and hits are the game's own.

There is one turn between the PCs: **A** (both in the game). A step fails: go on, unless old saves changed (`ally check`), then stop at once.

## Host
1. Game closed, unzip into a new folder, `console install`, `ally check`: PASS. Then `console host` (the guest runs `console guest`). `console report` shows `PASS loaded: ... 0.3.0` and no line `guns: stay as in the game`. Tell the guest: **A**.
2. `console run guns-host.txt` (about 15 minutes, needs nobody). The guest shoots first, then this PC. One small screenshot while a `shoot` command runs.
3. Close the game, `ally check`, `console report`.

## Guest
1. Game closed, unzip into a new folder, `console install`, `console guest`.
2. On **A**: `console run guns-guest.txt` (about 6 minutes, needs nobody).
3. Close the game, `ally check`, `console report`.

## What it means
- Every `shoot` line says how many shots may be needed. `helmet` and `head` with `1`: dead after one shot is the rule that must hold.
- `core guns parts`: FAIL `no head` means the names of the body parts differ. Copy the whole line.
- `armour`: a FAIL `can wear no armour` or `no helmet` is no bug of the guns, copy the line; the `helmet` and `plate` lines after it fail too.
- `spawn heavy`, `malefat`, `baby`, `fingers`: a FAIL `no character` means another name, copy the line.
- `shoot pistol body any` with the guns off has no right result, it shows the game's own damage.

## Report, one per PC
- PASS or FAIL per command that is not PASS, with its line.
- From `UserData\ExpandedCore\core.log`: all lines with `guns:` and `time per frame`.
- From `UserData\ExpandedTestConsole\console.log`: the lines with `after` ... `shot(s)`, and the first line of each gun with `damage` and `pellets`.
- In one sentence: did a leg shot make him fall (`lying True`)?
