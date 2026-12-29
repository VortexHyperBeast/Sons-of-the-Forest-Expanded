# goggles-solo: cut off, the game was closed by hand (no crash)

test-run420, commit 29bfb99, core 0.21.4, 2026-12-28 23:34:34 to 23:38:13. 81 steps, 2 failed, 10 skipped, 3.6 min.

## Failed steps
- frames turns 1 goggles dark off or goggles dark on: "goggles dark on" takes 2.04 ms more per frame than "goggles dark off" (limit 1.0): 24.32 24.31 28.84 26.46 against 22.82 24.02 24.19 24.72
  ```
  23:36:31 frames turns 1 goggles dark off or goggles dark on
  worn True, ours on, night vision, edge 100, brightness 4 (exposure 2.0, the game's 0.0), lamp off, under the ground False, switched 0 times; heat by paint, like the game's RainBow (Instance), 0 warm ones, 0 parts, drawn now False, layers 
  worn True, ours on, night vision, edge 100, brightness 4 (exposure 2.0, the game's 0.0), lamp off, under the ground False, switched 0 times; heat by paint, like the game's RainBow (Instance), 0 warm ones, 0 parts, drawn now False, layers 
  worn True, ours on, night vision, edge 100, brightness 4 (exposure 2.0, the game's 0.0), lamp on, under the ground False, switched 0 times; heat by paint, like the game's RainBow (Instance), 0 warm ones, 0 parts, drawn now False, layers 
  worn True, ours on, night vision, edge 100, brightness 4 (exposure 2.0, the game's 0.0), lamp on, under the ground False, switched 0 times; heat by paint, like the game's RainBow (Instance), 0 warm ones, 0 parts, drawn now False, layers 
  host, 0 guest(s), in the world, at -210 385 -3, clock 01:26, god mode on, health 100
  ```
- frames turns 2 goggles mode night or goggles mode thermal: the game is gone

## Last lines of console.log
```
23:38:00 INFO thermal
23:38:00 PASS core goggles mode thermal
23:38:02 INFO start: enemies ahead 10 25 50
23:38:03 INFO Billy 2189 9 m, Combat, 100 health, Andy 2187 24 m, Combat, 100 health, Eddy 2188 51 m, World, 100 health; 2 hidden behind something, the player turned by 0 degrees
23:38:03 PASS enemies ahead 10 25 50
23:38:05 INFO start: wait 1
23:38:06 PASS wait 1
23:38:07 INFO start: core goggles status
23:38:07 INFO worn True, ours on, thermal, edge 100, brightness 4 (exposure 2.0, the game's 0.0), lamp off, under the ground False, switched 0 times; heat by paint, like the game's RainBow (Instance), 8 warm ones, 379 parts, drawn now True, layers 0 Default
23:38:07 PASS core goggles status
```

## Last lines of core.log
```
23:35:13 INFO goggles: IndirectLightingController, active True: indirectDiffuseLightingMultiplier 0,0008 (True)
23:35:13 INFO goggles: the game's edge: Outline, Image, 1366 x 768
23:35:13 INFO goggles: the game's edge: LeftPad, Image, 0 x 1080
23:35:13 INFO goggles: the game's edge: RightPad, Image, 0 x 1080
23:35:55 INFO long frame, diving gear: 49.1 ms: own 7.8, mods' memory clean-up 7.5, waiting 41.2
23:36:20 INFO long frame, character log: characters 1.6 ms: own 1.6, of it compiling 1.4
23:37:24 INFO long frame, character log: characters 1.3 ms: own 0.5, waiting 0.8
23:37:32 INFO long frame, goggles: warm ones 40.4 ms: own 1.3, waiting 39.1
23:38:04 INFO long frame, goggles: warm ones 1.1 ms: own 1.1, of it compiling 0.8
23:38:06 INFO long frame, bears: the bears of the island 15.9 ms: own 0.7, mods' memory clean-up 15.1
```

## Stutters of our own of 3 ms or more: 1
- 23:35:55 diving gear: 49.1 ms: own 7.8, mods' memory clean-up 7.5, waiting 41.2

## console.log: frames (turns|compare)|ms (more|less) per frame
```
23:35:35 PASS frames compare without again 5
23:35:57 PASS frames compare again off 1.5
23:37:11 FAIL frames turns 1 goggles dark off or goggles dark on: "goggles dark on" takes 2.04 ms more per frame than "goggles dark off" (limit 1.0): 24.32 24.31 28.84 26.46 against 22.82 24.02 24.19 24.72
```

Pictures (in round.zip only): 1-night-without, 2-game-goggles, 3-our-goggles, 4-with-lamp, 7-thermal, 8-thermal-glow, 9-thermal-strong, 10-night-enemies
