# Higher limit for loose logs, sticks, rocks, bones, fish (paused 2026-12-25)

Status: research only. No mod code yet, nothing run in the game.

## Wanted
- Host setting per type with a safe maximum (default safe for weak PCs, adjustable higher).
- Only if performance drops at most slightly: compare frame time (ms) at the same spot, game's limit vs higher, items near and far, repeated. Let far items rest if that helps.
- Check guest network load, save size and load time.
- Console commands: scatter N items, count by type, frame times over a period. Solo script, then short co-op script.
- Own code only (the Nexus mod that gave the idea forbids reuse).

## Found so far (names only, from `[api]`; behaviour not confirmed)
- Most likely: `Sons.Gameplay.SpawnedObjectManager`, nested `SpawnedObjectList._maxSpawned`, `OnObjectDespawn`.
- Also possible: `DropItem.ShouldDespawn`, `CoopDynamicPickUp` (`_hasLifeTime`, `_lifeTimeSeconds`, `CancelDespawn`), `PathologicalGames.PrefabPool.IsMaxInstancesReached`, `Sons.Gameplay.VirtualPickup._shouldDespawn`.

## Next
1. Push with `[api]` (`tools/api-lookup.txt` is set for it); add the methods that use `_maxSpawned` to `tools/calls-lookup.txt`.
2. Write the feature (`IFeature`), the commands and the scripts.
3. Add the commit under "READY TO MERGE" in project memory and tell the thread that makes the combined build.

`ApiDump` now also takes `members <regex>` lines.
