# Test console

For our own test PCs only: it starts a private test game without clicking and has cheats. It is a mod of its own and never goes into a download for players.

It does nothing unless the save lock of Expanded Proof is active, so existing worlds cannot be loaded or overwritten. The host always makes a new world, for two players, private. Only the partner account is invited, and the guest only follows the partner account.

## Set up (once per PC)
1. Expanded Proof is installed (`ally.ps1 backup`, `ally.ps1 install`). Close the game.
2. Unzip `ExpandedTest.zip` and open PowerShell in that folder. `console X` below means `powershell -ExecutionPolicy Bypass -File .\console.ps1 X`.
3. `console install`
4. `console partner <Steam ID of the other test account>`: on the host the guest's, on the guest the host's.

## Start a test game
- Guest PC: `console guest`. Host PC: `console host` (or `console host peaceful`). The order does not matter.
- One PC only: `console host alone` (or `console host "peaceful alone"`): the same private new world for two, but nobody is invited and it starts at once. `console do invite` lets the partner in later.
- Both start the game if it is closed, and end with one line: `PASS host`, `PASS guest`, or `FAIL` with the reason and what was on the screen.
- Stopping the script (Ctrl+C, or closing its window) cancels its command within 30 seconds. `console cancel` does it at once, from another window.
- Keep the game open and do all checks in it. `console do title` goes back to the menu.
- The host menu keeps "private, 2 players" afterwards.

## Commands
Names of items and characters: spaces and capitals do not matter ("modern axe" is ModernAxe), part of a name is enough if only one fits.

`console do "<command>"`, or `console run steps.txt` with one command per line (it goes on after a FAIL, but skips the indented lines under a line that failed). Every command ends with one PASS or FAIL line, also in `UserData/ExpandedTestConsole/console.log`.

