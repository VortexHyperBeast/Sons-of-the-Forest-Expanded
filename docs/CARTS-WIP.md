# Storage carts: unfinished (delete this file when done)
The branch does **not compile** yet: `Game/Carts.cs` and `Game/CartScreen.cs` are missing. Nothing of the carts was compiled in CI or run in the game. Only `CartBook`, `CartTalk`, `Trailer`, `CrateShape` have unit tests (they passed before `CartBook.Moved` was added). `PagePicture` was never looked at.

## Written
- Logic: `CartBook.cs` (host's book, saved in `Worlds.Data.Parts["carts"]`), `CartTalk.cs` (requests and answers), `Trailer.cs`, `CrateShape.cs`, `PagePicture.cs`.
- Game: `CartItems.cs` (bag and arms to cart keys and back), `CartLooks.cs` (crates, logs on top, `OnGolfCart`, `OnSled`, `OnGround` layouts), `CartBlueprint.cs` (recipe 78141, bolt prefab 78140, `Sled`, `Recipe`, `AddToGame`, `Describe`).
- `Session.OnAnswer` and `Session.Tell` (topic 7: host to one player, `Session.Myself` for the host), settings `Carts`, `GolfCartPower`, `Settings.CartsOn`, `Settings.GolfCartTorque`, calls in `CoreMod`, `Worlds.Save`, `CharacterLog.Warm`, `TestCommands`, file list in `build.yml`.

## Next
1. `Game/Carts.cs`, an `IFeature` with `Init`, `Patch(harmony)`, `BeforeSaving`, `Test`, `GameTypes`:
   - Host book, one shared value `cart:ID` per cart (pattern: `MapMarks.cs`); requests through `CartTalk.Do`; first a new pile when `back|` names a cart that is gone, so nothing is lost.
   - Postfix on `OnEnable` of `GolfCartController` and `LogSledController` collects objects. Host binds after 1 s: nearest unbound record of the kind within 3 m, else a pending cargo place within 2 m, else a new golf record. Guests bind by net id. Unbound cargo record over 60 s, or a destroyed cargo cart after 3 s: `Wrecked`.
   - Prefix on `StructureCraftingNode.StructureCompleted`: our recipe = pending cargo cart; the sled's recipe with `wasRelocated` after a cargo cart vanished = `Moved`.
   - Cargo carts: `ValidateMainStorageItemPlacement` false, `SetStorageInteraction(false)`.
   - Native prompt (`SonsUiTools.CreateLinkUi(parent, "screen.use", distance)`) when looking at the crates within 2.5 m and no `InteractionFocused` of the game; E opens the window, with a log in the arms it stores it.
   - Take: ask for at most `CartItems.Room`; what does not fit goes `back`. Refunds go into the bag again.
2. Towing (`GlobalEvents.OnLateUpdate`): `Trailer.Follow` on every PC, ground by raycast with `_groundCollisionLayerMask`, `SetToKinematic` forced true while pulled, collisions within the train ignored, `OnInteraction` (handles) unhitches, unhitch when the puller is gone for 5 s.
3. Golf cart power: `GolfCartControllerDefinition.TorqueCurveMultiplier` times `Settings.GolfCartTorque`, put back in `Reset`.
4. `Game/CartScreen.cs`: own window (pattern `MapScreen.cs`): bag left, cart right, tabs, click one, right click or X all, store all (tools stay), take all, hitch, close.
5. `core carts X` tests, `docs/TEST-CARTS.md`, `docs/steps/carts-solo.txt`, `carts-host.txt`, `carts-guest.txt` (already in the list of `build.yml`), CI build, layout and state in `CLAUDE.md`, package in the project files. Do not start tests on the test PCs: the combined round does that.
