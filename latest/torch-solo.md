# torch-solo: cut off, the game was closed by hand (no crash)

test-run420, commit 29bfb99, core 0.21.4, 2026-12-28 23:27:52 to 23:32:31. 60 steps, 10 failed, 4 skipped, 4.6 min.

## Failed steps
- torch: the torch has no model; burns, model parts 0, light on, intensity 6459, shadows Hard, 5 parts of the lighter hidden, 0 lights of the lighter on, fist found, flame 40 degrees from upright, in the lighter at -0.011 0.018 -0.003 turned 47 246 16; right hand empty, left hand PlasmaLighter, torches owned 1
  ```
  23:28:05 torch
  the lighter (413) was missing, given
  takes it out; right hand empty, left hand Flashlight, torches owned 1
  host, 0 guest(s), in the world, at -464 25 1511, clock 23:17, god mode on, health 160
  ```
- torch right: the torch has no model; burns, model parts 0, light on, intensity 5215.6, shadows Hard, 5 parts of the lighter hidden, 0 lights of the lighter on, fist found, flame 41 degrees from upright, in the lighter at -0.011 0.018 -0.003 turned 47 246 16; right hand empty, left hand PlasmaLighter, torches owned 1
  ```
  23:28:30 torch right
  host, 0 guest(s), in the world, at -464 25 1511, clock 23:37, god mode on, health 160
  ```
- torch with modern axe: the torch has no model; burns, model parts 0, light on, intensity 5672, shadows Hard, 5 parts of the lighter hidden, 0 lights of the lighter on, fist found, flame 41 degrees from upright, in the lighter at -0.011 0.018 -0.003 turned 47 246 16; right hand ModernAxe, left hand PlasmaLighter, torches owned 1
  ```
  23:28:46 torch with modern axe
  ModernAxe (356): 0 -> 1
  host, 0 guest(s), in the world, at -464 25 1511, clock 23:50, god mode on, health 160
  ```
- torch with compact pistol: the torch has no model; burns, model parts 0, light on, intensity 6442.5, shadows Hard, 5 parts of the lighter hidden, 0 lights of the lighter on, fist found, flame 40 degrees from upright, in the lighter at -0.011 0.018 -0.003 turned 47 246 16; right hand CompactPistol, left hand PlasmaLighter, torches owned 1
  ```
  23:29:01 torch with compact pistol
  host, 0 guest(s), in the world, at -464 25 1511, clock 00:02, god mode on, health 160
  ```
- torch bag: the torch has no model; burns, model parts 0, light on, intensity 4531.8, shadows Hard, 5 parts of the lighter hidden, 0 lights of the lighter on, fist found, flame 33 degrees from upright, in the lighter at -0.011 0.018 -0.003 turned 47 246 16; right hand CompactPistol, left hand PlasmaLighter, torches owned 1
  ```
  23:29:14 torch bag
  host, 0 guest(s), in the world, at -464 25 1511, clock 00:15, god mode on, health 160
  ```
- torch swim: the torch has no model; burns, model parts 0, light on, intensity 5899.1, shadows Hard, 5 parts of the lighter hidden, 0 lights of the lighter on, fist found, flame 33 degrees from upright, in the lighter at -0.011 0.018 -0.003 turned 47 246 16; right hand CompactPistol, left hand PlasmaLighter, torches owned 1
  ```
  23:29:32 torch swim
  in water True, under water False, torch: INFO wanted True, burns, model parts 0, light on, intensity 6378.2, shadows Hard, 5 parts of the lighter hidden, 0 lights of the lighter on, fist found, flame 28 degrees from upright, in the lighter at -0.011 0.018 -0.003 turned 47 246 16; right hand empty, l ...
  busy False, RightHand CompactPistol, LeftHand PlasmaLighter, swims False, sits False, locked False/False, on the ground True, view World
  host, 0 guest(s), in the world, at -464 25 1511, clock 00:41, god mode on, health 160
  ```
