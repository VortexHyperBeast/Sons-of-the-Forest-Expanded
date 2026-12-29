# save-solo: OK

test-run420, commit 29bfb99, core 0.21.4, 2026-12-28 23:01:57 to 23:03:36. 35 steps, 0 failed, 0 skipped, 1.6 min.

## Errors in core.log
```
FAIL save for everyone: host Saved, asked 1x, pretended Failed (only a test), asked 2x
```

## Time per frame, ms (over the limit is a note, not a failure)
| Own average | With stalls | Longest own | Longest with stalls | Over its limit |
|---|---|---|---|---|
| 0.199 | 0.231 | 42.60 | 61.25 | longest over 3 |

## Stutters of our own of 3 ms or more: 2
- 23:02:13 save for everyone: takes a new slot 61.3 ms: own 13.0, of it compiling 6.2, waiting 48.3
- 23:02:15 save for everyone: waits for the others 4.7 ms: own 4.7, of it compiling 2.1

## console.log: the game wrote a world in
```
23:02:15 INFO the game wrote a world in 792 ms: data and file 587, copy of the old save 0, picture 151, the rest 53 (and 3 like it)
```

Pictures (in round.zip only): save-done
