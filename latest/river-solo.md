# river-solo: BAD

test-run420, commit 29bfb99, core 0.21.4, 2026-12-29 00:06:11 to 00:06:50. 38 steps, 3 failed, 19 skipped, 0.6 min.

## Failed steps
- river: no river here is deep enough for 20 m: this says nothing about the logs
  ```
  00:06:28 river
  10 places in rivers, 0 of them long enough; 221 waters, left out: 61499 flat, 138 steep, 128 too shallow or too deep
  river "_LakePZone_NavCut-163", slope 0.024, 0.9 m deep, flows on for 4 m at 1561 78 235
  host, 0 guest(s), in the world, at -749 83 965, clock 12:04, god mode on, health 100
  ```
- river: no river here is deep enough for 20 m: this says nothing about the logs
  ```
  00:06:36 river
  10 places in rivers, 0 of them long enough; 221 waters, left out: 61499 flat, 138 steep, 128 too shallow or too deep
  river "_LakePZone_NavCut-163", slope 0.024, 0.9 m deep, flows on for 4 m at 1561 78 235
  host, 0 guest(s), in the world, at -749 83 965, clock 12:06, god mode on, health 100
  ```
- river: no river here is deep enough for 20 m: this says nothing about the logs
  ```
  00:06:42 river
  10 places in rivers, 0 of them long enough; 221 waters, left out: 61499 flat, 138 steep, 128 too shallow or too deep
  river "_LakePZone_NavCut-163", slope 0.024, 0.9 m deep, flows on for 4 m at 1561 78 235
  host, 0 guest(s), in the world, at -749 83 965, clock 12:08, god mode on, health 100
  ```

## Time per frame, ms (over the limit is a note, not a failure)
| Own average | With stalls | Longest own | Longest with stalls | Over its limit |
|---|---|---|---|---|
| 0.302 | 0.302 | 0.66 | 0.66 | average over 0.2 |

## console.log: logs in the water|river
```
00:06:22 INFO logs in rivers: Off
00:06:22 PASS core river off
00:06:24 INFO logs are followed also when the rivers are as in the game
00:06:24 PASS core river watch
00:06:29 INFO 10 places in rivers, 0 of them long enough; 221 waters, left out: 61499 flat, 138 steep, 128 too shallow or too deep (and 2 like it)
00:06:29 INFO river "_LakePZone_NavCut-163", slope 0.024, 0.9 m deep, flows on for 4 m at 1561 78 235 (and 2 like it)
00:06:29 FAIL river: no river here is deep enough for 20 m: this says nothing about the logs (and 2 like it)
00:06:32 INFO logs in rivers: Fast (and 1 like it)
00:06:32 PASS core river fast (and 1 like it)
00:06:38 INFO logs in rivers: Faster
00:06:38 PASS core river faster
```
