# Kelvin, kidnapping, cunning cannibals (step 9)

**Run in the game (test-run296): falling, helping, pulling, the list. The rest has not been tested.** "Read" = read in the game's calls. Test: `TEST-KELVIN.md`. Names in `off.txt`: `kelvin`, `kidnapping`, `hunters`, `scouts`. `kidnapping` and `scouts` need `tribes`, `kidnapping` needs `kelvin`.

## Kelvin (`Logic/KelvinRules.cs`, `Game/Kelvin*.cs`)
- Down instead of dead, like Virginia (`CompanionFall.cs`, both use it): 5 s next to him, or alone after 3 minutes. Setting `kelvin_can_die`.
- Helping players up (`KelvinRevive.cs`): walks there; with enemies within 25 m he first pulls the player to a safer place about 20 m away; then helps for 20 s, 12 s with practice. Being hurt, or an enemy within 8 m while his courage is under 60, breaks it off, with 6 s of rest. He never fights for it.
- The game has no animation of him helping: he sits down next to the player (`SitInPlace`, as when he takes a break). The end is the game's own `RevivePlayerInteraction.DoRevive`. A player on the ground belongs to their own PC, so that one moves the player behind him (state `kelvin-pull`).
- Courage 0 to 100, begins at 30: up by fights lived through, being helped up, work; down by falling, hits of players. Under 30 as in the game; from 30 he runs to the player he likes best; from 60 less fear, and he hits back at whoever is close.
- Skills (trees, carrying, repairs, first aid), 5 levels, by doing: some blows of the axe count twice, work tires him less.
- Remembers how each player treats him (by a hash, no account). Used to friendly tribes after a while next to them.
- Spares trees within 3 m of a base, within 25 m of a tree symbol on the map, and near enemies.
- List: next to him `K` or both sticks pressed; up to 8 of the game's own orders, once or again and again. A new order of a player ends it. Nothing to do for 3 minutes in a base: he does "maintain base" (`kelvin_routine`).

## Kidnapping (`Logic/KidnapRules.cs`)
- Kelvin down, no player within 12 m for 10 s, a hostile one within 20 m: 25 to 75 % by the tribe's hatred, at most every 5 days.
- He is pulled towards their camp. 30 % damage or a player within 3.5 m of the one who pulls ends it. On his way there only a player next to Kelvin stops him, because he often comes out of a fight; one whom no player keeps busy is preferred. Gone at 45 m or after 90 s.
- Prisoner: the game's state from after the crash (sits, takes no damage) in a camp at least 150 m away, orange symbol on everybody's map. 3 guards (4 against three players, 5 against four) appear when a player is within 130 m. Free by the game's prompt or 5 s next to him; by himself after 4 days, or at peace with the tribe.
- Never Virginia. The rescue of stuck characters leaves a prisoner alone.

## Cannibals 5 to 8 (`Logic/HunterRules.cs`)
- Searching: whoever loses a player goes to where they saw them last and to 2 places around it, for 60 s; 1, 2 or 3 searchers (normal, smart, brutal). They do not know where the player is: only somebody who sees a player, or is within 15 m of the one he goes for, knows it. After 2.5 s without any sign they begin to look; a searcher finds a player he sees or who is within 7 m.
- Learning: per tribe, only from kills somebody saw: from afar (those who wait hide behind trees), up close (energy saved for dodging and blocking), traps (scouts come twice as often). Halves in 5 days.
- Scouts: every 3 days by day, never in the first day of a base. One walks around it 40 m away and sees walls only in his line of sight (past people and between posts); where the way ends early, within 15 m of a stop, he looks from there. `core scouts status` names what hid the walls. He counts everywhere in the game's world (`_alwaysRelevant`), otherwise nobody 60 m away gets a body. If he gets home, the tribe's next raid within 2 days goes for the weakest one: door, fence, gate, wall, palisade, stone. Kill him and they learn nothing.
- Ways: no step for 4 s while chasing: a way around, or the wall in front when there is none (`NewAttackStructureStimuli`, read).
- Virginia says she is uneasy when enemies who are after somebody are 34 to 70 m away and none is closer, every 4 minutes at most.

## My choices where the design was open
Kelvin cannot die by default, and Virginia only when a player hits her 4 times while she is on the ground and nobody fights; Kelvin sits instead of an animation of his own; no fighting for Kelvin except hitting back; the list has no conditions; nobody is kidnapped while a player is near; prisoners lose nothing.

## Not built
Jobs with conditions ("when the storage is empty"), marked danger areas of their own (the tree symbol only spares trees), allies who search for a kidnapped Kelvin, climbing cannibals.

## Being led
In test-run352 nobody whose own mind was stopped got anywhere with `Creatures.Walk`. For calm cannibals the cause is known by reading (their ways go along the paths of the island and end too far from our goal), for Kelvin it is not. Everything here tells him again while he stands: the second try may end anywhere, the third uses a way of our own.

## Only a run can tell
- Does `DoRevive` on the host wake a guest? Does the pulled player slide smoothly, also up a slope?
- Does he sit still for 20 s, or does the game make him stand up?
- Does a body in the state `Dying` follow `SetPositionAndRotation` every frame without shaking?
- Does the attack on a wall make them hit it, and does the wall take damage?
