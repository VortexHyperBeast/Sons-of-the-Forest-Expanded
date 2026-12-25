# ExpandedMenus: state (2026-12-25, stopped for the token limit)
Goal: menu look of "Modern UI" (MIT) without its map and without HUD changes; our own background (it has priority); character choice before joining, saved. A mod of its own, so that a broken menu patch cannot stop ExpandedCore. **Not built yet (no csproj), nothing run in the game.**

## Done
- `Logic/Storm/`: the background as coloured triangles worked out by us (helicopter, search light, sea, rain, clouds, lightning). No game assets needed: a helicopter that loads at the title was not found. About 5 ms per picture on one thread. The model's winding was just fixed; the new pictures were not looked at yet.
- `tools/StormPreview`: draws it without the game: `dotnet run -c Release -- 3,60,5.4 1.78 <folder>` writes `sN.ppm`.
- `Look/`: menu files copied, namespace changed, map parts taken out of `Title.cs`, `Saves.cs`, `SaveInfo.cs`; the red cave scene is out of `Title.cs`.

## Next
1. Look at the preview (also a lightning strike, wide and narrow screens), polish. Unit tests: all points finite, arrays not full, helicopter inside the picture and right of the menu list, flashes seconds apart.
2. `Game/`: csproj (references as in the Modern UI csproj), manifest, `Core` (Safe, Err, Log, InGame, tick, scene events) and `Config` (Menus, PauseBar, background, lightning, sound, character), `Gfx` (Rounded, Circle, Text). Apply the `UiHooks` patches class by class with try/catch.
3. `Game/StormView`: overlay canvas with sorting order -100, one `CanvasRenderer.SetMesh` per layer, pictures made on a worker thread; camera `cullingMask` 0 meanwhile and restored. On Settings and other pages it sits inside `Options.Backdrop` (instead of the red glow) under a dark shade. Any error: the game's own scene stays. Sound: the game's leftover `HelicopterAudioEmitter` in the title scene (not heard yet).
4. `PauseBar`: no map tab: Q/E and LB/RB move the highlight, Enter or A opens; show and hide on the pause menu events, hidden while a sub menu is open.
5. Character: setting and title line, 8 looks (`PlayerRace.Race`), default "as in the game". Postfix on `PlayerRaceSystem.GetRandomRace` only inside `BoltPlayerSetup.LocalAttached`, then compare `LocalPlayer.RaceSystem.CurrentRace` every 2 s and `ApplyRace`. The choice is read once when the world starts. Write our own code: the linked mod has no licence.
6. The game's own buttons stay active, only invisible: the test console presses them.
7. `build.yml` (build loop, both zips and their file lists, `THIRD-PARTY.md` in the packages, tests), `docs/TEST-MENUS.md`, `docs/steps/menus-solo.txt`, then `[release]`.
