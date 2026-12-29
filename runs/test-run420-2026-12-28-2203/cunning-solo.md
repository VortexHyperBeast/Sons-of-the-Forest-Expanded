# cunning-solo: BAD

test-run420, commit 29bfb99, core 0.21.4, 2026-12-28 22:52:33 to 22:58:04. 73 steps, 2 failed, 8 skipped, 5.5 min.

## Failed steps
- until 40 hunters points 2: Brutal, tribe here 1 expects None, led now 0, searches 1, places looked at 0, found again 0, stuck 0, ways around 0, walls 0, hid 0, energy saved 0; last without a searcher: 1 known, near 1, free 0, know where a player is 0; hiding: 1 in the fight, 0 wait and expect shots, 0 of them too close, 0 without a tree
  ```
  22:53:24 until 40 hunters points 2
  host, 0 guest(s), in the world, at -516 31 1417, clock 12:27, god mode on, health 100
  ```
- until 150 scouts walls: Leaves, near, stop 7 of 6, walls seen 0, weakest 0.00, tribe -1 knows a place until -14 h, next in 71 h, raiders 0, sent to walls 0; last: he leaves, he saw no wall
  ```
  22:55:15 until 150 scouts walls
  host, 0 guest(s), in the world, at -518 31 1418, clock 13:33, god mode on, health 100
  ```

## Time per frame, ms (over the limit is a note, not a failure)
| Own average | With stalls | Longest own | Longest with stalls | Over its limit |
|---|---|---|---|---|
| 0.216 | 0.225 | 11.58 | 51.29 | average over 0.2, longest over 3 |

## Stutters of our own of 3 ms or more: 3
- 22:55:10 scouts: a scout 51.3 ms: own 11.6, of it compiling 0.2, waiting 39.7
- 22:54:11 items: 15.6 ms: own 6.4, mods' memory clean-up 9.3, waiting 3.4
- 22:55:06 items: 3.2 ms: own 3.2

## core.log: INFO (hunters|scouts|walks):
```
22:53:23 INFO hunters: 3 look for a player, last seen at -518 1476
22:53:28 INFO walks: Eddy 2669 led by hunters, our own way: 5 points, ends 11.7 m from the goal (and 2 like it)
22:53:28 INFO walks: Billy 2667 led by hunters, our own way: 7 points, ends 6.8 m from the goal (and 3 like it)
22:53:28 INFO walks: Danny 2668 led by hunters, our own way: 4 points, ends 7.8 m from the goal
22:53:39 INFO walks: Danny 2668 led by hunters, our own way: none, 
22:54:16 INFO hunters: Billy 2698 hides behind a tree
22:54:56 INFO hunters: Billy 2708 is stuck and goes around
22:55:09 INFO scouts: The tribe in the north-west sent 2709, he starts 59 m away
22:55:15 INFO walks: Carl 2709 led by scouts, our own way: 2 points, ends 6.2 m from the goal (and 5 like it)
22:56:37 INFO scouts: he leaves, he saw no wall
22:57:48 INFO scouts: he is dead
```

Pictures (in round.zip only): hunters-hide at MaleCannibal, scout at MaleCannibal
