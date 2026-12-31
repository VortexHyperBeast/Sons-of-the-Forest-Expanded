# Combined solo round: every feature, one PC

Console commands only. The script starts the game, opens private new worlds (never an old save), runs every part, and goes on by itself after a crash. Nobody has to watch. Times, all estimated from round 9: `round short` about 1 hour, all of it a bit under 3 hours (before: about 3 and a half). `console X` = `powershell -ExecutionPolicy Bypass -File console.ps1 X`, `ally X` the same with `ally.ps1`.

1. Game closed. Unzip `ExpandedTest.zip` into a new folder. `console install`, then `ally check`: all PASS, old saves unchanged. If not, stop and report.
2. `console round short` (only what was never proven and matters most), then `console round rest` (all other parts, nothing twice); `console round new` = both in one go. In a process of its own that keeps running (a round lasts longer than most time limits). Do not touch the game meanwhile.
3. To look in between: `UserData/ExpandedTestConsole/round-report.txt` in the game folder has one line per finished part.
4. Pause: double-click "Pause the test round" on the desktop (`console pause`), or close the game in the normal way. The round writes its files, closes the game and stays closed; the report says `PAUSED in X`. "Go on with the test round" (`console round`, without `new`) begins part X again in a new world, with all features on. A pause is no crash.
5. The end is `ROUND done`. The script then closes the game and runs `ally check` itself. `FAIL` there: report that before anything else.
6. Results, no logs to read and no report to write by hand: `round.zip` holds `results/overview.md` and one small file per part, already without private details. Put `round.zip` into the project files; a cloud thread runs `python3 tools/push-results.py round.zip --names names.txt` in a clone of this repository (names.txt: account and PC names, kept outside the repository). It searches once more and puts only these files on the branch `test-results` (no build starts). Then send one line: PASS or FAIL of the saves, the link to the overview, what the pictures show.
   - `FAIL results: private details are left`: nothing was written. It says what kind and where; tell the build thread, don't upload by hand.
   - `FAIL results: Steam's account names were not found`: put them, one per line, into `UserData/ExpandedTestConsole/private-names.txt` and run `console results`. In co-op the partner's Steam name and PC name belong in there too. This file never leaves the PC.
   - Pictures and whole logs are only in `round.zip`, never on GitHub.

## Reading the results
Each thread reads only its own part: `git fetch origin test-results && git show FETCH_HEAD:latest/kelvin-solo.md` (`latest/overview.md` for all). `latest/` has the newest result of every part, `runs/` every round. Wanted lines of the logs that should always be in a part's file: a line in `docs/steps/result-lines.txt`.
`core cost` over its limit is a NOTE and the part stays OK; only `basics-solo` (idle) fails for it. Single long frames of our own (3 ms or more) are listed in each part and the longest in the overview.

## Order, and where to stop
What was never proven comes first, then what changed, then what mostly worked. Too little time: pause after `virginia-death-solo`, the parts after it mostly passed before.
The script waits 1.2 s after every command that changes something, as long as it always did at least, and not at all after commands that only look (`-Settle 2` gives more). If parts that used to pass now fail with "not yet" kinds of reasons, try one again alone with `-Settle 2` before looking for a fault.
`items-solo` said OK in the last round but had tested nothing: the game counted 0 of the scattered things. Now it fails there and leaves out the rest.

## New since the last round (test-run420: 2 h 50 min, 3 of 36 parts OK, no real crash)
Fixes in nearly every part again, none of them run in the game yet. Same steps as above; besides that:
- `console round new` clears `off.txt`: torch, placed torches and goggles were off for the second half of the last round, because the game had been closed by hand. To close it by hand is a pause now, no crash.
- Look closely at: everybody who is led must walk now (`creatures`, `kelvin`, `virginia`, `trade`, `peace`, `kidnap`, `cunning`; the lines `walks:`); nobody falls off the Knight V (`knightv`, `deaths` part 3); the Knight V in the open inventory (picture `knightbag-open`); the torch in the fist (`torch-left`, `torch-axe`); the gyrocopter takes off, flies and lands by itself (`gyro-*`); each part of the printer runs by itself; a log placed and a soup cooked from storage (`storage`, picture `storage-pot`).
- Not in the round, after it if there is time: save this test world and load it again, then `console run knightbag-reload.txt`. Only a world of this test, never another save.
- After test-run451: `river-solo` goes to real rivers; `gyro-solo` rolls over uneven ground too; the world goes on while the inventory or a menu is open (`TEST-COOP-FIXES.md`, steps 1 to 3 on one PC).
- New part `storage-carts-solo` (5 minutes): carts as storage, meat from storage onto a fire without a pot (picture `storage-grill`).
- Less compiling while playing: in every part the lines `long frame` and `compiled late`; `compiled N calls ahead in X ms` in `core.log` should come before the world loads.
- `guns-solo` is in the round now: Virginia shooting at armour, and a cannibal getting up after a leg shot while the tactics are on (`TEST-GUNS.md`).
- New part `ak-solo` (about 7 minutes): the AK-74M in the hands, shooting, aiming, reloading, its place in the bunker (pictures `ak-*`, `TEST-AK.md`).
- Changed parts: `peace-solo` part 16 (new members for a friendly tribe, picture `peace-new-member`), `logs-solo` (places of logs 3 and 4, pictures `logs-*`), `map-solo` (a third `core cost`, the open map alone), `menus-title` (turning the character, no white eyes).
- New part `help-solo`: the help page (pictures `help-*`). `core parts` early in the round must show every feature on: the start of all features was changed for dedicated servers.
- New part `rescue-solo` (about 15 minutes): Kelvin and Virginia stuck in deep water, under the map, on closed ground of the map, a step beside the walkable ground, and the new path alone. `got out before any rescue` = the game was faster, that proves nothing and is no fault of the mod.
- New part `events-solo` (about 12 minutes): lost supplies, a tribe's wish, a night siege (pictures `events-*`, `TEST-EVENTS.md`).

