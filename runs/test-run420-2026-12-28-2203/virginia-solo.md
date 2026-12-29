# virginia-solo: BAD

test-run420, commit 29bfb99, core 0.21.4, 2026-12-28 22:36:03 to 22:45:54. 126 steps, 11 failed, 8 skipped, 9.8 min.

## Failed steps
- until 90 virginia kills 2: she is not near a player
  ```
  22:36:32 until 90 virginia kills 2
  host, 0 guest(s), in the world, at -519 31 1441, clock 12:35, god mode on, health 100
  ```
- core virginia aims: she is not near a player
  ```
  22:38:04 core virginia aims
  host, 0 guest(s), in the world, at -519 31 1441, clock 12:35, god mode on, health 100
  ```
- spawn MaleCannibal 4: 2 of 4 MaleCannibal appeared near the player; the game refused 0, enemies are on in this world, new further away: none
  ```
  22:38:20 spawn MaleCannibal 4
  host, 0 guest(s), in the world, at -519 31 1441, clock 12:42, god mode on, health 100
  ```
- until 90 virginia kills 4: 3 of 4 killed by her, able to fight, 0 falls today, 8 shots (0 without an action of the game, gun on the target 7 times, at worst body 46 and gun 60 degrees off), 4 hits, 3 kills, 0 shots held back for a friend, pistol 8, shotgun 0, reloaded 1 times
  ```
  22:39:06 until 90 virginia kills 4
  host, 0 guest(s), in the world, at -519 31 1441, clock 13:21, god mode on, health 100
  ```
- spawn HeavyMale 3: 0 of 3 HeavyMaleCannibal appeared near the player; the game refused 0, enemies are on in this world, new further away: none
  ```
  22:40:52 spawn HeavyMale 3
  host, 0 guest(s), in the world, at -519 31 1441, clock 13:27, god mode on, health 100
  ```
- core virginia reloads: 3 shots (0 without an action of the game, gun on the target 3 times, at worst body 2 and gun 30 degrees off), 3 hits, 3 kills, 0 shots held back for a friend, pistol 3, shotgun 0, reloaded 0 times, 0 shots stopped while she reloaded
  ```
  22:41:00 core virginia reloads
  host, 0 guest(s), in the world, at -519 31 1441, clock 13:28, god mode on, health 100
  ```
- core virginia pace: pistol 0.00 s between two shots at one enemy (0 times), shotgun 0.00 s (0), 0.37 s until the first shot at a new enemy (3)
  ```
  22:41:02 core virginia pace
  host, 0 guest(s), in the world, at -519 31 1441, clock 13:28, god mode on, health 100
  ```
- until 60 virginia kills 3: 1 of 3 killed by her, able to fight, 0 falls today, 3 shots (0 without an action of the game, gun on the target 3 times, at worst body 1 and gun 27 degrees off), 2 hits, 1 kills, 2 shots held back for a friend, pistol 2, shotgun 1, reloaded 0 times
  ```
  22:41:41 until 60 virginia kills 3
  host, 0 guest(s), in the world, at -519 31 1441, clock 13:58, god mode on, health 100
  ```
- core virginia pace: pistol 0.82 s between two shots at one enemy (1 times), shotgun 0.00 s (0), 2.88 s until the first shot at a new enemy (2)
  ```
  22:42:45 core virginia pace
  host, 0 guest(s), in the world, at -519 31 1441, clock 13:59, god mode on, health 100
  ```
- until 60 virginia kills 1: 0 of 1 killed by her, able to fight, 0 falls today, 0 shots (0 without an action of the game, gun on the target 0 times, at worst body 0 and gun 0 degrees off), 0 hits, 0 kills, 0 shots held back for a friend, pistol 0, shotgun 0, reloaded 0 times
  ```
  22:43:55 until 60 virginia kills 1
  host, 0 guest(s), in the world, at -519 32 1445, clock 14:38, god mode on, health 100
  ```
- until 6 virginia uneasy: warnings before enemies were here: 0, she is able to fight, 0 falls today
  ```
  22:45:15 until 6 virginia uneasy
  host, 0 guest(s), in the world, at -519 32 1445, clock 14:46, god mode on, health 100
  ```

## Time per frame, ms (over the limit is a note, not a failure)
| Own average | With stalls | Longest own | Longest with stalls | Over its limit |
|---|---|---|---|---|
| 0.194 | 0.196 | 21.21 | 22.97 | longest over 3 |

## Stutters of our own of 3 ms or more: 1
- 22:36:23 virginia: fight 23.0 ms: own 21.2, of it compiling 21.2, waiting 19.9

Pictures (in round.zip only): virginia-order
