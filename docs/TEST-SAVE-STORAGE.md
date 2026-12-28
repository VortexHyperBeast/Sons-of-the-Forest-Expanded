# Save for everyone, craft from storage (step 10)

One PC, a new world: `console host alone`, then `console run storage-solo.txt` (11 minutes) and `console run save-solo.txt` (4); both are part of `console round`. In co-op only when that works: `storage-host.txt` with `storage-guest.txt`, then `save-host.txt` with `save-guest.txt`. Nothing of it has run in the game yet.

The saving test makes one new save, "... (shared)", of the test world. It opens and changes no other save; `ally check` afterwards must say that the old ones are unchanged.

## `storage-solo`
| Part | Right when |
|---|---|
| 1 | five sticks are seen at the shelf, none from 60 m away, five again |
| 2 | cloth on the mat: the line offers the torch, one stick leaves the shelf and lies on the mat, the torch is made |
| 3 | with a stick in the bag nothing is taken from the shelf for a torch |
| 4 | switched off: no line |
| 5 | too many: refused; full bag: the two sticks go back, still four |
| 6 | the build key alone brings the four sticks into the blueprint |
| 7 | the line offers 4 logs, one key brings them, one stays in the holder, the line is gone |
| 8 | a real log is built in and the mod counted it |
| 9 | the pot has the first thing, the shelf the second: the line offers a soup, the second goes into the pot, it cooks |

FAIL at `store place`, `store pot` or `store cook`: probably the test, which does the game's steps by code. Do it once by hand (below) before calling it a fault of the mod. In part 7, 2 instead of 4 logs = `four_logs` is off.
FAIL at `store holder` or `store plan`: the game has no such blueprint for sticks, the rest of the part says nothing.

## `save-solo`
| Part | Right when |
|---|---|
| 1 | "1/1 saved", and the world has a slot for shared saves |
| 2 | "2/2 saved", same slot |
| 3 | "1/2 saved. NOT saved: Test (only a test)" after about 16 s |
| 4 | nothing is saved while the inventory is open, right after it is closed it is |
| 5 | a second wish at once is not saved again |

Pictures: `storage-prompt`, `storage-logs`, `storage-pot`: one line at the bottom, readable, on nothing important. `save-done`: the message is readable.

## Co-op
`storage`: the guest makes a torch from the host's shelf; both want three of five sticks and only the first gets them; the guest builds with the last two. `save`: 2/2; a guest on the ground is waited for by name; a guest's save saves the world.

## Only by hand
- Build a wall of free logs next to a full log holder: after the last log the line comes, R (left stick held) brings the next ones, and the house goes on.
- Cook: pot with water on the fire, open the food bag, one piece of meat in, the rest of a recipe on a shelf near by. R, then the cog. As the guest too.
- The keys in the inventory with keyboard and gamepad: R / left stick, X / right stick.
- Save in the pause menu as the host, and at a bed as the guest. The host's save keeps its name.
- Load the "(shared)" save **of a test world**: everybody and everything is there.
