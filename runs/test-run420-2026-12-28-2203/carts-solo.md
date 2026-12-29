# carts-solo: OK

test-run420, commit 29bfb99, core 0.21.4, 2026-12-28 23:43:36 to 23:47:27. 108 steps, 0 failed, 2 skipped, 3.8 min.

## Time per frame, ms (over the limit is a note, not a failure)
| Own average | With stalls | Longest own | Longest with stalls | Over its limit |
|---|---|---|---|---|
| 0.279 | 0.302 | 43.81 | 45.92 | average over 0.2, longest over 3 |
| 0.278 | 0.298 | 43.81 | 45.92 | average over 0.2, longest over 3 |

## Stutters of our own of 3 ms or more: 7, the longest 5
- 23:46:09 carts: prompt 45.9 ms: own 43.8, of it compiling 43.8, waiting 39.6
- 23:44:42 character log: characters 42.8 ms: own 18.0, waiting 24.8
- 23:46:43 character log: characters 37.1 ms: own 15.9, waiting 21.2
- 23:43:54 carts: prompt 25.1 ms: own 9.8, of it compiling 9.8, waiting 17.2
- 23:44:26 carts: prompt 33.9 ms: own 8.1, of it compiling 6.7, waiting 25.8

Pictures (in round.zip only): carts-golf-empty, carts-golf-logs, carts-cargo, carts-window, carts-towing
