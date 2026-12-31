# Peace with tribes (step 7)

**Nothing here has run in the game.** "Read" = read in the game's calls. Test: `TEST-PEACE.md`. Name in `off.txt`: `peace`. It needs `tribes`.

## Rules (`Logic/PeaceRules.cs`)
- One respect from 0 to 100 per tribe, shared by all players. Fear and hatred of single players stay in `Tribes.cs`.
- Hostile, wary (20: they show off, attack only when somebody stays within 7 m for 6 s), tolerated (40), friendly (60: no raids, a gift in their camp every 2 days), allied (offer at 80). At most one ally; its rival (the nearest tribe) never gets past wary.
- Up: beaten and let live 14, mutant killed near them 12, food dropped within 45 m of a camp 8 (every 6 h), rival killed near them 6, backed off without hurting anybody 5 (every 6 h), left alone 4 a day up to 45.
- Down: a kill they hear of 25 and nothing good counts for 36 h; three kills, a kill of somebody who fled or in the village 60 and 96 h; killing somebody at peace: 0, 120 h, and hatred 100 for the killer. Food takes 8 h off the closed time.
- One hit is forgiven per day (two for allies), then 20 less and a fight of 60 s. Hits on allies who are helping do not count.
- Alliance = the vote: more than half of the players stand in one of their camps (25 m) for 10 s. No menu, no key. Taking another ally leaves the old one at 50.
- Raids: friends stay at home, but in 40 % of these cases their rivals come. With an ally 3 guards come along with a raid of others, every 3 days at most, and leave after a day.

- Calling: the key (U twice, or on a gamepad the left stick held for a second in the big map; H and both sticks are Virginia's "hold fire") blows a horn; 4 allies come from 70 to 110 m and stay 12 h, once every 72 h. Not in caves.
- Asking for help: 48 h after the alliance and then every 96 h rivals attack a found camp of the ally, 120 to 1200 m away. The players have 15 minutes of play to come (sleeping does not count). The fight begins when one is within 95 m: 3, 4, 6 or 7 attackers for 1 to 4 players within 200 m, 2 defenders. Won: 15 respect and a gift. Nobody came: 10 less. Came and lost: nothing. Three ignored calls can end an alliance.
- New members: when somebody of an allied or friendly tribe dies, somebody new of the same kind comes later: a day after the death for allies, two days for friends, one after the other in each tribe. He appears in the camp nearest to where the other one died that has fewer than 12 people (the most the game itself has) and no player within 130 m, and stays for good. All players get a message when he joins the allies. At most 10 dead per tribe are remembered.
  - Everybody counts who died among friends: people of a camp, guards, those called with the horn, defenders, and one whom a player killed by accident (a trap, a stray shot). Whoever was murdered is not replaced, because the tribe is an enemy then, and an enemy tribe forgets its dead: nobody has to fight the same enemies twice.
  - A tribe that only trusts the players less waits, and somebody comes once they are friends again.
- The cloth for players: on both arms while there is an ally, each player can leave it off. Allies help from 65 m instead of 45, rivals of the ally attack it on sight within 30 m.

## How it works
- `PeaceCall` = horn, camps in need, and leading allies who came for the players (guards too: they walk after a player from 18 m on). `AllyCloth` = players' cloth, on every PC. `HornSound` works the horn out, no recording.
- Attackers of a camp are always hostile (`PeaceRules.Of`), even when their tribe is wary.
- `PeaceMembers` = the new ones, on the host only. He is a character of the game's own world with the family of his village, so the game saves him and shows him to guests; who died and when somebody came last is in the part `peace` (lines `F`, last cell of `B`).
- `Tribes` says who is near, his tribe, who hit whom and what was told at home; it asks `Peace.TribeOf` for people away from home (raiders, guards), `IsAtPeace` and `Raid`.
- Calm = anger kept at 15 (below 40 they never attack, measured) and a prefix on `PerformAction` that refuses attacks on players and buildings. A refused action rests 4 s, or it is asked every frame.
- Never made to fight by others: `Peace.IsCalm` is asked by `Cannibals`, `VirginiaFight`.
- Allies use `Cannibals.GoFor` and `Creatures.Follow`. Whether weapons of cannibals hurt cannibals is not known: `PeaceHelp.Strikes` makes a blow without damage one, for both sides.
- Shared state: `peace-camps`, `peace-allies`, `peace-guards`, `peace-cloths` (by network id), `peace-players` (cloth of players), `peace-ally`, `peace-plea` (place of the camp). In the world: part `peace`.
- Map: `PeaceMap` uses `MapLayer`, keys `tribe:...`, only while a map is seen. Traders have a bag of their own there (`TRADE.md`).
- Raiders and guards belong to a tribe by their `UniqueId` (`PeaceBook.Sent`), because they begin at a camp near the players. `RunningEvent._actors` = the people of a raid (read).

## Not built
Gestures, a horn as an item to craft. War is declared by attacking, there is no vote for it.

## Only a run can tell
- Does refusing "notices somebody" keep them calm, or do they stand still? Do wary ones show off long enough?
- Place, size and colours of the cloth; is `HDRP/Lit` in the game (otherwise pink)?
- Does food dropped by a guest count? Does it have a `PickUp` with physics on the host?
- Do guards walk to the players and stay with them, without jerking?
- U is free in the game (from a list of its keys on the web). Is the horn heard from where it was blown?
- Does a new member stay in his village, also after loading, and does the game count him there? The game fills its villages by itself too, slowly and up to a number of its own per village (`CannibalVillage.Tick`, `_spawnRatePerDay`, `_maxPopulation`, read): ours come besides that and also into a village that is full for the game, but never beyond 12.
- Is the cloth on a player's arms in the right place, and does it stay out of the own view?
