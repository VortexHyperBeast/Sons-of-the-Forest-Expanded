# Auto rebreather and wet suit: work notes

Feature: put on the rebreather (and, as a second switch, the wet suit) when swimming, and give back
what was worn before. Idea from nexusmods.com/sonsoftheforest/mods/173; its author forbids reuse, so no code of it.

## Done
Game calls looked up (CI `[api]` runs, lookup files in `tools/`). No feature code yet.

## Rules
- Only gear the player owns (`LocalPlayer.Inventory.Owns(id)` or already worn). Two settings.
- No flicker: put on after about 0.5 s of swimming, change back after about 3 s out of it.
- What was worn before always comes back, also after saving in the water, dying, being knocked down, leaving.
- A change by hand while swimming wins. Each player decides for themselves.
- Test commands: give the gear, go into deep water, back to land, list what is worn.

## Found
- Swimming: `LocalPlayer.InWater`, `LocalPlayer.IsUnderwater`, `LocalPlayer.WaterLevelSensor.CachedWaterDepth`
  (tell shallow water apart).
- Rebreather: item 444 (check the name at run time). `Inventory.TryEquip(444, false, true, false)`;
  off with `Inventory.UnequipItemAtSlot(slot, false, true, false, true, false, false)`, slot = the item's
  `_equipmentSlot` (`EquipmentSlot`: RightHand, LeftHand, Chest, Feet, FullBody, Eyes). Its `RebreatherController`
  wears and removes clothing 444 itself. Restore what was in that slot before.
- Clothes: `LocalPlayer.ClothingSystem` (`PlayerClothingSystem`): `GetCurrentClothingIds`, `IsWearingItem`,
  `GetClothingPiece`, `TryWearClothingPiece(id, true)`, `TryRemoveClothingPiece(id)`. Clothing id = item id.
  Find the wet suit by item name (unconfirmed: "wetsuit" or "diving suit"). Wearing it can replace several pieces,
  so remember the whole list; `WearDefaultClothingIfNeeded` may add pieces after a removal.
  Leave golden armour alone. The clothing calls set the network state, so others should see the change.
- Saving: clothes are saved with the player. Plan: a prefix on `SaveGameManager.Save` puts the old clothes back
  before the save and dresses again after it, so a save never holds the diving gear. Not verified that
  serialising is done within that call.
- Player on the ground: `IPlayerState.Dying` (see `VirginiaGuard.cs`); change back at once.

## Next
Write it as an `IFeature` (rules in `Logic/` with unit tests), settings, console commands, solo and co-op step
files, build. Branch already contains `claude/project-thread-z8ua2y` up to 84f2ef8. No separate solo round:
hand the commit to the combine thread.
