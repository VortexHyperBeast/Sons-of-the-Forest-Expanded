# storage-solo: BAD

test-run420, commit 29bfb99, core 0.21.4, 2026-12-28 22:58:05 to 23:01:56. 102 steps, 2 failed, 14 skipped, 3.8 min.

## Failed steps
- store place: waited 12 s for the piece to be built in
  ```
  23:01:15 store place
  places by "PlaceLeaningBeamStructureModule" at look 1
  host, 0 guest(s), in the world, at -514 30 1436, clock 12:59, god mode on, health 100
  ```
- store cook: no recipe of two things fits this shelf
  ```
  23:01:43 store cook
  host, 0 guest(s), in a menu or cutscene, view GrabBag, at -515 30 1436, clock 13:03, god mode on, health 100
  ```

## Time per frame, ms (over the limit is a note, not a failure)
| Own average | With stalls | Longest own | Longest with stalls | Over its limit |
|---|---|---|---|---|
| 0.178 | 0.197 | 40.22 | 49.82 | longest over 3 |

## Stutters of our own of 3 ms or more: 4
- 23:01:03 logs: logs of the others 40.7 ms: own 40.2, of it compiling 40.2, waiting 39.0
- 22:59:00 craft from storage: crafting mat 49.8 ms: own 7.8, of it compiling 4.8, waiting 42.0
- 23:00:55 craft from storage: building 4.0 ms: own 4.0, of it compiling 0.4
- 22:58:55 craft from storage: crafting mat 5.0 ms: own 3.3, of it compiling 2.9, waiting 1.7

Pictures (in round.zip only): storage-prompt, storage-logs
