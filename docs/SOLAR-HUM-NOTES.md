# Quieter solar panels: paused (weekly token limit), no mod code yet

Ask: solar panel sound about 30 dB quieter (linear 0.0316), only that sound, each player's own setting (off / adjust), works for later-placed and loaded panels, no per-frame work per panel, console commands to place a panel and report its volume before and after. Idea from nexusmods 97: its author forbids reuse, so ideas only.

Looked up with `[api]` (build runs 51816169509, 51816436398, 51816746321):
- `Sons.Electricity.SolarPanel.UpdateSfx()` starts `_batterySfx` into `_batterySfxEventInstance` (`FMOD.Studio.EventInstance.setVolume/getVolume`). No direct callers were found, so check in game that a patch on it fires.
- The hum may instead come from an `FMOD_StudioEventEmitter` on the prefab (`GetEventPath`, `SetVolume`, `evt`; `StartEvent` is called by `Activate`). Not known yet which one hums.
- Panel: `Construction.SolarPanelStructure`; `SetupElectricitySystem` runs on load, on placing and on guests (`OnElementsChanged[Client]`, `OnPostLoad`).
- Placing: `StructureCreationUtils.GetNewSolarPanel(pos, rot)`, then `ConstructionManager.AddElementToStructure(structure, profile)` (profile: still to look up).

Next:
1. `mods/ExpandedCore/Game/SolarSound.cs` (`IFeature`): postfix on `SolarPanel.UpdateSfx` and on `FMOD_StudioEventEmitter.StartEvent` (only under a `SolarPanelStructure`/`SolarPanel` parent), set the instance volume.
2. Per-player setting in `Settings.cs` (not published by the host), test command that places a panel and lists every sound path on it with its volume before and after.
3. Unit test for dB to volume, `[release]` build, solo script `docs/steps/solar-solo.txt`, then add the commit under "READY TO MERGE" in project memory.
