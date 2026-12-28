# Save for everyone, craft from nearby storage (step 10)

**Nothing here has run in the game.** "Read" = read in the game's calls. Test: `TEST-SAVE-STORAGE.md`. Names in `off.txt`: `save for everyone`, `craft from storage`.

## Save for everyone (`SaveForAll.cs`, rules `Logic/SaveRound.cs`)
- The host saves in the game's own way: the mod sees it and asks every guest to save too. Everybody reads "3/3 saved", or who is not saved and why.
- A guest who is loading, in a cutscene, on the ground, in the inventory or busy waits for a better moment, up to 60 s. Three tries, 15 s later the host asks once more. No answer for 90 s = not saved. Whoever leaves does not hold up the others.
- Saved means that `SaveData.zip` was really written: the game only notes its errors in its log and says nothing.
- A guest who saves (bed, shelter) gets the host's world saved as well, and with it everybody. **This never goes over a save of the host**: each world gets one slot of its own, its name ends in "(shared)", and the number is remembered in `UserData/ExpandedCore/shared-saves.txt`. It is only written over when it holds this very world and has that name, after a backup. No free slot = it says so and saves nothing. At most once in 30 s.
- Host settings: `save_for_everyone`, `guests_save_world` (both on).

## Craft from nearby storage (`StorageCraft.cs`, `StoragePrompt.cs`, `Stores.cs`, rules `Logic/StorageRules.cs`)
- Crafting: the player lays something on the mat. If a recipe with it can be finished with things from shelves within 20 m, a line at the bottom offers it: R (left stick pressed) takes what is missing and lays everything on the mat, X (right stick pressed) shows the next recipe. The cog is clicked as always.
- Building: hold the build key at a blueprint. When the next thing it wants is not in the bag, it comes from the shelf, as many as are missing and fit. Logs too, as many as the player can carry.
- The bag comes first. Weapons, tools and special things (a gun with a scope) are never taken from storage.
- Only the host takes things out, one request after the other, all or nothing for crafting, from the nearest shelf first, within 25 m of where it sees the player. It remembers what it gave until the player says that it arrived. What does not fit goes back; if somebody leaves in between, everything goes back; if the shelf is full or gone, it lies on the ground.
- Shelves are looked at only while something lies on the mat (when it changes and every 2 s) or while the build key is held (3 times a second), never otherwise.
- Host setting `craft_from_storage` (on); keys `storage_key`, `storage_next_key` for each player.

## What the game does (read)
- `CoopSaveUtils.SavePlayerData()` is a guest's save, by the world's id in the folder for guests. Everything ends in `SaveGameManager.Save(dir, name, savePlayerOnly)`.
- `PlayerStructureCraftingAction.Update` calls `OnAddIngredientToStructureAction` again and again while the key is held. `StructureCraftingNode.GetNextRequiredIngredientId()` does not ask what the player owns.
- Things on the mat are not in the bag: `PlayerInventory.RemoveItem`, then `CraftingSystem.AddIngredient`. `_availableRecipes` = recipes with what lies there.
- Shelves are `StructureStorage` below a `ScrewStructureWithStorage` (or `...Mobile`). What changes on the host reaches the guests, so a guest looks at their own copy.

## Not built
Houses of free logs (`ConstructionManager`), cooking, things in carts, bags and crates of the wilderness, the red and grey numbers in the building list (they still count only the bag).

## Only a run can tell
- Do the keys R and X do something else in the open inventory? Does the line cover something?
- Does a shelf look right on both PCs after things were taken?
- Does the host's own save keep its name after a guest has saved?
