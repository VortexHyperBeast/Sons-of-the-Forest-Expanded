# kelvin-solo: BAD

test-run420, commit 29bfb99, core 0.21.4, 2026-12-28 22:45:56 to 22:50:04. 97 steps, 1 failed, 4 skipped, 4.1 min.

## Failed steps
- until 20 kelvin aids helps: first aid Walks 0 %, 12,0 m from the patient
  ```
  22:46:30 until 20 kelvin aids helps
  host, 0 guest(s), in the world, at -514 31 1442, clock 12:15, god mode on, health 100
  ```

## Time per frame, ms (over the limit is a note, not a failure)
| Own average | With stalls | Longest own | Longest with stalls | Over its limit |
|---|---|---|---|---|
| 0.233 | 0.252 | 36.02 | 49.77 | average over 0.2, longest over 3 |

## Stutters of our own of 3 ms or more: 4
- 22:49:40 kelvin: work 37.1 ms: own 36.0, waiting 1.1
- 22:47:23 hunters: habits 8.5 ms: own 8.5, of it compiling 7.4
- 22:49:26 view distance: looking for pieces 6.6 ms: own 4.1, of it compiling 3.6, waiting 2.5
- 22:48:00 carts: prompt 12.0 ms: own 3.0, mods' memory clean-up 9.0, waiting 1.3

## core.log: INFO (kelvin|walks):
```
22:46:25 INFO kelvin: order Follow (and 5 like it)
22:46:29 INFO kelvin: Kelvin comes to help. He needs a while. (and 2 like it)
22:46:33 INFO walks: Robby 2135 led by kelvin, our own way: 6 points, ends 0.4 m from the goal (and 1 like it)
22:47:03 INFO kelvin: Walks to Drags, 1.0 m, nearest enemy 13 m, done 0 %
22:47:24 INFO kelvin: Drags to Helps, 1.1 m, nearest enemy 27 m, done 0 %
22:47:25 INFO kelvin: lived through a fight, courage 82 (and 1 like it)
22:47:46 INFO kelvin: Helps to None, 1.4 m, nearest enemy 999 m, done 0 % (and 1 like it)
22:47:46 INFO kelvin: helped the pretended player up
22:48:00 INFO kelvin: Walks to Helps, 0.9 m, nearest enemy 999 m, done 0 %
22:48:04 INFO kelvin: does not go to help: he rests after he was stopped
22:48:09 INFO kelvin: does not go to help: an enemy is 1 m from the player and he is not brave enough
22:48:19 INFO kelvin: Kelvin is down. Stay next to him to help him up.
22:48:19 INFO kelvin: down number 1 today, state Dying
22:48:22 INFO kelvin: Helping Kelvin up...
22:48:28 INFO kelvin: Kelvin is up again.
22:48:28 INFO kelvin: helped up, likes that player 60 now
22:48:28 INFO kelvin: stood up by the game after 0.3 s
22:48:43 INFO kelvin: order Get
22:48:53 INFO kelvin: done with 1.0.3 after 11 s (and 1 like it)
22:48:53 INFO kelvin: order TakeBreak (and 1 like it)
... and 3 other lines
```

Pictures (in round.zip only): kelvin-pulls at Robby, kelvin-window
