# retest-solo: OK

test-run420, commit 29bfb99, core 0.21.4, 2026-12-28 22:08:20 to 22:17:11. 167 steps, 0 failed, 2 skipped, 8.8 min.

## Time per frame, ms (over the limit is a note, not a failure)
| Own average | With stalls | Longest own | Longest with stalls | Over its limit |
|---|---|---|---|---|
| 0.198 | 0.215 | 21.12 | 26.31 | longest over 3 |
| 0.240 | 0.268 | 14.99 | 55.61 | average over 0.2, longest over 3 |
| 0.226 | 0.243 | 6.11 | 34.37 | average over 0.2, longest over 3 |
| 0.195 | 0.207 | 2.65 | 33.54 |  |

## Stutters of our own of 3 ms or more: 14, the longest 5
- 22:08:28 knight v in the inventory: looking 21.6 ms: own 21.1
- 22:09:30 peace: tells the others 55.6 ms: own 15.0, of it compiling 12.2, waiting 40.6
- 22:08:31 tracking (test console only, not in the sum): inside the game's work 7.8 ms: own 7.8
- 22:09:29 peace: food 7.4 ms: own 7.4, of it compiling 6.5
- 22:09:29 trading: saving 6.3 ms: own 6.3, of it compiling 5.9
