# Old mutants, zipline cannibals, brown bears: where this stands (2026-12-25)

Branch `claude/project-thread-hudzdh`, contains `z8ua2y` up to its head of 16:43 UTC. Paused for the token limit. **The mod does NOT compile at this commit** (settings missing, see 1). Nothing was run in the game.

## Done
- `Logic/MutantRules.cs`, `ZipRules.cs`, `BearRules.cs` with `tests/.../CreatureTests.cs`: all 169 unit tests pass (`dotnet test tests/ExpandedCore.Tests`, runs without the game: `apt-get install dotnet-sdk-8.0`).
- Bear model, our own: `tools/bear/make_bear.py` (from shapes, on the moose's 29 bones), result in `mods/ExpandedCore/Bear/`, reader `BearShape`. Looked at in a preview only.
- Written, never compiled: `Game/Wild.cs` (places, spawning, network number), `Game/Creatures.cs` (gate before `PerformAction`, hook after `VailActorManager.LateUpdate`), `Game/Mutants.cs` (complete), `Game/Ziplines.cs` (complete), `Cannibals.GoFor` and `RunAway` for others than players.

## Next
1. `Settings.cs`: `Mutants`, `Ziplines`, `Bears` (bool, on). `CoreMod.cs`: `Creatures.Patch`, `Features.Add`, `Creatures.Reset` at the title, `GameTypes` in `CharacterLog.Warm`. `Creatures.TakeHooked` must be counted by one of the features. `TestCommands.cs`: `mutants`, `ziplines`, `bears`. csproj: `UnityEngine.ImageConversionModule.dll`, `Bear/*` as embedded resources. Check `ZipLineManager._instance` and `(GraphMask)` conversions when compiling.
2. `Game/BearBody.cs` (every PC): hide the moose's renderers (`forceRenderingOff`), our mesh on its bones (names end alike), material = clone of a loaded HDRP/Lit one ("DeerArmor", else `MooseSkinnedHeadRemoved`) with `_BaseColorMap`, `_NormalMap`, `_MaskMap`; submesh 0 body, 1 tufts (only near). Raise the front in `Creatures.Moved` with `BearRules.Rises` and `Paw` (positive turn of the spine about local Z lifts the head; remember the pose when the animator did not write). Undo all when the body is used again.
3. `Game/Bears.cs` (host): a bear = the game's moose with `SetScaleMult(0.72)`, homes from `Wild.Ground`, `BearRecord` in `Worlds.Data.Parts["bears"]`, `BearNews` with network numbers in `Session.State`. Gate: unwanted moose groups ("Moose Flee From Enemies", "Moose Alerted", "Back Away", "Flee from Loud Noise") are refused and rest through `actor._cooldowns[group] = Time.time + 30`. Charge = the moose's "Charge Player" thought. Swipe: each PC hits its own player with `LocalPlayer.Stats.Hit(damage, false, ImpactType, weight, false, bearPosition, false, true)`, the host cannibals with `DamageActor`. Small cannibals `RunAway` with fear 97, big ones or groups `GoFor`. Gone in winter. Hide: more than the moose's 2 to 3 (`_skinningPickup`, `GatherablePickup._amount`), restored after.
4. Own growl and roar sounds (synthesised) with `SonsSdk.SoundTools.RegisterSound` and `PlaySound`.
5. Test console: spawn a bear or mutant, put up a zipline (`ZipLineManager.CreateZipLine`). `docs/TEST-CREATURES.md` + `docs/steps/creatures-solo.txt`, both in the Pack list of `build.yml`. Version bump, `[release]` build, then the combined round.

## Facts found
- Mutant armour is item 593, skinning reads `GatherablePickup._amount` on the PC that skins. The game's own amount is 2.
- `VailActor._cooldowns` holds the end time (`Time.time`) of each group's rest. `PerformAction` itself interrupts the old action, so refusing it lets somebody go on.
- Only male cannibals have the zipline animations (`Base Layer.CustomInteractions.Ziplines.*`, bool `UseZipLine`), no cannibal's mind uses them.
- Vortex chose our own bear model (12:08 UTC). Bears, zipline and mutant mods: ideas only, no code or models of them.
