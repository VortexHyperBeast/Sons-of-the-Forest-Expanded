# Test round 2: stuck rescue and the core's fixes

Core 0.2.0, console 0.4.0. `console X` means `powershell -ExecutionPolicy Bypass -File .\console.ps1 X` in the unzipped `ExpandedTest.zip`, `ally X` the same with `ally.ps1`. New world only, private, only the two test accounts, cutscenes are skipped by themselves. This replaces the "Retest of 0.1.1" in `TEST-CORE.md`.

There are only two turns between the PCs: **A** (both in the game) and **B** (refusal). A step fails: note the FAIL line and go on, unless old saves changed (`ally check`), then stop at once.

## Host
1. Game closed, unzip into a new folder, `console install`. `ally check`: PASS. `console guest` runs on the other PC, then `console host`. Right after PASS: `console do "god on"`. `console report` shows `PASS loaded: ... 0.2.0`. Tell the guest: **A**.
2. `console run round2-host.txt` (about 30 minutes, needs nobody). Look once while Kelvin is in the pen: one small screenshot of the walls around him.
   - `rescued kelvin` after `pen` and `map`, `rescued virginia` after `map`: PASS.
   - `core rescue quiet kelvin`: PASS (nobody is rescued without a reason).
   - `stuck kelvin water` and `stuck virginia pen`: a FAIL with `left the ... before any rescue`, `no rescue` or `no deep water` is no bug, copy the line.
   - Village part: `logcheck` with fear and anger, `kill 1, ... later` lines with numbers other than -1, `cost` with longest under 1 ms.
3. Turn **B**: when the guest is ready, `console do invite`.
4. Close the game, `ally check`, `console report`.

## Guest
1. Game closed, unzip into a new folder, `console install`, start the game. **Clicks:** `console do "clicks on"`. With the mouse: MULTIPLAYER, back, MODS, the X of that window; twice. `console do "clicks report"`, then `clicks off`.
2. `console guest`. Right after PASS: `console do "god on"`. Wait for the host's **A**, then `console run round2-guest.txt` (about 18 minutes, needs nobody): `cost` and `logcheck` at the end PASS. A `where kelvin` may FAIL now and then with `no body`.
3. When the host is done with step 2: `console do title`, `console do "core version 0.0.1"`, tell the host **B**, `console guest`. Expected: only our box "Could not join" with both versions stays, the game's "kicked" box goes away by itself, the menu works after closing ours. One small screenshot.
4. Close the game, `ally check`, `console report`.

## Report, one per PC
- PASS or FAIL per command that is not PASS, with its line.
- Host, from `UserData\ExpandedCore\core.log`: all lines with `rescue:`, `kill`, `anger` and `time per frame`.
- Guest: the `where kelvin` lines with their times (from `UserData\ExpandedTestConsole\console.log`), to compare with the host's `rescue:` lines, the `click N:` lines, and `scene` and `freeze` lines of `core.log`.
