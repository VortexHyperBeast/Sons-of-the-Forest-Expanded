# view-solo: BAD

test-run420, commit 29bfb99, core 0.21.4, 2026-12-29 00:25:10 to 00:30:19. 68 steps, 1 failed, 1 skipped, 5.1 min.

## Failed steps
- base away 1000: the player is 300 m away from the target
  ```
  00:28:32 base away 1000
  free view of the building
  host, 0 guest(s), in the world, at -421 13 2323, clock 13:00, god mode on, health 100
  ```

## Time per frame, ms (over the limit is a note, not a failure)
| Own average | With stalls | Longest own | Longest with stalls | Over its limit |
|---|---|---|---|---|
| 0.221 | 0.245 | 3.66 | 48.74 | average over 0.2, longest over 3 |
| 0.214 | 0.234 | 3.66 | 48.74 | average over 0.2, longest over 3 |

## Stutters of our own of 3 ms or more: 1
- 00:26:51 view distance: looking for pieces 47.3 ms: own 3.7, waiting 43.6
