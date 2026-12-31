# World events

Now and then something happens on the island (Vortex 2026-12-31: random, "from day 3 to day 10", loot more important and abundant). Three are built, **nothing has run in the game**. Tests: `TEST-EVENTS.md`.

## The clock (`Logic/EventRules.cs`, `Logic/EventBook.cs`, `Game/IslandEvents.cs`)
- New world: the first one between day 3 and day 10. After each one a random gap of 3 to 10 days; in an older world the first gap begins when the mod sees it.
- Which one: by chance among those that are possible, never the same twice in a row. Only if nothing else has been possible for 3 more days, the same one may come again (a group that no tribe likes or hates would otherwise never see another one).
- One at a time. None begins during a raid (10 minutes after the game sent it), an allies' call for help, or while Kelvin is being pulled away. During a siege the game's raids and calls for help stay away.
- Time limits count play only: hours that fly by in bed count at most as 20-minute days.
- Saved with the world. Everybody gets one message and one picture on the map, whoever joins later too. Nothing above heads.
- Host settings: `event_supplies`, `event_wish`, `event_siege`; part "world events" in `off.txt`. Peaceful worlds: no enemies at the crate, no siege.
- Never more than 10 enemies of an event at once. More players = more of them, not tougher ones.

## The three
| | Lost supplies | A tribe's wish | Night siege |
|---|---|---|---|
| Needs | nothing | a tribe that at least tolerates you, camp 120 to 1200 m away | a tribe with hatred of 35 or more that is at no peace, somebody at a base between 17:30 and 21:30 |
| What | crate 300 to 1200 m away, the map shows only the area until somebody is within 95 m; then 3 to 6 cannibals are there | things to lay into a crate in their camp, everybody adds, the message counts what is missing; pills and vodka only from day 4 | horn and message, 5 minutes to prepare, 3 waves (alone 2, 3, 4; four players 5, 6, 7), the last with a big one; half of each wave goes for the weakest wall |
| Over | after a day | after two days; an ally then loses 5 respect | won: all beaten; lost: 10 minutes after the last wave, or nobody within 220 m for a minute |
| Each player | 40 rounds, 2 pills, 2 health mix, 4 batteries, 3 wire, 3 circuit boards, 2 duct tape | 3 rope, 4 cloth, 2 duct tape, 2 circuit boards | 30 rounds, 2 grenades, 2 pills, 2 health mix, 3 bone armour |
| Group | tech armour, printer resin, tech mesh | 2 solafite, printer resin, 14 respect, a hidden place on the map | tech armour, 2 time bombs, the tribe fears you and hates you less |

- The share goes into every player's bag, wherever they are, rounds for a gun they have. What does not fit: the guest tells the host, who checks it against the share and lays it down (rounds as one box for each 10).
- The crate is drawn by each PC (`EventView.cs`), the place comes from the host. Pressing E is a request; the host checks the event's number and how near the player stands, and sends back what is too much. Things dropped on the ground do not count.
- The siege does not ask the game for a raid: its number, kind and time of arrival cannot be set. It makes its own people 55 to 80 m away (`EventSiege.cs`), drives them like the fight in an ally's camp (`PeaceCall.Drive`), and `Scouts.Storm` leads half of them to the wall.
- Walls that are destroyed stay destroyed.

## To watch in the game
Do the attackers arrive by themselves, also at walls (led walking was not proven when this was written); frames with 10 of them; does somebody spawn in plain view; a box of rounds may hold more or fewer than 10.

## Planned, not built
The old bear, mutant night, war between tribes, the prisoner, a trader on the road.
