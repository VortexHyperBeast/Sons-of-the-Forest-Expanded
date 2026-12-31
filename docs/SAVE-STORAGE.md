# Save for everyone, craft, cook and build from nearby storage (step 10)

**Works in the game on one PC** (round of test-run352): the shared slot, "2/2 saved" and who is missing with a pretended guest, crafting, the line that offers, a blueprint, fetching four logs. Changed after it and **not run again**: how a guest's wish is saved. Never run: free building, the pot, a fire without a pot, carts as storage, two PCs. "Read" = read in the game's calls. Test: `TEST-SAVE-STORAGE.md`. Names in `off.txt`: `save for everyone`, `craft from storage`.

## Save for everyone (`SaveForAll.cs`, rules `Logic/SaveRound.cs`)
- The host saves in the game's own way: the mod sees it and asks every guest to save too. Everybody reads "3/3 saved", or who is not saved and why.
- A guest who is loading, in a cutscene, on the ground, in the inventory or busy waits for a better moment, up to 60 s. Three tries, 15 s later the host asks once more. No answer for 90 s = not saved. Whoever leaves does not hold up the others.
- Saved means that `SaveData.zip` was really written: the game only notes its errors in its log and says nothing.
- A guest who saves (bed, shelter) gets the host's world saved as well, and with it everybody. **This never goes over a save of the host**: each world gets one slot of its own, its name ends in "(shared)", and the number is remembered in `UserData/ExpandedCore/shared-saves.txt`. It is only written over when it holds this very world and has that name, after a backup. No free slot = it says so and saves nothing. At most once in 30 s.
- While the game writes a world it stands still, as at every save (one PC, about 0.4 s: 0.25 s of work, the rest waiting for disk and picture). For a guest's wish everything of ours happens before, beside the game (copy of the old save) or in frames of its own (looking into the slot, once per session). The host is saved when standing still for 0.7 s, after 20 s in any case, and reads "Saving the world for everybody..." just before. The game's own copy of the old save (`BackupPreviousSave`, packs it once more) is left out there, only if ours was made. The console writes what the rest is made of ("the game wrote a world in ...", `SaveTimes.cs`).
- Host settings: `save_for_everyone`, `guests_save_world` (both on).

## Craft from nearby storage (`StorageCraft.cs`, `StorageBenches.cs`, `StorageBuild.cs`, `StoragePrompt.cs`, `Stores.cs`, rules `Logic/StorageRules.cs`)
- Crafting: the player lays something on the mat. If a recipe with it can be finished with things from shelves within 20 m, a line at the bottom offers it: R (left stick pressed) takes what is missing and lays everything on the mat, X (right stick pressed) shows the next recipe. The cog is clicked as always.
- Building: hold the build key at a blueprint. When the next thing it wants is not in the bag, it comes from the shelf, as many as are missing and fit. Logs too, as many as the player can carry.
- Houses of free logs: when the last log (plank, stone, stick...) in the hands was built in and more lie within 20 m, a line offers the next ones for 25 s: R (left stick held 0.6 s, a press is running) takes as many as the arms hold, or up to 10 of what lies in the bag. Never by itself: the player may be done.
- Cooking: the pot is on the fire, the food bag open, something in the pot. The line offers recipes that use **everything** that is in it, soups only when there is water. R takes what is missing and puts it into the pot, the bag first. The cog is clicked as always. Raw and slightly old food is taken, never dried, cooked or rotten food. How fresh a piece was is lost, as in the game's own pot; if the player closes the bag too early, the food is in the backpack as fresh.
- Fire without a pot, food bag open: the line offers raw food from storage for the free places ("cook 2 Meat from storage"), only what this fire takes. R lays it on, X shows the next food. Whoever has the same food raw in the bag is not offered it: the bag comes first.
- **Cargo carts and golf carts are storage** for all of this, as shelves are, wherever the cart stands within 20 m. Things go back into the cart when they did not fit. Piles of a broken cart do not count, they are for picking up. No setting of its own: `craft_from_storage` and the carts' setting.
- Shelves where every place takes anything count too. What lies on a fire does not.
- The bag comes first. Weapons, tools and special things (a gun with a scope) are never taken from storage.
- Only the host takes things out, one request after the other, all or nothing for crafting, from the nearest shelf first, within 25 m of where it sees the player. It remembers what it gave until the player says that it arrived. What does not fit goes back; if somebody leaves in between, everything goes back; if the shelf is full or gone, it lies on the ground.
- Shelves are looked at only while something lies on the mat (when it changes and every 2 s) or while the build key is held (3 times a second), never otherwise.
- Host setting `craft_from_storage` (on); keys `storage_key`, `storage_next_key` for each player.

## What the game does (read)
- `CoopSaveUtils.SavePlayerData()` is a guest's save, by the world's id in the folder for guests. Everything ends in `SaveGameManager.Save(dir, name, savePlayerOnly)`.
- `PlayerStructureCraftingAction.Update` calls `OnAddIngredientToStructureAction` again and again while the key is held. `StructureCraftingNode.GetNextRequiredIngredientId()` does not ask what the player owns.
- Things on the mat are not in the bag: `PlayerInventory.RemoveItem`, then `CraftingSystem.AddIngredient`. `_availableRecipes` = recipes with what lies there.
- Shelves are `StructureStorage` below a `ScrewStructureWithStorage` (or `...Mobile`). What changes on the host reaches the guests, so a guest looks at their own copy. The way (read): `ItemInstanceManager` tells its listeners about each thing put in or taken out unless the last argument is `true`; on the host the shelf listens and writes its contents into its network state (`HostUpdateStorageState`), each guest takes them over (`StorageChangedOnHost`). A guest's own request to the game ends in the same calls with `false`, as ours do. So always `false`, and only on the host.

- Free building: `ConstructionManager.ItemManager.ConsumeModuleProfileItem` is the one place that takes the piece from the player, called when the piece is in place (`ActiveModuleInfo.PlaceActionCompleted`).
- Pot: `CookingSurface.OpenInteractionReceiver` / `CloseInteractionReceiver` = the food bag opened and closed at a fire. `CookingPot.AddItem` puts something in on every PC for itself, `BeginCooking` tells the host. `_availableRecipes` = recipes with any of the things in it.
- Fire without a pot (read): `CookingSurface.TryGetAvailableCookingSpot(item, out _)` says whether a food may lie there; it is also true for everything as soon as there is a pot, and for what makes the fire burn better (`_stokingItems`). `TryAddItem` lays it on, a guest sends `FireCookEvent` to the host. Each place is a `CookingSurfaceHookPoint`.
- Food is a special thing (`PerishableItemInstanceModule`). A shelf (`ItemStorageController`) has a `StructureStorage` per place; `OnStorageContentsChanged` makes it look right and frees the place.

## Not built
Free-form furniture and drying racks as storage (the first is not kept the same on all PCs), bags and crates of the wilderness, the red and grey numbers in the building list (they still count only the bag).

## Only a run can tell
- Do the keys R and X do something else in the open inventory? Does the line cover something?
- Does the line after the last log come at the right moment, and does holding the left stick disturb? Does R do something else at the fire?
- Does a shelf look right on both PCs after things were taken?
- Does the host's own save keep its name after a guest has saved?