## Only the newest batch
`console round batch` instead of step 2 runs only the parts in `batch-round.txt`, about an hour and a half (estimated, not measured). All else is the same; `console round` without a word goes on with the round that was begun last. After fixes run it again from the beginning with `console round batch`. A new batch: put its parts into `docs/steps/batch-round.txt`.

Batch of 2026-12-28: `retest-solo` (part 3: calls for help), `virginia-solo` ("hold fire", time between shots, both guns), `virginia-death-solo` (last in the first world: only a player can kill her), `peace-solo` (parts 12 to 15: horn, camps in need, cloth for players), `creatures-solo` (bears), `storage-solo` (log houses and cooking).

## What the lines mean
- `OK`, `BAD`: the part ran to its end; the lines under it are what failed. Go on, do not repeat it.
- `PAUSED in X`: paused, or the game was closed by hand. Not a fault.
- `CRASH`: the game ended by itself or stopped answering. The feature of that part is switched off (`UserData/ExpandedCore/off.txt`; the menus: `Mods/ExpandedMenus.dll.off`), the rest goes on in a new world.
- `STUCK before X`: the player could not be freed from a window or scene, X began in a new world. Its cause is in the part before X.
- `LEFT OUT`: needs a feature that was switched off after a crash.
- `NO WORLD`: a new world did not open twice. From then on every part starts the game with only its own features, which shows whose fault it is; this takes longer.
- Two `NO WORLD` for `basics-solo` and more after it: the game does not start with the mod at all. Stop, send `round.zip` or the logs.

Before every part the script sends `free` (same world) and lets Virginia hold her fire, so that she does not shoot the test cannibals; parts that test her get `core virginia order ends`.

## If the round itself does not work
One part by hand: `console host alone`, then `console run carts-solo.txt` (the names are in `solo-round.txt`). To leave a feature out: its name as a line in `UserData/ExpandedCore/off.txt`, game started again. `console do "core parts"` lists the names.

## The pictures, and what to look for
| Picture | Right when |
|---|---|
| `menus-title` | red cave, plain list on the left, the arms low on the right |
| `menus-asian`, `menus-black3`, `menus-latin2`, `menus-white2` | right of the list somebody from the chest up in a dark jacket, face well lit; `menus-light-darker` and `menus-light-brighter` are the same one darker and brighter: say which looks best |
| `peace-*` | a dark band with a bright stripe on both upper arms, see `TEST-PEACE.md` |
| `trade-sack`, `trade-window`, `trade-agreed` | sack on the back; window readable, see `TEST-TRADE.md` |
| `virginia-order` | Virginia in view, one readable line under the middle: "[H]  Virginia, hold your fire" |
| `kelvin-*`, `kidnap-*` | Kelvin sits or lies on the ground, window readable, see `TEST-KELVIN.md` |
| `storage-prompt`, `storage-logs`, `storage-pot`, `save-done` | one readable line at the bottom; the message "2/2 saved", see `TEST-SAVE-STORAGE.md` |
| `team-*`, `ping-map`, `catchup-offer`, `deaths-*` | small row at the top left, pin and bag on the map, one line at the bottom, see `TEST-TEAM.md` |
| `bear-*` | a bear with fur, on the ground, legs moving, not a stretched or white shape |
| `zipline-rider` | the cannibal hangs at the rope |
| `gyro-page` | the page lies in the book like the others, nothing cut off at the right edge |
| `gyro-outline-book` | the book is gone, the outline of a gyrocopter stands ahead |
| `gyro-outline`, `-half`, `-built` | outline, parts in their places, nothing floating |
| `gyro-pilot`, `-passenger` | the player sits in the seat, hands near the stick, text readable |
| `gyro-flying`, `-flying-ahead` | the island from above, parts of the gyrocopter in view |
| `gyro-in-the-air`, `-2` | the whole gyrocopter in the air from outside, rotor turning |
| `gyro-landed` | it stands on its wheels on even ground |
| `knightbag-open` | the Knight V lies in plain view in the inventory |
| `carts-*` | crates and logs lie on the cart, not in it or beside it |
| `printer-home`, `printer-done` | the printer stands on the floor; the print lies on its plate |
| `map-*` | island, symbols and text are sharp and in the right place |
| `flashlight-*`, goggles `1-` to `11-` (7 to 10 first) | brighter and wider; edge round, colours as in `TEST-GOGGLES.md` |
| `torch-*` | the torch is in the left fist and burns |
| `logs-four*`, `logs-three*` | the third log lies on the game's two, the fourth beside it above the right hand; nothing floats or goes through hand or head; compare with `logs-two*` |
| `view-450-2x` | the building is still there at 450 m |

## Not in this round
Saving and loading again, gamepad and mouse by hand, co-op, the gyrocopter's blueprint at its real place, how anything sounds. Co-op comes after the faults of this round are fixed.
