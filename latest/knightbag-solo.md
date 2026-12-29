# knightbag-solo: BAD

test-run420, commit 29bfb99, core 0.21.4, 2026-12-28 23:08:56 to 23:11:05. 47 steps, 4 failed, 3 skipped, 2.1 min.

## Failed steps
- knightbag take: FAIL clicked, on the screen at 0.65 -0.80 (0 to 1, a bit more is reached by moving the mouse), seen by the camera False, reacts to the mouse True; in the hand 1, in the inventory 0, on the ground near 0, view World
  ```
  23:09:35 knightbag take
  host, 0 guest(s), in the world, at -433 19 1525, clock 12:12, god mode on, health 100
  ```
- knightbag take: FAIL clicked, on the screen at 0.65 -0.80 (0 to 1, a bit more is reached by moving the mouse), seen by the camera False, reacts to the mouse True; in the hand 1, in the inventory 0, on the ground near 0, view World
  ```
  23:09:46 knightbag take
  host, 0 guest(s), in the world, at -433 19 1525, clock 12:15, god mode on, health 100
  ```
- knightbag take: FAIL clicked, on the screen at 0.65 -0.80 (0 to 1, a bit more is reached by moving the mouse), seen by the camera False, reacts to the mouse True; in the hand 1, in the inventory 0, on the ground near 0, view World
  ```
  23:09:56 knightbag take
  host, 0 guest(s), in the world, at -433 19 1525, clock 12:18, god mode on, health 100
  ```
- knightbag key: the game's window is not in front, so the key was not pressed
  ```
  23:10:51 knightbag key
  host, 0 guest(s), in the world, at -433 19 1525, clock 12:33, god mode on, health 100
  ```

## Time per frame, ms (over the limit is a note, not a failure)
| Own average | With stalls | Longest own | Longest with stalls | Over its limit |
|---|---|---|---|---|
| 0.289 | 0.304 | 136.79 | 182.67 | average over 0.2, longest over 3 |

## Stutters of our own of 3 ms or more: 1
- 23:09:37 knight v in the inventory: looking 182.7 ms: own 136.8, of it compiling 18.0, waiting 45.9

## core.log: INFO knight v
```
23:09:29 INFO knight v: stored in the inventory (and 5 like it)
23:09:36 INFO knight v: is not to be seen in the inventory: InventorySystem/UnusedInventoryLayoutGroups (off)/KnightVLayoutGroup, off, starts on, one to one True, 1 thing(s): off, 0 model(s), 0 collider(s)
23:09:36 INFO knight v: woke its place: InventorySystem/UnusedInventoryLayoutGroups (off)/KnightVLayoutGroup, on, starts on, one to one True, 1 thing(s): off, 0 model(s), 0 collider(s)
23:09:37 INFO knight v: is not to be seen in the inventory: InventorySystem/UnusedInventoryLayoutGroups (off)/KnightVLayoutGroup, on, starts on, one to one True, 1 thing(s): off, 0 model(s), 0 collider(s)
23:09:37 INFO knight v: 2066 other things lie in the inventory
23:09:37 INFO knight v: has a place in the inventory at 0.20 0.00 0.24, 0.30 m to the next thing, look: loaded by the game
23:09:37 INFO knight v: is to be seen in the inventory: loaded by the game (and 2 like it)
23:10:41 INFO knight v: out of the inventory into the hands, because it cannot stay there
23:10:41 INFO knight v: taken out of the inventory
```
