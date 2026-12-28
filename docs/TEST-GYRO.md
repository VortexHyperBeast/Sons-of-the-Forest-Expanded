# Test: gyrocopter

First **solo** on one PC, and only when that works **co-op** on both. `console X` means `powershell -ExecutionPolicy Bypass -File .\console.ps1 X` in the unzipped `ExpandedTest.zip`, `ally X` the same with `ally.ps1`. New world only, private, only the two test accounts. `SKIP` lines belong to the FAIL above them. Only if old saves changed (`ally check`): stop at once.

## Solo, one PC
1. Game closed, unzip into a new folder, `console install`, `ally check`: PASS.
2. `console host alone`: PASS. `console report` shows `PASS loaded: ...`.
3. `console run gyro-solo.txt` (about 7 minutes). If `gyro place` fails, `console goto apart` and run it again. Small pictures while it waits: the outline and the half built site (part 2), the player on the passenger's seat and on the pilot's (part 3), the flight (part 4).
4. Blueprint at its real place: `console goto -1193 67 141`, walk or `goto` into the Entertainment bunker towards the chainsaw, `console core gyro chainsaw`. Send that line and one picture. Do this in a world where the blueprint was not placed by a test yet.
5. Save this test world, back to the main menu, load **this same test world**: `console core gyro status` shows the same blueprint and gyrocopters.
6. Close the game, `ally check`, `console report`.

## Co-op, both PCs (after the solo part)
1. Both: `console install`, `ally check`: PASS. Host `console host`, guest `console guest`.
2. At the same time: host `console run gyro-host.txt`, guest `console run gyro-guest.txt`. One picture on each PC while the other one flies.
3. The guest leaves to the main menu in the middle of a flight: the gyrocopter glides down on the host, `core gyro taken none`. Then the guest joins again and sees it at the same place.
4. Both: close the game, `ally check`, `console report`.

## By hand, needs somebody at the PC
- Open the building book: the last page is the gyrocopter with its picture and name, clicking it shows the outline, and it can be turned, placed and cancelled. Close the book on that page and open it again.
- Take the blueprint, add materials, get on, off and take it down with the shown buttons, on the keyboard and on the gamepad.
- Take off from a beach and from the water with a run-up, fly, land.

## What to look at on the pictures
- Does the player sit in the seat, not above, below or beside it? If not: `console core gyro feet 0 -0.5 0.1` moves the player (right, up, ahead, from the middle of the seat). Try numbers and send the ones that fit.
- Do the hands and the view go through the parts? Is the colour of the materials right, not pink or black?
- Is the text at the bottom readable, and does it cover something of the game?
