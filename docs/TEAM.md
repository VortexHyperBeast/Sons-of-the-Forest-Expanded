# Team panel, pings, carry more, save backups, kinder deaths, newcomers (step 11)

**Nothing here has run in the game.** "Read" = read in the game's calls. Test: `TEST-TEAM.md`. Names in `off.txt`: `team`, `pings`, `carry more`, `kinder deaths`, `save backups`, `catch up`.

## Rules
- **Team panel** (`Team.cs`, `TeamPanel.cs`, `Logic/TeamTalk.cs`): friends at the top left, never above their heads: health, distance, direction, hungry, thirsty, busy, in a cave, down with the seconds left. Each player tells the host what changed, what matters at once, a walk at most every 5 s. Setting per player: Always, WhenNeeded, Off.
- **Pings** (`Pings.cs`, `Logic/PingBook.cs`): P. At a place: "look there". At the feet or the sky: "come here". On the ground: "help". 60 s on everybody's map (`MapLayer`, as the markings), one per player, one message. Nothing in the world itself. Gamepad: right stick, only in the big map.
- **Carry more** (`CarryMore.cs`, `Logic/CarryRules.cs`): 1 to 3 times the game's limit, usually 2. Never ammunition, arrows, bombs or unique things. Logs are `Logs.cs`.
- **Save backups** (`SaveBackups.cs`, `Logic/Backups.cs`): a copy before loading and 4 s after every save, beside the game. The newest 5 stay (3 to 20) and one for each of the last 7 days. "Bring back a world" in the main menu always makes a **new** save. A guest's part of somebody else's world is copied, but not offered there.
- **Kinder deaths** (`KinderDeaths.cs`): twice the time on the ground (1 to 4). Weapons, tools and clothes stay; food, materials, armour and ammunition lie in the backpack. It is on everybody's map until it is picked up. Dying again puts both into one.
- **Newcomers** (`CatchUp.cs`, `Logic/CatchUpRules.cs`): a place one finds is found by all. Who joins this world for the first time from day 3 on gets a small kit (more on days 10 and 25), half of the host's strength, and for 150 s P (or holding the right stick) goes to a friend who is over 100 m away and not in a cave. Once per player and world; the world only holds a hash.

## What the game does (read)
- `ItemData._maxAmount` is the limit of the bag. `PlayerInventory.SanityCheckItems` cuts everything down to it while a world loads: it has to be raised before, on a guest too, who does not know the host's setting yet (so x3 until then).
- `ItemData._dropsOnDeath`: whether an item goes into the backpack. That dying really asks it is likely, not proven.
- The backpack (`PlayerRetrieveDroppedInventoryAction`) exists only on its owner's PC, and a new one empties the old one first.
- `PlayerStats._mpRespawnTimerGui._autoRespawnTimer` = the time on the ground.
- Found places: `PlayerState` key `PointOfInterestFound_NAME` of each player; `UpdateAllDiscoveredPointsOfInterest()` shows them without a sound.
- RedLoader's box runs the click and closes afterwards: `Box.Ask` does what was chosen one frame later.

## Not built
Pings in the world, a gamepad button for pings while walking, sharing recipes and blueprints with newcomers.
