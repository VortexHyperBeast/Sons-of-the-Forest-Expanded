# trade-solo: BAD

test-run420, commit 29bfb99, core 0.21.4, 2026-12-28 22:28:18 to 22:36:02. 116 steps, 6 failed, 14 skipped, 7.7 min.

## Failed steps
- until 60 trade ready: 2613 of 1 sent, until 22, ready, 33.0 m away
  ```
  22:29:11 until 60 trade ready
  host, 0 guest(s), in the world, at -523 44 1498, clock 12:33, god mode on, health 100
  ```
- core trade stare: looks at him
  ```
  22:30:15 core trade stare
  host, 0 guest(s), in the world, at -528 39 1468, clock 12:34, god mode on, health 100
  ```
- until 180 trade ready: 2639 of 1 visits sent, until 23, busy held, has no way, try 3, our own way: 24 points, ends 1.9 m from the goal to -514 31 1444 from -448 28 1392, does nothing, 84.4 m away
  ```
  22:32:12 until 180 trade ready
  host, 0 guest(s), in the world, at -514 31 1444, clock 14:03, god mode on, health 100
  ```
- core peace hit: nobody is near
  ```
  22:35:16 core peace hit
  host, 0 guest(s), in the world, at -514 31 1444, clock 14:04, god mode on, health 100
  ```
- core peace hit: nobody is near
  ```
  22:35:23 core peace hit
  host, 0 guest(s), in the world, at -514 31 1444, clock 14:06, god mode on, health 100
  ```
- until 10 peace is tolerated: here the north-west: Friendly, respect 70, closed for 0 h, rival 4, ally -1
  ```
  22:35:25 until 10 peace is tolerated
  host, 0 guest(s), in the world, at -514 31 1444, clock 14:10, god mode on, health 100
  ```

## Time per frame, ms (over the limit is a note, not a failure)
| Own average | With stalls | Longest own | Longest with stalls | Over its limit |
|---|---|---|---|---|
| 0.266 | 0.275 | 237.32 | 237.99 | average over 0.2, longest over 3 |

## Stutters of our own of 3 ms or more: 11, the longest 5
- 22:31:49 trading: saving 238.0 ms: own 237.3, of it compiling 0.7, waiting 0.7
- 22:30:58 trading: saving 48.4 ms: own 45.0, of it compiling 45.0, waiting 39.5
- 22:29:18 trading: tells the others 15.2 ms: own 15.2, of it compiling 13.6
- 22:30:34 trading: window 5.2 ms: own 5.2, of it compiling 3.9
- 22:28:42 torch: torches of others 4.8 ms: own 4.8

## core.log: INFO (walks|trading):
```
22:29:16 INFO trading: 2613 trades for the north-west, comes to the camp
22:30:58 INFO trading: the north-west got 437:1 for 419:1 (and 1 like it)
22:31:49 INFO trading: the hidden place Bunker Food is on the map
22:31:52 INFO trading: 2638 trades for the north-west, visits the players (and 1 like it)
22:32:24 INFO walks: Carl 2639 led by trading, our own way: 24 points, ends 1.9 m from the goal
```

Pictures (in round.zip only): trade-window, trade-agreed
