# Fights for 1 to 4 players

**Nothing here has run in the game.** The numbers come from the game's files, from our rules and from a small model of fights, `tools/Balance` (`dotnet run -c Release --project tools/Balance 300`, add `virginia` for her with a pistol). The model uses our real rules, but how well players aim and how hard blows are is guessed: only compare its rows with each other.

Not touched, by Vortex's decisions and earlier ones: a headshot kills every cannibal, the AK-74 is the strongest rifle, Virginia's rules, no extra health for enemies.

## What the game does by itself (read in its data)
- Raids a day (by day + by night): 1 + 1 on the first day, 1 + 2 from day 1, 2 + 2 from day 3, 2 + 2 from day 7. Each player adds 0.2 at night from day 3, and 0.25 by day and 0.25 at night from day 7.
- The size does not depend on the number of players: 2 to 3 in the first days, 4 to 6 for most, 5 to 8 with big ones from day 8 when the island is angry, 10 to 12 only from day 60.

## What was wrong
| Fault | Players | Why |
|---|---|---|
| A raid was a joke | 3 and 4 | 5 against 4 with axes: 15 health lost each, with pistols none |
| They ran before the fight | 2 to 4 | the look at strong armour counted once per player: up to 35 fear each, four players made 100, and from 90 on they flee |
| Two or three deaths ended a raid | 2 to 4 | several players kill faster, each death gave the full fear |
| "Rare, but large" raids ran away | all | tribes that fear and hate sent more, but the stories frightened them: 43 to 96 % of them fled in the model |
| Three attacked one player at once | 1 | 58 blows a minute instead of the game's 39 (measured): 5 against an axe were won in 20 % of the fights |
| Up to 4 more by hatred | 1 | a raid of 8 became 12 for somebody alone |

## What changed
| Rule | 1 | 2 | 3 | 4 players |
|---|---|---|---|---|
| Raid of 5 (a quarter more for each further player, `TribeRules.RaidSize`) | 5 | 6 | 8 | 9 |
| the same, the tribe hates you (before: 7 for all) | 6 | 8 | 10 | 11 |
| the same, it also fears you (before: 8 for all) | 7 | 9 | 11 | 12 |
| Fear by one death (`ScaredByKill`) | 28 | 21 | 16 | 14 |
| Attack one player at once, "Smart" | 2 (was 3) | 2 | 2 | 2 |
| Attackers of an ally's camp | 3 | 4 | 6 (was 5) | 7 (was 6) |
| Guards at the kidnapped Kelvin | 3 | 3 | 4 (was 3) | 5 (was 3) |

- At most 14 come, unless the game itself sends more. Raids of mutants stay as in the game.
- Counted are players outside who are within 120 m of each other, as an average: nobody knows to whom a raid goes, so three at home and one far away count as two. For an ally's camp and for Kelvin only those who are there count.
- Only the strongest armour in sight scares, whatever the number of players. The same for running home at the sight of somebody.
- Hatred takes up to half of the fear of the stories away.
- "Cannibals in fights" off: raids as large as in the game, plus what hatred adds.
- Unchanged, because the model showed nothing far off: 1 to 3 more who join a fight near a camp, retreats, helpers, guards and the party of allies.

## In the model
Health lost by each player, before and after:

| Group, weapon | 1 | 2 | 3 | 4 |
|---|---|---|---|---|
| 5 as in the game, axes, before | 100 (20 % won) | 44 | 23 | 15 |
| after | 88 (52 % won) | 57 | 48 | 39 |
| 7 with big ones, pistols, before | 89 (49 % won) | 22 | 7 | 3 |
| after | 74 (73 % won) | 36 | 23 | 18 |

## What stays easy or hard, on purpose or open
- With the AK-74 every raid is easy for any number of players, also with worse aim: one body shot kills a normal cannibal. That follows from the decisions above. Its price is the way to the bunker and the ammunition.
- With axes, 7 with big ones win against one or two players in the model, as before. The game sends such groups from day 8 on when the island is angry; traps, walls and running away are not in the model.
- Virginia helps somebody alone most (5 against an axe: from 52 to 100 % won), four players hardly.
- Allies are not in the model. Bears were only read: 380 health and 26 per hit for any number of players, rare, and they warn first. Neither changed.

## To look at in the game
`core tribes forplayers` shows what a raid of 5 would be right now; a raid for two is at the end of `docs/steps/round7-host.txt`. Lines `raid "..." against N players` in `core.log`; do they still stand after three deaths; 14 of them at once and the frame rate; does somebody alone feel less pressed.
