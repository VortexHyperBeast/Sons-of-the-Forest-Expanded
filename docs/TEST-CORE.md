# Core test: two PCs

For Expanded Core and its character log. `console X` means `powershell -ExecutionPolicy Bypass -File .\console.ps1 X` in the unzipped `ExpandedTest.zip`, `ally X` the same with `ally.ps1`. Rules of `TEST-PROOF.md` hold: new worlds only, private, nobody but the two test accounts, skip every cutscene.

Start `console guest` first, then `console host`. The console goes through all menu pages and skips the intro by itself on both PCs: press nothing, unless it ends with FAIL. If the intro is not skipped, note the `cutscene ...` lines, finish it by hand and go on. `console do skip` tries it again.

A step fails: note the FAIL line and go on, unless old saves changed (`ally check`), then stop at once.

## Set up, both PCs
1. Game closed. Unzip the new `ExpandedTest.zip` into a new folder. Mods still installed: `console install` (the partner stays noted). Removed: `ally install` (if it asks for a backup first: `ally backup`), then `console partner <Steam ID of the other test account>`.
2. Start the game. `console report` shows `PASS loaded: Sons of the Forest Expanded 0.1.1` and no new FAIL (older results may still be listed). The main menu > MODS lists "Sons of the Forest Expanded" with its settings.
3. **Clicks:** `console do "clicks on"`. Click with the mouse, once each, slowly: MULTIPLAYER, back, SETTINGS, back, MULTIPLAYER, HOST, back, back. Touch a gamepad stick, then click MULTIPLAYER once more. `console do "clicks report"`, then `clicks off`. Report the `click N:` lines where `NO BUTTON GOT IT`. Only if there are any: close the game, move the three `Expanded*.dll` out of the game's `Mods` folder, start it, click the same buttons, note whether a single click works now, close it and move them back.

## Host
4. `console host` (wait for PASS), then `console run core-host-1.txt`, then `console run console-check.txt` (the console's own fixes: 09:30, "modern axe", cannibals, goto partner). A FAIL of `spawn` says why: copy the whole line. Tell the guest when both are done.
5. Copy a village from the `families:` lines in `core.log` with 4 or more living and `console do "goto X Y Z"` with its numbers. Then `console run core-host-2.txt`. The game stays open for 15 more minutes for the last `kill` lines: go on with 6.
6. **Late guest:** the guest has gone to the menu. `console do "core note second-note"`, `console do invite`. Expected: PASS.
7. **Refusals:** three rounds with the guest, each time `console do invite` when the guest is ready (it says PASS as soon as the guest is connected, also when it is refused right after).
   - a) Expected in core.log: `has version 0.0.1, this is 0.1.1: refused`.
   - b) First `console do "core allow on"`. Expected: `is not on the list of allowed players and was refused`. Then `console do "core allow off"`.
   - c) Expected: `has the same version 0.1.1`.
8. **Refused world:** the guest leaves. `ally command save`, wait 5 s, `console do "core block"`. Expected: `PASS nothing was saved over`, then the main menu with the box "World not loaded".
9. **Save and reload:** load that same test world the normal way (the newest one, name ExpandedProofTest). Expected in core.log: `backup: ... made before loading`, `mod data is back`. At once `console do "god on"`: cannibals at the village knock a lone player out within seconds. Then `ally command save`, wait 5 s, `console do "core expect second-note"` and `console do "core format"`: PASS.
10. **Load menu:** close the game, rename `UserData\ExpandedProof\testworlds.txt` to `off.txt`, start the game again and click the same world in the load menu. Expected: the box "World not loaded", the menu stays, no world loads. If a world does load, it must go back to the main menu by itself within a minute: note it. Close the game and rename the file back.
11. Close the game, `ally check` (PASS), `console report`.

## Guest
4. `console guest` (wait for PASS), then at once `console do "god on"`, because cannibals are spawned. When the host has finished both step files: `console do "core ready"`, `console do "core expect first-note"`, `console do "core logcheck"`, `console do "core cost"`: PASS each.
5. Stay in the game while the host is in the village. `console do "goto partner"`, then `console do "core logcheck"`.
6. `console do title`. When the host has set the second note: `console guest`, `console do "god on"`, then `console do "core expect second-note"`: PASS.
7. **Refusals:** first `console do title`. Before each round tell the host, then `console guest`.
   - a) First `console do "core version 0.0.1"`. Expected: `FAIL ... refused: The host has version 0.1.1 ..., you have 0.0.1`, then the main menu with the box "Could not join". Then `console do "core version 0.1.1"`.
   - b) Expected: `FAIL ... refused: This host only lets listed players join.` and the box again.
   - c) Expected: PASS.
8. `console do title`. Press F8 once (or MODS > Sons of the Forest Expanded > Save a bug report): a file in `UserData\ExpandedCore\reports`, without names or Steam IDs in it.
9. Close the game, `ally check` (PASS), `console report`.

## Retest of 0.1.1 (instead of the steps above)
Both: `console install`, start, `PASS loaded: ... 0.1.1`.
1. **Clicks, main menu:** `console do "clicks on"`. With the mouse: MULTIPLAYER, back, MODS, the X of that window; twice. `console do "clicks report"`, copy the `click N:` lines.
2. Guest `console guest`, host `console host`. Guest: `console do "god on"`.
3. Host: `console do "god on"`, `core log on`, `core families`, then `goto` a village with 4 or more living, as in step 5 above.
4. Host: `console run core-retest.txt` (about 10 minutes, it changes the day to 1, 5 and 6). Expected: PASS, `logcheck` with fear and anger, `kill 1, ... later` lines with numbers other than -1, `cost` with longest under 1 ms. A longer one: copy the whole `time per frame` lines, they now say what took long.
5. Guest, after 1 minute near the host (`goto partner`): `core costreset`, `wait 60`, `core cost`, `core logcheck`: PASS.
6. Guest: `title`, `core version 0.0.1`, `console guest`; host `invite`. Expected: only our box "Could not join" with the versions stays on the guest's screen, the game's "kicked" box is gone by itself, and the menu works after closing ours. One small screenshot.
7. Guest `core.log`: copy the `scene` and `freeze` lines.

## Report
One report per PC: PASS or FAIL per step, the lines of `core.log` with `families`, `anger`, `kill` and `time per frame`, and the click lines. Files wanted from both PCs: `UserData\ExpandedCore\characters\*.csv` and `stats.txt`.
