# kidnap-solo: BAD

test-run420, commit 29bfb99, core 0.21.4, 2026-12-28 22:50:05 to 22:52:32. 66 steps, 2 failed, 12 skipped, 2.4 min.

## Failed steps
- until 40 kidnap pulled: Free, tribe -1, camp 0 0, since 0.2 h, guarded False, on the map False, his state Dying, last failed because: the kidnapper did not get to him in time, 10 m left, has no way, try 3, our own way: 9 points, ends 3.2 m from the goal
  ```
  22:50:52 until 40 kidnap pulled
  host, 0 guest(s), in the world, at -513 38 1479, clock 12:25, god mode on, health 100
  ```
- core kidnap held: Free, tribe -1, camp 0 0, since 0.2 h, guarded False, on the map False, his state Dying, last failed because: the kidnapper did not get to him in time, 10 m left, has no way, try 3, our own way: 9 points, ends 3.2 m from the goal
  ```
  22:51:34 core kidnap held
  host, 0 guest(s), in the world, at -513 38 1479, clock 12:26, god mode on, health 100
  ```

## Time per frame, ms (over the limit is a note, not a failure)
| Own average | With stalls | Longest own | Longest with stalls | Over its limit |
|---|---|---|---|---|
| 0.216 | 0.227 | 8.59 | 40.54 | average over 0.2, longest over 3 |

## Stutters of our own of 3 ms or more: 1
- 22:50:49 kidnapping: looks for a chance 8.6 ms: own 8.6, of it compiling 7.4

## core.log: INFO (kelvin|walks|kidnapping):
```
22:50:39 INFO kelvin: order Follow (and 1 like it)
22:50:44 INFO kelvin: Kelvin is down. Stay next to him to help him up.
22:50:44 INFO kelvin: down number 2 today, state Dying
22:50:47 INFO kelvin: Helping Kelvin up... (and 1 like it)
22:50:49 INFO kelvin: Andy 2665 comes to take him to -651 1502
22:50:53 INFO walks: Andy 2665 led by kidnapping, our own way: 9 points, ends 3.2 m from the goal
22:51:14 INFO kelvin: not kidnapped: the kidnapper did not get to him in time, 10 m left, has no way, try 3, our own way: 9 points, ends 3.2 m from the goal
22:51:53 INFO kelvin: Danny 2666 comes to take him to -844 1019
22:51:53 INFO kelvin: Kelvin is being pulled away! Stop them before they are gone.
22:51:57 INFO kelvin: not kidnapped: the kidnapper is dead or gone
22:51:57 INFO kelvin: The one who pulled Kelvin away is dead. Help Kelvin up.
22:52:07 INFO kelvin: Kelvin is up again.
22:52:07 INFO kelvin: helped up, likes that player 70 now
22:52:07 INFO kelvin: lived through a fight, courage 35
22:52:08 INFO kelvin: stood up by the game after 0.3 s
```
