# Test round 3: rescue of Kelvin and Virginia, guns and headshots

Core 0.3.2, console 0.5.2. `console X` means `powershell -ExecutionPolicy Bypass -File .\console.ps1 X` in the unzipped `ExpandedTest.zip`, `ally X` the same with `ally.ps1`. New world only, private, only the two test accounts. The scripts do everything by themselves: they hold Kelvin and Virginia, give the guns, aim and fire; the bullets and hits are the game's own.

There is one turn between the PCs: **A** (both in the game). A step fails: go on, unless old saves changed (`ally check`), then stop at once.

## Host
1. Game closed, unzip into a new folder, `console install`, `ally check`: PASS. Then `console host` (the guest runs `console guest`). `console report` shows `PASS loaded: ... 0.3.2` and no line `guns: stay as in the game`. Tell the guest: **A**.
2. `console run round3-host.txt` (35 minutes, up to 55 if rescues fail; needs nobody). Two small screenshots: Kelvin in the pen (first 2 minutes), and one while a `shoot` command runs.
3. Close the game, `ally check`, `console report`.

## Guest
1. Game closed, unzip into a new folder, `console install`, `console guest`. It should get into the world by itself. Did it wait in the lobby after the host had started? Note how long.
2. On **A**, at the same time as the host: `console run round3-guest.txt` (needs nobody). It watches first, then waits for the host's signal and shoots.
3. Box, in the main menu (`console do title`): `console do "core box"`, `console do menu`: the line names `Test box` and its buttons. `console do "press cancel"`, `console do menu`: no `Box on top` any more, and the main menu reacts. `core box` again, close it with A on a (virtual) gamepad, once more with B: it closes and nothing behind it is pressed.
4. Close the game, `ally check`, `console report`.

## What it means
Part 1, rescue:
- `follow kelvin`: PASS and the line `Kelvin follows`. If this fails, the Kelvin lines after it prove nothing.
- `rescued kelvin` after `pen` and `map`, `rescued virginia` after `map` and `pen`: PASS.
- `core rescue quiet kelvin`: PASS (nobody is rescued without a reason).
- A FAIL with `left the ... before any rescue`, `no deep water`, or `no rescue` after `water`: no bug, copy the line.
- Guest: a `where kelvin` may FAIL now and then with `no body`.
- `core cost` fails when a feature's own part of a frame is over 1 ms: a finding, copy the line. The game's and Windows' stalls are named apart and do not count.

Part 2, guns:
- Every `shoot` line says how many shots may be needed. `helmet` and `head` with `1`: dead after one shot is the rule that must hold.
- `core guns parts`: FAIL `no head` means the names of the body parts differ. Copy the whole line.
- `armour`: a FAIL `can wear no armour` or `no helmet` is no bug of the guns, copy the line; the `helmet` and `plate` lines after it fail too.
- `spawn heavy`, `malefat`, `baby`, `fingers`: a FAIL `no character` means another name, copy the line.
- `shoot pistol body any` with the guns off has no right result, it shows the game's own damage.

## Report, one per PC
- PASS or FAIL per command that is not PASS, with its line.
- From `UserData\ExpandedCore\core.log`: all lines with `rescue:`, `guns:` and `time per frame` (with the lines under it), and all `long frame` and `getting ready` lines.
- From `UserData\ExpandedTestConsole\console.log`: host the lines with `layers:`, `pen on layer` and `is out of`, guest the `where kelvin` lines; both the lines with `after` ... `shot(s)`, and the first line of each gun with `damage` and `pellets`.
- In one sentence: did a leg shot make the enemy fall (`lying True`)?