| Command | Where | Checked by |
|---|---|---|
| `status` | both | prints role, lobby members, cutscene, guests, position, clock, god mode, health |
| `skip` | both | ends the cutscene that is playing; `host` and `guest` do it by themselves |
| `god on`, `god off` | each player for themselves | the game's god mode switch |
| `goto 100 50 -200`, `goto partner`, `goto apart` (about 15 m from the partner, on dry ground; alone: dry ground close by), `goto virginia` | both | the player is within 10 m |
| `time 14:30`, `time day`, `time night` | host | the clock |
| `give modern axe 1`, `give 379` (name or id, then how many) | both | the number in the inventory |
| `hold GPS Tracker` | both | takes it into the hand, and gives it first if it is missing |
| `spawn MaleCannibal 3` | host | new living characters near the player; a FAIL says what the game did instead |
| `spawn kelvin`, `spawn virginia` | host | brings the living one, makes a new one only if there is none |
| `day 5` | host | the day the characters count with |
| `village` | host | goes to the nearest village with 4 or more living |
| `follow kelvin`, `follow kelvin partner`, `follow virginia` | host | brings them; Kelvin gets up and follows that player, Virginia likes the player |
| `stuck kelvin path`, `edge`, `closed`, `spot`, `area`, `map`, `water` (or `virginia`), `stuck off` | host | takes their steps away while they want to walk, as a rock does, until they are put out of the place: `path` ends when the game has a new path because of the nudge, `edge` is a step beside the walkable ground, `closed` a rock or hollow of the map without a way out (nothing is held), `spot` a few metres, `area` 18 m; `map` and `water` put them there first and take back the game's own help. The player goes 40 m away. Every decision of the rescue is in `core.log` |
| `rescued kelvin`, `rescued kelvin hop` | host | waits up to 120 s for the core's rescue, and checks that the core (not the game) got them out, with `nudge`, `hop` or `teleport` as the last step |
| `where kelvin` | both | where this PC sees them |
| `kill 2` | host | nearest cannibals die, and the game counts them as killed by a player |
| `enemies near`, `enemies near 3` | host | the nearest living cannibals stand 11 to 16 m around the players, in a fight |
| `enemies angry`, `enemies angry 3` | host | the same, and they are furious and not afraid, as after a provocation |
| `enemies calm 2` | host | the furthest ones wait 52 m away, behind the nearest one, and know of nothing; a FAIL says that they noticed the fight again |
| `enemies hurt 25` | host | the nearest one has 25 % health left, as if a player did it |
| `enemies clear` | host | all living cannibals within 120 m die, not counted as killed by a player |
| `enemies seen 3` | both | that many are near on this PC, and at least one moves |
| `track new`, `track nearest 3`, `track nearest 2 Andy`, `track kelvin`, `track virginia` | both (`new`: host) | follows those of the last `spawn`, or the nearest cannibals; each gets a short name (`Andy1`), see "Tracking" |
| `track host` | guest | follows the same ones as the host, under the same names; waits up to 30 s for the host to begin |
| `track mark` | both | the checks and the summary count from now on |
| `track check any away me for 5 in 30` | both | what they really did, see "Tracking" |
| `track note attack`, later `track mark` and `track more attack` | host | how often per minute all of them together began an action with that in its name; PASS when it is more than noted |
| `track status`, `track summary`, `track off` | both | now; everything since the mark; the summary and the end |
| `shoot pistol body 1-2`, `shoot rifle head 1 heavy` | both | gives and holds the gun, aims by itself at the nearest enemy (of that type; `heavy` is what `spawn heavy` makes, `big` any big cannibal) and fires real bullets until it is dead. Guns: `pistol`, `revolver`, `rifle`, `shotgun`, `slug`. Parts: `head`, `body`, `arm`, `leg`, `helmet`, `plate` (armour elsewhere). Then how many shots it may take, `lives` (one shot, must live) or `any` |
| `armour any 2` | both | puts armour of tier 1 to 4 with a helmet on the nearest enemy (or a type), on this PC only |
| `flashlight` | both | takes the flashlight in the hand (gives one if needed) and checks that it shines. `core flashlight old/new/status/others/measure/frames`: game or mod light, its values, frame times |
| `torch`, `torch right`, `torch with modern axe`, `torch bag`, `torch swim`, `torch dip`, `torch hang`, `torch lighter` | both | the burning torch is in the left hand: taken out by our key, taken out as from the inventory, with something in the right hand, after the inventory was open, after deep water |
| `torch build standing`, `torch build wall` | host | that torch stands near the player |
| `knightbag give`, `store`, `take`, `drop`, `count 1`, `clear` (also `second`, `key`, `open`, `close`, `drain`, `charge`) | each player for themselves | the Knight V in the hand, the inventory and on the ground within 25 m: every step checks that none was lost or doubled. `store` = as the key, `key` = the key E given to the game's input, `take` = opens the inventory and clicks it |
| `wear` | both | this player puts on the strongest armour, up to 10 pieces |
| `zipline 36` | host | puts up a zipline of 36 m near the player, from the higher side to the lower one |
| `virginia gun pistol`, `virginia gun shotgun` | host | she has it |
| `virginia knock` | host | more damage than she can take; she must not be dead |
| `virginia hit 4` | host | this player hits her 4 times, as with an axe; what it does depends on whether she is on the ground |
| `virginia help` | both | stands next to her for 8 s |
| `free` | both | closes whatever is open (our windows, inventory, food bag, building book), gives up when on the ground, cuts the rope after a death, skips cutscenes, frees busy hands (by force after about 40 s, the log says so), up to 100 s; `free scene` right after a death waits for its scene first; PASS = the player can move. The script sends it by itself after "not in a world" and between the parts of a round |
| `down` | both | god mode off, this player goes to the ground; only with a partner in the game |
| `revived` | both | waits up to 3 minutes until this player is helped up at the same place, then god mode on |
| `revive` | both | helps up the partner next to this player |
| `build base`, `build fire`, `build X` | host | a house of logs, a campfire, or a blueprint by its name, finished at once, 8 to 20 m away |
| `base remember`, `base bent 2`, `base straight` | both | remembers the shape of all pieces within 40 m; later at least 2 are crooked, or all are as they were (waits up to 30 s) |
| `base hit 3` | host | real damage to the 3 nearest whole pieces, by the game's own test command, until 40 % of their health is gone |
| `base hurt 10` | host | everything built within 40 m has 10 % health, only the number |
| `base away 200` | both | goes 200 m away from the remembered building, if possible to where no hill is in between |
| `base seen`, `base seen NAME` | both | looks at the remembered building for 6 s and asks `core view seen` meanwhile; with a name also takes a picture |
| `river`, `river log 2` | both | goes to one of 8 known rivers, the first that is deep enough for 16 m; lays logs onto it |
| `hours 4` | host | the clock goes on by 4 hours at once |
| `trap place spring` | host | builds that trap, 8 to 25 m away; kinds: animal, spring, mace, spin, grind, bone, swatter, uber, spear, radio |
| `trap trigger mace`, `trap hand mace` | host, both | the nearest one goes off with nobody in it; is reset as by hand |
| `trap lure mace`, `trap stand mace`, `trap away` | host | puts the nearest cannibal into it; puts this player into it; takes this player 25 to 60 m away from all traps |
| `trap catch`, `trap take`, `trap holds` | host, both, both | an animal is caught; this player takes it; it is still there |
| `trap set mace`, `trap sprung all 60`, `trap list` | both | that is how it is, or becomes within 15 (or 60) seconds; all traps within 60 m |
| `sleep` | host | everybody sleeps until the morning, with the game's own checks for enemies |
| `strength 30` | each PC | sets your Strength level |
| `knightv on`, `knightv holds`, `knightv knockdown`, `knightv drop 5 12`, `knightv stop 12`, `knightv nofalls` | each PC | get on the Knight V, try to throw the rider with the game's checks, a knock-down, drops and sudden stops, and check that nobody fell (`TEST-KNIGHTV.md`) |
| `logs give 4`, `logs pick 4`, `logs refuse`, `logs drop 1`, `logs dropall` | both | logs on this player's shoulder, one by one, with the functions behind the buttons; every log must be on the shoulder or on the ground afterwards. `refuse`: with full arms the nearest log stays on the ground |
| `logs knock`, `logs swim` | both | falls down, or what happens when a player starts to swim: all carried logs must lie on the ground |
| `logs remember`, `logs same` | both | counts all logs within 60 m (both players, ground, holders), later the number must be the same. Not the ones built into something |
| `logs holder`, `logs store 4`, `logs take 4` | host builds, both use | a finished holder for logs, logs into it and out of it |
| `logs plan`, `logs build 4` | host builds, both use | a blueprint that wants logs, carried logs into it |
| `picture NAME from right`, `picture NAME from front partner` | both | a picture of this or the other player from outside (`front`, `right`, `back`, `left`), by a second camera |
| `store holder 392`, `store put 392 5` | host | a finished shelf for this item, things into it |
| `store open`, `store close`, `store mat 415 1`, `store craft Torch` | both | the inventory; things from the bag onto the mat; what the cog does |
| `store empty 392`, `store fill 392` | both | none of it in the bag, or as many as fit |
| `store plan 392 6`, `store hold 10`, `store built 392 4` | host plans, both use | a blueprint that wants at least 6; the build key held at the nearest one; the number of pieces in it |
| `store place` | both | looks at up to 24 places on the ground and builds in what is in the hand, by the game's free building with its button; three places are tried, and if none will do it says what the game sees |
| `store shelf`, `store pot`, `store cook`, `store cooked`, `store leave` | host | a shelf that takes food for the pot (up to six kinds are tried); pot with water on the nearest fire and the food bag open; all but one thing of a recipe in the pot, the last one on the shelf; starts cooking; closes the bag |
| `store grill`, `store fire 433 2` | both | the food bag open at the nearest fire without a pot; so many of this item lie on it (a guest only counts the places that are taken) |
| `store far`, `store back` | both | 60 to 100 m away from the shelf and back |
| `goggles shows PICTURE enemy friend animal` | both | a picture taken before has these colors in it and is not one bright area (`nobody`: no orange) |
| `goggles on`, `goggles off` | both | gives, puts on or takes off the game's night vision goggles, with batteries |
| `film NAME 6 at Moose` | both | 2 to 12 pictures shortly after each other, `NAME-1.png` and so on; the view follows him |
| `picture NAME`, `picture NAME at MaleCannibal` | both | the game saves a picture of the screen in `UserData/ExpandedTestConsole/pictures`; `at` looks at the nearest character of this type first |
| `framelimit off`, `framelimit on` | both | no VSync and no frame limit until the game is closed, to compare frame times |
| `frames NAME 8`, `frames compare A B 2` | both | time per frame for 8 s without a frame limit; later: B takes at most 2 ms longer than A |
| `enemies ahead 10 30 60` | host | one living cannibal at each distance in front of the camera; the player turns if there is no room or view |
| `frames turns 1 goggles mode night or goggles mode thermal` | both | the core gets both commands in turns, the second costs at most 1 ms per frame more |
| `goto facing` | both | 3 m in front of the other player |
| `until 600 expect X` | both | asks `core expect X` (or another core check) until it says PASS, to wait for the other PC; ends at once when the host is already further |
| `invite` | host | lets the partner (back) into the running game; the guest PC runs `console guest` |
| `core <command>` | both | checks of Expanded Core, see `TEST-CORE.md` |
| `menus status`, `menus errors`, `menus cave`, `menus title`, `menus press CHARACTER`, `menus point ASIAN`, `menus face Asian`, `menus light 1.5`, `menus gloss 1`, `menus turn 160`, `menus side back`, `menus character Asian`, `menus look Asian`, `menus bar` | each PC for itself | checks of Expanded Menus, see `TEST-MENUS.md`; `character` chooses for the next world, `look` says who the player really is, `point` moves the choice without pressing, `face` checks the picture next to the character list (`face nobody` = none), `gloss` the glint in the eyes, `turn` turns him as the player's hand does, `side` says whether front or back is seen, `light` makes it brighter |
| `clicks on`, `clicks report`, `clicks off` | both | writes why a mouse click in a menu worked or not |
| `wait 60` | both | seconds, for step files |
| `list items axe`, `list characters`, `list commands rain` | both | prints names; `commands` are the game's own, for `game` |
| `title` | both | main menu is back |
| `menu`, `press <button>` | both | prints or presses the buttons on the screen; a mod's message box comes first, `press cancel` closes it |
| `game <text>` | both | the game's own console command, **not checked**: PASS only means it was sent, for example `game forcerain heavy`, `game season winter`, `game airunworldevent X`. A name the game does not list is noted in the log |

