# creatures-solo: BAD

test-run420, commit 29bfb99, core 0.21.4, 2026-12-29 00:08:28 to 00:14:07. 98 steps, 3 failed, 33 skipped, 5.6 min.

## Failed steps
- core bears stands: no bear on the stage; 6 homes, 6 bears, 1 of them near a player and with a body, the nearest 9182 Calm 49.7 m away, health 380 of 380, size 0.72; roars 0, blows 0, charges 0, hit me 0, hit cannibals 0, cannibals fled 0 and fought 0, hunts 0; last: bear 9182 is near, temper 0.27, health 380
  ```
  00:09:20 core bears stands
  host, 0 guest(s), in the world, at -419 14 1611, clock 12:14, god mode on, health 100
  ```
- until 40 walks probed: along the island's paths, as the game does it: 0.0 of 20 m nearer, never had a way, has no way; straight: 0.0 of 20 m nearer, never had a way, has no way; straight, may end anywhere: 0.0 of 18 m nearer, never had a way, has no way, try 2; our own way: 0.0 of 25 m nearer, had a way, has no way, 1 times ended by FindPathFailed, try 3, our own way: 13 points, ends 0.8 m from th
  ```
  00:11:01 until 40 walks probed
  host, 0 guest(s), in the world, at -425 14 1610, clock 12:56, god mode on, health 100
  ```
- until 80 ziplines rode: 1 ropes, 1 can be ridden (36 m in 9.1 s), now Danny 9192 Goes 0 m, Andy 9191 Goes 0 m; sent 8, jumped on 0, arrived 0, fell off 0, gave up 6; last: Andy 9191 goes to a zipline of 36 m, 19 m away
  ```
  00:11:53 until 80 ziplines rode
  host, 0 guest(s), in the world, at -425 14 1610, clock 13:24, god mode on, health 100
  ```

## Time per frame, ms (over the limit is a note, not a failure)
| Own average | With stalls | Longest own | Longest with stalls | Over its limit |
|---|---|---|---|---|
| 0.329 | 0.380 | 13.92 | 70.56 | average over 0.2, longest over 3 |
| 0.251 | 0.288 | 50.94 | 70.56 | average over 0.2, longest over 3 |
| 0.258 | 0.293 | 50.94 | 70.56 | average over 0.2, longest over 3 |

## Stutters of our own of 3 ms or more: 11, the longest 5
- 00:11:50 ziplines: who takes one 54.8 ms: own 50.9, of it compiling 50.9, waiting 47.9
- 00:09:08 bears: the bears of the island 70.6 ms: own 13.9, of it compiling 11.8, waiting 56.6
- 00:11:46 ziplines: which ropes 10.5 ms: own 9.1, of it compiling 4.5, waiting 1.4
- 00:11:14 ziplines: inside the game's work 65.6 ms: own 8.3, waiting 57.3
- 00:09:30 bears: cannibals near a bear 6.1 ms: own 5.7, of it compiling 4.0

## core.log: INFO (walks|ziplines):
```
00:10:59 INFO walks: the island's paths: direct below 10 m, at most 35 m to a path, at least 8 m on it; Billy passes through: 0.0 h
00:11:04 INFO walks: probe along the island's paths, as the game does it: 0.0 of 20 m nearer, never had a way, has no way
00:11:09 INFO walks: probe straight: 0.0 of 20 m nearer, never had a way, has no way
00:11:14 INFO walks: probe straight, may end anywhere: 0.0 of 18 m nearer, never had a way, has no way, try 2
00:11:14 INFO walks: Billy 9190 led by probe, our own way: 13 points, ends 0.8 m from the goal
00:11:14 INFO walks: Billy 9190 led by probe: ended by FindPathFailed
00:11:19 INFO walks: probe our own way: 0.0 of 25 m nearer, had a way, has no way, 1 times ended by FindPathFailed, try 3, our own way: 13 points, ends 0.8 m from the goal
00:11:24 INFO walks: probe straight, free to do something else: -9.4 of 24 m nearer, had a way, walks
00:11:50 INFO ziplines: Andy 9191 goes to a zipline of 36 m, 7 m away (and 3 like it)
00:11:52 INFO ziplines: Danny 9192 goes to a zipline of 36 m, 9 m away (and 2 like it)
00:11:56 INFO walks: Danny 9192 led by ziplines, our own way: none,  (and 1 like it)
00:11:57 INFO walks: Andy 9191 led by ziplines, our own way: 2 points, ends 4.7 m from the goal (and 2 like it)
00:11:57 INFO walks: Andy 9191 led by ziplines: ended by FindPathFailed (and 2 like it)
00:12:10 INFO ziplines: Andy 9191 did not reach the rope, 7 m left, has no way, 7 times ended by FindPathFailed, try 3, our own way: 2 points, ends 4.7 m from the goal (and 1 like it)
00:12:12 INFO ziplines: Billy 9193 goes to a zipline of 36 m, 14 m away
00:12:12 INFO ziplines: Danny 9192 did not reach the rope, 9 m left, has no way, try 3, our own way: none,  (and 1 like it)
00:12:16 INFO walks: Billy 9193 led by ziplines, our own way: 4 points, ends 4.7 m from the goal
00:12:16 INFO walks: Billy 9193 led by ziplines: ended by FindPathFailed
00:12:19 INFO walks: Andy 9191 led by ziplines, our own way: none, 
00:12:32 INFO ziplines: Billy 9193 did not reach the rope, 14 m left, has no way, 8 times ended by FindPathFailed, try 3, our own way: 4 points, ends 4.7 m from the goal
... and 5 other lines
```

Pictures (in round.zip only): bear-dead at Moose