- torch dip: the torch has no model; burns, model parts 0, light on, intensity 4726.9, shadows Hard, 5 parts of the lighter hidden, 0 lights of the lighter on, fist found, flame 33 degrees from upright, in the lighter at -0.011 0.018 -0.003 turned 47 246 16; right hand CompactPistol, left hand PlasmaLighter, torches owned 1
  ```
  23:30:05 torch dip
  in water True, under water False, torch: INFO wanted True, not held; right hand empty, left hand empty, torches owned 1; players with a torch: , drawn 0; INFO busy True, LeftHand nothing waits for PlasmaLighter, swims True, sits False, locked False/False, on the ground False, view World
  busy False, RightHand CompactPistol, LeftHand PlasmaLighter, swims False, sits False, locked False/False, on the ground True, view World
  host, 0 guest(s), in the world, at -464 25 1511, clock 01:03, god mode on, health 160
  ```
- torch hang: busy True, RightHand CompactPistol, LeftHand PlasmaLighter waits for PlasmaLighter, swims False, sits False, locked False/False, on the ground True, view World
  ```
  23:30:31 torch hang
  host, 0 guest(s), in the world, at -464 25 1511, clock 01:20, god mode on, health 160
  ```
- torch: the torch has no model; burns, model parts 0, light on, intensity 5727.9, shadows Hard, 5 parts of the lighter hidden, 0 lights of the lighter on, fist found, flame 36 degrees from upright, in the lighter at -0.011 0.018 -0.003 turned 47 246 16; right hand empty, left hand PlasmaLighter, torches owned 1
  ```
  23:31:25 torch
  takes it out; right hand empty, left hand empty, torches owned 1
  host, 0 guest(s), in the world, at -464 25 1511, clock 01:56, god mode on, health 160
  ```
- wait 90: the game is gone

## Last lines of console.log
```
23:31:23 INFO is free again
23:31:23 PASS free
23:31:25 INFO start: torch
23:31:25 INFO takes it out; right hand empty, left hand empty, torches owned 1
23:31:37 INFO host, 0 guest(s), in the world, at -464 25 1511, clock 01:56, god mode on, health 160
23:31:37 FAIL torch: the torch has no model; burns, model parts 0, light on, intensity 5727.9, shadows Hard, 5 parts of the lighter hidden, 0 lights of the lighter on, fist found, flame 36 degrees from upright, in the lighter at -0.011 0.018 -0.003 turned 47 246 16; right hand empty, left hand Plasm ...
23:31:38 INFO start: core torch owned 1
23:31:38 INFO right hand empty, left hand PlasmaLighter, torches owned 1
23:31:38 PASS core torch owned 1
23:31:40 INFO start: wait 90
```

## Last lines of core.log
```
23:30:43 INFO long frame, hands: 129.3 ms: own 128.7, waiting 0.6
23:30:56 INFO hands: busy because the player is tied up: busy True, RightHand CompactPistol, LeftHand PlasmaLighter waits for PlasmaLighter, swims False, sits False, locked False/False, on the ground True, view World
23:30:56 INFO long frame, hands: 112.4 ms: own 112.0
23:31:09 INFO hands: busy because the player is tied up: busy True, RightHand CompactPistol, LeftHand PlasmaLighter waits for PlasmaLighter, swims False, sits False, locked False/False, on the ground True, view World
23:31:09 INFO long frame, hands: 114.0 ms: own 113.9
23:31:22 INFO hands: busy because the player is tied up: busy True, LeftHand nothing waits for PlasmaLighter, swims False, sits False, locked False/False, on the ground True, view World
23:31:22 INFO long frame, hands: 122.9 ms: own 122.5
23:31:25 INFO long frame, torch: own torch 2.6 ms: own 2.6
23:32:13 INFO long frame, items: 1.2 ms: own 0.9
23:32:15 INFO long frame, carts: prompt 1.1 ms: own 1.0
```

## Stutters of our own of 3 ms or more: 10, the longest 5
- 23:30:43 hands: 129.3 ms: own 128.7, waiting 0.6
- 23:31:22 hands: 122.9 ms: own 122.5
- 23:31:09 hands: 114.0 ms: own 113.9
- 23:30:56 hands: 112.4 ms: own 112.0
- 23:29:40 kelvin: inside the game's work 63.9 ms: own 63.9

## core.log: INFO hands:
```
23:30:43 INFO hands: busy because the player is tied up: busy True, RightHand CompactPistol, LeftHand PlasmaLighter waits for PlasmaLighter, swims False, sits False, locked False/False, on the ground True, view World (and 2 like it)
23:31:22 INFO hands: busy because the player is tied up: busy True, LeftHand nothing waits for PlasmaLighter, swims False, sits False, locked False/False, on the ground True, view World
```