## Tracking
Proves what a character did, not what the mod asked for. Order in a step file: `spawn`, `track new`, `track mark`, whatever should cause it, `track check ...`. Up to 12 at once, each looked at 4 times a second.

`track check WHO WHAT in 30`: PASS as soon as it happened since the mark, FAIL after 30 s (20 without `in`), and both say what was seen. WHO: a name, the beginning of names (`Andy` = one of all Andys), `any` or `all`. WHAT:

| WHAT | True when |
|---|---|
| `away me for 5`, `closer partner for 3` | for that long he himself walked away or closer without a stop (0.6 m/s or more). Teleports, and a player who runs, do not count |
| `within 10 start for 8`, `beyond 30 player for 2` | for that long he was no further, or no nearer |
| `did flee` | an action with that in its name ran (host: the game's action, guest: the animation) |
| `pose run` | an animation with that in its name was seen; works the same on both PCs |
| `state combat`, `goes me` (host), `told flee` (host) | his state, his target, what our mod told him |
| `dead`, `alive` | |

The other one can be `me`, `partner`, `host`, `guest`, `player` (the nearest), `start` (his place at the mark) or a tracked name. Virginia and Kelvin have their names.

`UserData/ExpandedTestConsole/track/track-DATE-host.log` (or `-guest`) has a line per change and at least every 5 s: place, distance to host and guest, state, action, animation, target, fear, anger, health, last order of our mod. A guest knows no action, target, fear, anger or order. `core cost` shows the time of the tracking as a line of its own, not in the sum. `docs/steps/track-check.txt` tests the tracking itself.

Cheats can cause bugs of their own. Repeat a bug by normal play before fixing it.
