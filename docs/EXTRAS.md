# The extras: how they work, what the game does

Read only the section you need. Bears, old mutants, ziplines: `CREATURES.md`. "Read" = read in the game's calls, not seen running. **None of this has run in the game yet** except the first repairs test. No code of the mods that gave the ideas, except where `THIRD-PARTY-NOTICES.md` says so.

## Which file
| Name in `off.txt` | Files in `mods/ExpandedCore/` | Test |
|---|---|---|
| repairs | `Repairs.cs`, `Logic/RepairPlan.cs` | TEST-REPAIR |
| traps | `Traps.cs`, `Logic/TrapRound.cs` | TEST-TRAPS |
| map | `MapMarks.cs`, `MapDevice.cs`, `MapScreen.cs`, `MapLayer.cs`, `Logic/Marks.cs`, `Logic/MapView.cs` | TEST-MAP |
| carts | `Carts.cs`, `Cart*.cs`, `Logic/CartBook.cs` | TEST-CARTS |
| knight v / knight v in the inventory | `KnightV.cs` / `KnightBag.cs`, `KnightShelf.cs`, `StorePrompt.cs` | TEST-KNIGHTV / TEST-KNIGHTBAG |
| logs | `Logs.cs`, `Logic/LogPile.cs` | TEST-LOGS |
| flashlight, goggles | `Flashlight.cs`; `Goggles.cs`, `ThermalView.cs` | TEST-FLASHLIGHT, TEST-GOGGLES |
| torch, placed torches | `Torch.cs`, `TorchOutfit.cs`; `PlacedTorches.cs` | TEST-TORCH |
| hands (frees a player whose hands got stuck) | `Hands.cs`, `Logic/HandsWatch.cs` | `torch dip`, `torch hang` in TEST-TORCH |
| diving gear, ice, solar panel sound, items | `DiveGear.cs`, `Ice.cs`, `SolarSound.cs`, `ItemLimits.cs` | TEST-DIVE, -ICE, -SOLAR, -ITEMS |
| view distance, river logs | `ViewDistance.cs`, `RiverLogs.cs` | TEST-VIEW-RIVER |
| printers | `Printers.cs`, `Printer*.cs`, `BunkerPrinters.cs`, `HomePrinters.cs`, `Wire.cs` | TEST-PRINTER |
| gyrocopter | `Gyros.cs`, `Gyro*.cs`, `Logic/Gyro*.cs` | TEST-GYRO |
| ak-74 | `Ak*.cs`, `Logic/Ak*.cs`, files `Ak/`, made by `tools/ak/` | TEST-AK |
| (own mod) | `mods/ExpandedMenus/`: `Look/` = changed Modern UI (MIT), `Game/Characters.cs` | TEST-MENUS |

## Buildings, traps, sleep (read)
- Only the host has `StructureDestructionManager._structureHealth`; the game saves it. `TryRepair` = one hit with the repair tool: refuses while a piece below is damaged, once per piece and frame, tells the guests. Blueprint things have their own `ScrewStructureDestruction`, not saved.
- First repairs run (test-run109): repairs work, fires are left alone. One beam made `BeamStructure.ApplyRepair` throw; since then our own code mends such a piece and it may stay crooked (line `repairs: the game cannot repair`).
- `StructureCraftingSystem.PlaceStructureNode(..., instantBuild: true, ...)` puts up a finished blueprint (run). A blueprint becomes the finished thing in `StructureCraftingNode.StructureCompleted`, only on the host. Buildings load by recipe id: register recipes before the two `OnDeserialize` calls patched in `Printers.cs`.
- Traps: all in `TrapSaveManager._trapStructures`; `ResetTrap()` tells the others (`TrapResetEvent`) and lets a caught animal go. Left alone: caught animals, spear throwers, leaves, tripwires.
- Sleep: event `Sleep`, `SleepingManager.DoSleepInternal`, the clock jumps, `OnWakeUp`; broken off by enemies it is a shorter jump.
- Page of the building book that must be found: `CheckIfDiscoveredBlueprintOwned` sets `DiscoverablePageUnlocked_<item>` of the player.

