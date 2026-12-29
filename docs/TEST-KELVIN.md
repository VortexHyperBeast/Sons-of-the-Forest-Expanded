# Kelvin, kidnapping, cunning cannibals (step 9)

One PC, a new world: `console host alone`, then `console run kelvin-solo.txt` (8 minutes), `kidnap-solo.txt` (6), `cunning-solo.txt` (12); all three are part of `console round`. In co-op only when that works: `kelvin-host.txt` and `kelvin-guest.txt` together. After the round of test-run352 all three were changed; send the lines `walks:`, `kelvin:`, `hunters:`, `scouts:` of `core.log`.

## `kelvin-solo`
| Part | Right when |
|---|---|
| 1 | he walks to a pretended player and helps for about 20 s |
| 2 | brave and enemies near: he pulls first, then helps |
| 3 | not brave: he breaks it off when they come close |
| 4 | knocked down he lies, is not dead, and stands up after 5 s of help |
| 5 | the list runs, goes on, ends; the same with the buttons of the window |
| 6 | `trees`: at least one spared when trees stand at the house; he looks after the base |

`jobs add storage` or `rest` FAIL: the names are others, see the lines `kelvin can:` in `core.log`.

## `kidnap-solo`
| Part | Right when |
|---|---|
| 1 | one of them pulls him away, he is held, the mark is on the map |
| 2 | he sits in the camp, guards came, 5 s next to him free him, he stands up |
| 3 | the one who pulls dies: Kelvin is dropped and can be helped up |

## `cunning-solo`
| Part | Right when |
|---|---|
| 1 | after the player is suddenly gone somebody looks at two places at least |
| 2 | somebody goes behind a tree and gets there (FAIL without trees within 14 m) |
| 3 | they get energy back for dodging (`tired` takes it away first; FAIL there names their stats) |
| 4 | somebody goes around, or for a wall |
| 5 | a scout walks around the house, sees a wall, gets home; raiders go for that wall |

`virginia-solo` also checks that she warns of enemies about 60 m away, and the "hold fire" order:
- `virginia order prompt`: the line is there when the player looks at her from close by. `order press` goes the way of the key.
- `virginia holds`: PASS only when an enemy she would have shot at was near for a while and she fired no shot. After the second `order press` she must kill one.
- `virginia pace`: the time between her shots; PASS when the middle is at most 0.9 s at one enemy (pistol) and 1.3 s until the first shot at the next one. The shotgun is only shown.
- `virginia slow` after `virginia trust new`: PASS when somebody who does not know the players is as slow as before (at least 0.95 s and 2 s); `virginia liked`: her real trust is full after `follow virginia`; `trust real` ends the test's value.
- `virginia reloads`: PASS when she reloaded at least once; "shots stopped while she reloaded" should stay near 0. `virginia tally` shows her kills next to all others. By hand: does the reload look right, does a guest see the gun go down?
- `virginia here`: within 20 m of a player, says what she does. `virginia aim body`, `virginia unhurt on`: tests only, so that one enemy takes several shots and she lasts until she has reloaded. `virginia near`, `virginia far`: enemies 5 to 8 m or 22 to 34 m away, where she can shoot at them.
- `core.log`: "virginia: no shot: ..." every 2 s with an enemy near says why, "steps aside" and "comes closer" when something is in her way.
- `virginia fit`: tests only: up, healthy, not afraid, no falls today. Before every part that needs her in a fight.
- `virginia guns`: PASS when she used both guns, the shotgun near and the pistol far.
- `virginia-death-solo` (last part of the first world): enemies and falls never kill her, nor do a few hits or hits in a fight; 4 hits of a player on the ground do. By hand: hit her with an axe on the ground, a message warns after the first hit; save, load: she is still dead. Then the same as a guest.
- Co-op: `virginia-host.txt` and `virginia-guest.txt` together: the guest tells her to hold, the host lets her shoot, both see the same order.
- By hand: H and both sticks (Kelvin's list must not open while looking at her); the order is still there after saving and loading, with the message "Virginia still holds her fire."

## Pictures
`kelvin-helps`: he sits next to the place, not in the ground. `kelvin-pulls`, `kidnap-pulls`: Kelvin (the second time lying) behind the one who walks, not floating. `kelvin-window`: names readable, not cut off, eight rows on each side at most. `kidnap-prisoner`: sits on the ground in a camp. `hunters-hide`, `scout`, `raid-wall`: only to look at.

## Only by hand
- A real revive in co-op, seen from both sides; the pulled player's camera.
- The window with a mouse and a gamepad (both sticks); Esc must not open the game's menu.
- Is Kelvin too brave too soon? Are searchers and scouts fair?
- Save and load with a prisoner, a list and courage: `core kidnap status`, `core kelvin status` say the same as before.
