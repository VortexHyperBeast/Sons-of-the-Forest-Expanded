# Proof test: two PCs

One PC is the host, the other the guest. About 45 minutes. The mods and scripts are in `ExpandedTest.zip`.

**Rules**
- Never pick an existing save. Only "new game", and later only the world this test made.
- Friends only, 2 players at most, a password if the menu offers one. Both Steam accounts Invisible.
- Steam asks "already playing on another computer": Cancel. Steam Cloud conflict: choose nothing, stop.
- Battery 20% or below on one PC: pause, go on at 70%.
- A step fails: note it, run `report`, go to step 14 (undo). Step 12 says CHANGED: stop at once and keep everything as it is.
- One report at the end: PASS or FAIL per step, plus the output of `report` from both PCs. No Steam IDs in it.

All commands run in PowerShell in the unzipped folder, written here as `ally X`:
`powershell -ExecutionPolicy Bypass -File .\ally.ps1 X`
If the game is not in `C:\Program Files (x86)\Steam\steamapps\common\Sons Of The Forest`, add `-Game "<folder>"` every time.

| # | Where | Do | Expected |
|---|---|---|---|
| 1 | both | Game closed. Steam > Sons of the Forest > Properties: Cloud is off. Unzip `ExpandedTest.zip` to `Documents\ExpandedTest` | Cloud is off |
| 2 | both | `ally backup` | `PASS backup: N save files copied and verified` |
| 3 | both | `ally install` (downloads RedLoader 0.8.6 from its official GitHub page) | `PASS install` |
| 4 | both | Start the game from Steam. The first start takes several minutes, with a console window | Main menu, and `ally report` shows `PASS loaded` |
| 5 | host | `ally allow none`. Multiplayer > Host > **new game** (not the world from the earlier unmodded test) | In the world; `report` shows `allowlist read, 0 account(s)` |
| 6 | guest | Join the host's game | Thrown out with a message; host `report`: `is not on the allowlist and was refused` |
| 7 | host | `ally allow <Steam ID of the guest>` (name of the folder in `Saves` on the guest PC). Keep the game running | `allowlist read, 1 account(s)` within a second |
| 8 | guest | Join again, wait 1 minute in the world | Host: `is on the allowlist and may join`. Both: `first message ... arrived` and `messages ...: 20 of 20 confirmed` |
| 9 | host | Save the normal way at a shelter. Not possible within 5 minutes: `ally command save`, and say so in the report | `save: Multiplayer/<number> written` |
| 10 | both | Quit to the main menu, close the game, start it again | `PASS loaded` a second time |
| 11 | host, guest | Host: Multiplayer > load **only** the world with that number (the newest one). Guest joins | Host: `mod data came back` and `the player is back at the saved place`. Both: messages 20 of 20 again |
| 12 | both | Close the game. `ally check` | `PASS check: all N old save files are unchanged` |
| 13 | host | Lock test with our own world: `Rename-Item "<game folder>\UserData\ExpandedProof\testworlds.txt" off.txt`, start the game, load the same test world again, then close the game | `lock: load BLOCKED for Multiplayer/<number>`. A box says "World not loaded" and the load menu stays open |
| 14 | both | Game closed: `ally report`, then `ally remove`, then `ally check`. Start the game once | `PASS remove`, `PASS check`, main menu without the console window |

Undo at any time: close the game, `ally remove`. It moves RedLoader and the mod to `%USERPROFILE%\ExpandedProofTest`. The copy of the saves stays there too.