## Carrying and items (read)
- Logs, planks, stones: `HeldOnlyItemController._heldOnlyItems`, the length of `_held` is the limit; `Lift` and `PutDown` or `RemoveHeldItem`. Loading lifts them one by one, so the room must be there before. Log = item 78. The logs three and four are not drawn until `show_four_logs`.
- Bag: `PlayerInventory._itemInstanceManager` (without held and worn). What is special about one item: `GetBoltDataToken().Write(packet)`.
- Knight V = item 630. `_alwaysDropOnUnequip` drops it, `_canNotBeStored` and `SanityCheckItems` remove it after loading and from a dead player's backpack. Only the local player rides (`PlayerKnightVAction`); the limits are in `KnightVControlDefinition`; `KnightV.cs` puts them out of reach and leaves out `PlayerAnimatorControl.StartKnockdown` while riding (`CheckDismount` is compiled into `FixedUpdate`, so patching it would do nothing). A stored one is lost when the mod is taken out. The game's own place for it lies in `InventorySystem/UnusedInventoryLayoutGroups`, which is always off, so `KnightShelf` makes its own while loading. Round of test-run420: storing, showing and taking out by the click **work** (the test said FAIL because it lay below the picture, at -0.80, where one had to move the view). Since then it lies in the picture, on the ground left below the bag, or where most room is, sized to the picture; the 137 ms at the first opening were asking for 2066 things and are done while loading. **Not run since**: the new place, the key test, `knightbag-reload`.
- New things in the inventory: `ItemTools.ItemBuilder(prefab, item, true).AddInventoryItem()`, with a collider and the layer `Inventory`.
- Our ids in worlds, **never change**: printers' items 8390 to 8392, recipe, prefab and print 8390740 to 8390751; cargo cart recipe 78141, prefab 78140.
- What only goes into the arms (logs) is what `HeldOnlyItemController.GetControlledItem` knows, NOT `ItemData._canNotBeStored`: a log given to the player lay in the arms and 0 were counted in the bag (round of test-run296). Ask `CartItems.InArms`. `Lift` counts at once (read).
- A `GenericInteraction` (the game's "E") can be focused without showing anything; `_interactGui` active = the player sees it. Switched off (`enabled`) it shows nothing and hears no key (read).
- Cannibals have none of the usual bone names (seen); `Cloth.Hittable` finds a body part by its `DamageNode` ("BodyCollision", "leftArmCollision").
- Taking a log out of the arms without dropping it: `HeldOnlyItemController.RemoveHeldItem(true, false)`. `PutDown(fake: true, drop: false...)` does nothing at all: "fake" leaves the arms alone (seen in test-run352, then read in the calls).
- A solar panel has two loops, both started in `SolarPanel.UpdateSfx` (called by its `Refresh`): `_activeSfx` = `ElectricGrid_batteryHum` (wired to a grid and at work; `PowerSource`'s code, built in) and `_batterySfx` = `electricFence_hum` (battery upgrade). No emitter on the model. test-run420 only measured the second, started by the test. Both are quieted now; **the grid loop and the game's own call are not run in the game**.
- The golf cart's roof is at 1.63 (seen from its root), the solar panel on it reaches 1.67, the collider `DistanceCollider` 1.71: measured in a picture, a ray from above hits the last one.
- Cost of the carts (round of test-run420): 0.12 to 0.16 ms in every frame from `carts-solo` until the next world, because one cart stayed hitched there and a hitched or near cart kept everything awake; without that 0.01 ms. Now a pulled cart that stands, or is over 80 m away, is looked at 10 times a second (`Logic/TowPace.cs`), and the crates' button works every frame only while it is shown. `Carts.Warm` hitches and looks at two piles of ours while the world loads: the first real hitching took 44 ms. Compiles, **not run in the game**.
- State of the carts: in the round of test-run352 making, sticks in and out, opening and closing the window at the golf cart, special things, the pile and saving worked. Fixed after it, **not run again**: logs never left the arms (also when trading them), the crates hung 9 cm above the golf cart's roof. Never run: things clicked in the window, towing, all of it with a guest. How traders walk up: `docs/TRADE.md`.
- `LogSledController` switches its log storage on again whenever a player lets go (`TryDisconnectCleanup`). A cargo cart without the mod is a normal log sled, its things are gone.
- Diving gear: rebreather item 444, on while `FpCharacter._isAnimControllerSwimming`; taken off before every save.

## Light and view (read)
- Flashlight: only cone, range and `lightDimmer` change, the game sets the intensity itself.
- Goggles: slot `Eyes`, battery item 527, `NightVisionGoggles.Activate`. Thermal: `DrawRenderersCustomPass` with a `MaterialPropertyBlock` per body, must run `BeforePostProcess`. All skins are on layer 0 Default like 94000 other objects (counted in the files), so the bodies are on layer 31 while the thermal view is on; `heat-lookup.py` (`[assets][heat]`) shows layers, shader versions and skins. Test-run420 had the first thermal pictures: enemies were dark, not orange, because the game's color filter (0, 0.104, 0) lets only green through, and snow was one bright area because its exposure limits are the wrong way round (15 to -3.15), which pins it. Ours sets filter, limits and the paint to match (`GoggleRules.GradeOf`, `Color`). The paint copies the first see-through material of the game, which may add light and fade in fog: both are set. Values for shaders go in with `SetVector`, `SetColor` darkens them. Leaves hide warm ones, they are in the depth; the holes between them do not. The lamp only shines under the ground: outside the picture is clearer without it (seen). N switches; the map uses N too, so the goggles ignore it while the GPS is in the hand.
- `IsInMidAction` is set by about 117 places in the game. `PlayerInventory.EquipSequence` sets it, waits for the animation and clears it again; the item waits in `_equipmentSlotsNext` meanwhile. Getting into the water stashes both hands, getting out takes them again. A new world whose crash was skipped has no lighter.
- A standing torch is no blueprint: a `FireStructure` whose first element is `StandingFireProfile`. A wall torch is the blueprint `WallTorchRecipe`, in the world a `ScrewStructure` named `WallTorchStructure`.
- A wall torch cannot go out; a standing one is a `CookingFireNew`, its fuel falls in `FuelController.UpdateDrain`. The torch in the left hand is the game's lighter, hidden and dressed.
- Three things hide a far piece of a building: `CullingGrid`, its `LODGroup`, `CullDistanceManager`. A patch on `CullingGrid.Register` never runs (0 of 53 pieces in test-run296 and 0 of 49 in test-run352, though none had a parent), so all pieces are taken from `RuntimeStructureDatabase._structureLists` (by kind, with holes) and `ScrewStructureManager._structures`. **Works** (test-run352): a house of logs is drawn up to 285 m as in the game, 506 m at 2x, 1008 m at 4x, without a measurable loss of frames next to one house. Trees and rocks: `...PerQuality` of `LodManager.Instance`.
- Logs in water: `FloatController` and its `WaterLevelSensor`; only the PC that owns the Bolt entity moves a log. In rivers the game knows no movement of the water (`UpdateWaterDataCache` sets it to 0, read), only the slope of the surface. Rivers are rows of about 4600 tilted boxes (`_StreamAColliderDeep0028_`, triggers on the layer Water, scene Site02StreamsAndLakes, 36 rivers, no mesh colliders); the forward of each box looks down the river, also of the flat ones (4147 of 4151 and 129 of 137 look at the next box, read in the files). `RiverLogs.DownTheRiver` uses that where the surface is flat. A log on the ground of shallow water needs more push than friction and is lifted (`RiverRules.Steer`).

## GPS, windows, prompts (read)
- `GPSTrackerSystem` is a UI canvas on the device: `_surfaceMap`, `World2DToMap2D`, `_mapRotator`; the one in the hand has a `GpsTrackerController` above it. `core map dump` writes it to `core.log`.
- A window that takes the controls: `InputCursorState` and `InputActionMapState` (state `Console`) on its root; keep the root active until Esc and B are let go, or the game's menu opens.
- Prompts: `UiManager.FindElement("screen.take")`; its icon changes to the gamepad's button by itself. `LinkUiElement.LinkUiElements` with `IsActive` = what the game offers now.

## Gyrocopter
Host decides about materials and seats, the pilot's PC flies. Blueprint beside the chainsaw (item 394, Entertainment bunker), found within 25 m; if somebody owns the chainsaw, at the entrance. Guesses to check: height of the seat (`core gyro feet`), shaders, PickUp layer. The book shows only x 0.06 to 0.64 of a page's square picture (measured), its own texts lie at the top (down to 0.19) and from 0.93 on. With the building book in the hand the view is `GrabBag`, and it is put away with `StashLeftHandItem` + `StashRightHandItem` (read). `LocalPlayer.GameObject`'s layer collides with nothing (measured): ask the capsule's. Round of test-run420: book, placing, building, both seats and 40 s of level flight **work in the game**; take-off by its own wheels, landing, repair and taking down are **not seen yet**. `GyroTrial.cs` + `Logic/GyroPilot.cs` fly a whole round by themselves with a player's inputs (`core gyro ready`, `runway`, `takeoff`, `land`; simulated in unit tests, not run in the game). The 28 % condition lost at the start of that flight fit something low on the ground (simulated: a log of 40 cm at 15 m/s cost 31 to 33 %; not proven, the log did not name it): the body bumped into it before the wheels climbed it and counted it as a wall. Now `GyroFlight.MeetGround`: what is flatter than about 30 degrees or lower than about 45 cm is rolled over, steeper and higher things cost speed and condition gradually, walls as before. Also fixed: it never took off downhill. A slope of 30 % upwards is too steep to take off. `core.log` names each loss (`gyrocopter: condition`) and what was touched. `GyroRollTests.cs` rolls, takes off and lands on uneven ground; not run in the game.

## Printers
Pages are per player and only come by printing, also in creative mode. A broken bunker printer comes back when all players are over 60 m away. Rebuilt ones have a `_printerName` of their own and skip the game's load.

## Menus
A mod of its own, so that a menu broken by a game update cannot stop the core. `THIRD-PARTY.md` stays in every package. The game's buttons must stay active when hidden: the test console presses them. Look: `PlayerRaceSystem`, 8 in `PlayerRace.Race`, drawn in `BoltPlayerSetup.LocalAttached`, a saved world brings its own through `ApplyRace`. Background = the game's cave in red light; the helicopter one was refused, do not bring it back.

## AK-74 (read in the calls and files, nothing run)
- Item 8395 is a copy of the hunting rifle (361) with its own model; pickup prefab 8390760. Rifle ammo (387), whose limit in the bag goes up to 180. The game keeps doing bullets, casings, sound of the shot, saving of the loaded rounds and telling the others.
- `RangedWeaponController.CheckFireInput` is replaced for it: automatic, 650 per minute, 30 rounds. The bullet that was just made is turned to the middle of the view plus a spread: 0.1 to 0.55 degrees aimed, 1.1 to 2.8 from the hip, more while walking. Recoil goes through `SimpleMouseRotator.OffsetTargetAngles`.
- `SetIsReloading(true)` is replaced: our animation runs and `ReloadAmmo` is called when the magazine sits. Hands: the game's own, put onto the rifle by `AkHand` after the animator, also on other players (`ak` in the shared state says who reloads).
- Damage: `Gun.Assault` in `GunRules`, decided on the host by what the shooter holds (`Ak.IsShotBy`). One hit in the head kills every cannibal, also with a helmet. Body: normal ones 1, big ones 2. Mutants and bosses: the game's damage x1.15.
- Lies in the Residential bunker next to the katana, golden mask or a suit, whichever a player sees first; one per player and world. If somebody owns those already: at the way in from the caves.
- Not in the quick-select bag; the inventory and number keys work as with the rifle. Virginia does not use it.
