# 3D printer at the base: where it stands

**Never compiled, never run.** Committed with `[skip ci]` in the middle of the work. Do not merge yet. Delete this file when it is finished.

## What it should do
Break a bunker's 3D printer for its parts and take its laptop, rebuild both at the base from the blueprint book, wire them to power.
The blueprint can ONLY be had by printing it on any 3D printer, for 100 resin. Native feel, multiplayer.

## Written
- `Logic/PrinterBook.cs` (save text, broken list, guest requests), `Logic/PrinterLinks.cs` (which printers a laptop reaches).
- `Game/PrinterItems.cs` (items 8390 to 8392, pickups, inventory), `PrinterPaper.cs` (the 100 resin print, opens the page), `PrinterPlans.cs` (recipes, prefab ids 8390744 to 8390750), `PrinterSounds.cs`, `BunkerPrinters.cs` (break, take, come back when all players are over 60 m away), `HomePrinters.cs` (rebuilt ones: power, wires, choosing a printer, save), `Printers.cs` (the `IFeature`, when everything happens, patches).
- `Resources/*.png`, drawn by `tools/printer-art.py`. `THIRD-PARTY-NOTICES.md`.
- `Session.cs` and `SharedState.cs` are copied unchanged from `claude/project-thread-haqpt1` (map, topics 5 and 6), so that merging stays clean.

## Next
1. Wire up. `Settings.cs`: entry `home_printers`, `PrintersOn` through `Shared`, also in `Publish`. `Worlds.cs`: events `Loaded` (end of `Load`) and `Saving` (in `Save`, host only, before the data is returned). `CoreMod.cs`: `Printers.Init()` after `Session.Init`, `Features.Add(new Printers())`, `Printers.GameStarted()` when the game is activated. `ExpandedCore.csproj`: version 0.9.0 (also `manifest.json`), `EmbeddedResource` for `Resources/*.png`, references to Sons.Construction, Sons.Construction.Utils, Sons.Electricity, Sons.Input, Sons.VFX, FMOD.Unity, Unity.Localization, UnityEngine.UIModule.
2. `TestCommands.cs`: `printers` to `Printers.Test(rest)` (not written): status, page, place, build, wire or power, resin, print, take, break, back.
3. `tests/ExpandedCore.Tests/PrinterTests.cs` for the two `Logic` files.
4. `build.yml`: put `THIRD-PARTY-NOTICES.md` in both zips (the licence asks for it), and the new docs and step files in the test zip.
5. Push, fix what does not compile, then a `[release]` build.
6. `docs/TEST-PRINTER.md` and `docs/steps/printer-solo.txt`, `printer-host.txt`, `printer-guest.txt` for the combined test round. Say there what no script can check: looks of the paper, feel, wiring by hand, save and reload.
7. `CLAUDE.md`: layout, facts, state.

## Found out about the game (read in the calls, not run)
- Pages that are found: `CheckIfDiscoveredBlueprintOwned` sets the player's `DiscoverablePageUnlocked_<item>`; `BlueprintBookController.CheckPageIsDiscovered` hides the others.
- The ids of prints and recipes are sent as 32 bit, so any number works.
- Buildings are restored by recipe id: ours have to be registered before the two `OnDeserialize` calls patched in `Printers.cs`.
- A printer saves under `Resin3dPrinter_` + `_printerName`: rebuilt ones have a name of their own and skip that load.
