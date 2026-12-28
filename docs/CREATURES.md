# Old mutants, zipline cannibals, brown bears (core 0.9.0)

Built on branch `claude/project-thread-hudzdh`, contains `z8ua2y` up to its head of 25 December, 16:43 UTC, no other extras. **Nothing was run in the game yet.** Test: `docs/TEST-CREATURES.md` with `docs/steps/creatures-solo.txt`. Rules have unit tests (`CreatureTests.cs`). Ideas from the mods Vortex linked, no code, models or sounds of them.

## How it works
- `Game/Creatures.cs`: the two places in the game all three share. A gate before `VailActor.PerformAction` (a refused character goes on with what he does) and an event after `VailActorManager.LateUpdate`, when animations are done. Nothing is called while no rider and no bear is near.
- `Game/Wild.cs`: walkable places, spawning into the game's own world, network numbers.
- **Mutants** (`Game/Mutants.cs`, `Logic/MutantRules.cs`): from day 21 one Armsy or Creepy Virginia about every 4 to 6 days, at night, 90 to 150 m from a player outside. One at a time; gone after 40 hours if nobody met it. Skinning gives 3 mutant armours, set on every PC because the game reads it there.
- **Ziplines** (`Game/Ziplines.cs`, `Logic/ZipRules.cs`): in a fight a male cannibal rides when it saves him 3 seconds or more, rarely for fun. The host moves him, the game shows him to the guests. A hit makes him fall.
- **Bears** (`Game/Bears.cs`, `Game/BearBody.cs`, `Logic/BearRules.cs`): 6 homes on the island, away from villages. A bear is the game's moose with our mind, 380 health and our own body on the moose's bones; the game saves it as a moose, so nothing breaks without the mod. Calm, warns (stands and roars), attacks (runs, the moose's charge, blows of the paw), goes home. Small cannibals flee, big ones and groups of 4 may fight, a bear hunts one now and then. A killed one is replaced after 4 days, none in winter or in peaceful worlds. 4 to 6 hides.
  - The host decides, `BearNews` in the shared state (`bears`) tells the guests which moose are bears and what they do. A blow counts on the PC of the player who is hit.
  - Refused groups also rest through `VailActor._cooldowns`, otherwise the moose asks again every frame.
  - `BearBody.Pose` turns bones in world space after the animations: hips up, rear legs back by the same angle, so the feet stay.
- The bear is made by `tools/bear/make_bear.py` (shape, fur) and `make_sounds.py` (roar, growl, snarl). To change it, change the numbers there and run them again.

## Only a run in the game can tell
- Does the fur look right (material `DeerArmor`, our pictures), and is every part of the moose hidden?
- Do the sounds sound like a bear? Nobody has listened to them, only their frequencies were checked.
- Height of the feet under the rope (`core ziplines hang 2.2`), the animation of the riders on the guest.
- Is the bear's speed right (8 for running), does the moose's charge look fine without antlers, do cannibals hit it?
- Does blocking help against the paw? It is told to the game as a hit that was not blocked.

## Facts found
- Mutant armour is item 593, skinning reads `GatherablePickup._amount` on the PC that skins. The game's own amount is 2.
- `VailActor._cooldowns` holds the end time (`Time.time`) of each group's rest. `PerformAction` itself interrupts the old action, so refusing it lets somebody go on.
- Only male cannibals have the zipline animations (`Base Layer.CustomInteractions.Ziplines.*`, bool `UseZipLine`), no cannibal's mind uses them.
- A renderer with fewer materials than parts of the shape only draws the first parts: that drops the tufts of fur far away.
