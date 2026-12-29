# gyro-solo: BAD

test-run420, commit 29bfb99, core 0.21.4, 2026-12-28 23:47:28 to 23:51:07. 105 steps, 3 failed, 21 skipped, 3.6 min.

## Failed steps
- core gyro sit fly: somebody sits there
  ```
  23:50:49 core gyro sit fly
  host, 0 guest(s), in the world, at -794 328 824, clock 12:59, god mode on, health 100
  ```
- core gyro damage 40: only the host, and only while it is parked
  ```
  23:50:50 core gyro damage 40
  host, 0 guest(s), in the world, at -782 330 869, clock 12:59, god mode on, health 100
  ```
- core gyro down: somebody uses it
  ```
  23:50:52 core gyro down
  host, 0 guest(s), in the world, at -771 332 916, clock 13:00, god mode on, health 100
  ```

## Time per frame, ms (over the limit is a note, not a failure)
| Own average | With stalls | Longest own | Longest with stalls | Over its limit |
|---|---|---|---|---|
| 0.430 | 0.469 | 37.39 | 47.59 | average over 0.2, longest over 3 |
| 0.445 | 0.484 | 37.39 | 47.59 | average over 0.2, longest over 3 |

## Stutters of our own of 3 ms or more: 7, the longest 5
- 23:49:20 gyrocopter: 47.6 ms: own 37.4, of it compiling 37.4, waiting 28.9
- 23:48:19 gyrocopter: 23.6 ms: own 11.8, of it compiling 11.8, waiting 15.7
- 23:49:42 gyrocopter: 17.2 ms: own 10.5, of it compiling 10.5, waiting 8.2
- 23:49:52 gyrocopter: 15.2 ms: own 9.2, of it compiling 9.2, waiting 7.3
- 23:49:42 gyrocopter: 20.3 ms: own 4.4, waiting 15.9

Pictures (in round.zip only): gyro-page, gyro-outline-book, gyro-outline, gyro-half, gyro-built, gyro-passenger, gyro-pilot, gyro-flying
