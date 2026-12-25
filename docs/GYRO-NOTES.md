# Gyrocopter: state and next steps (delete when it is finished)

**Done, unit tested (46 tests), nothing run in the game:** `Logic/GyroFlight.cs` (flight, landing, crashes), `GyroBook.cs` (host: blueprint, sites, materials, seats, repair, taking down, saving), `GyroStream.cs` (position messages, smoothing), `EngineSound.cs` (WAV made by code), `GyroShape.cs` (model). `Session.cs` and `SharedState.cs` hold the guest requests, copied as they are from the map branch haqpt1.

**Not started: everything in `Game/`.** So the players' mod does not show any of it yet, and no CI build of these files was made.

Decided: the blueprint lies next to the chainsaw in the Entertainment bunker (confirmed by Vortex). Own code only, the original mod is GPL. Test in the combined round, not alone.

## Next, in `Game/`
1. `GyroNet`: own `NetEvent`, unreliable, about 15 a second, pilot to host; the host checks that the sender is the pilot (`GyroRider.Who`) and passes it on to accepted guests. Rests packet sent about 5 times.
2. `GyroModel`: meshes from `GyroShape.Join` with `HDRP/Lit`; missing parts of a site as line meshes (`Edges`) with an unlit material. Sound: write the WAVs to UserData, `SoundTools.RegisterSound(id, path, true)` (its memory version lacks OPENMEMORY), play with `_3D_WORLDRELATIVE | LOOP_NORMAL`, volume from `SfxVolume`.
3. `GyroWorld : IGyroWorld`: ray down from 1 m above the wheels, terrain height, water once per frame (`WaterUtilities.WorldPositionDepthInWater`), SphereCast; own colliders off while moving.
4. `GyroRide`: seat like `PlayerGolfCartDriverAction.PostInitialize` / `DisconnectPlayerHook`: `StashHeldItems(true, false)`, `BoltSetReflectedShim.SetBoolReflected(animator, "DrivingGolfCart" or "PassengerGolfCart")`, `RegisterLayerBehaviourActivators` ("GolfCartDrivingFullBody" layer 4, driver also "GolfCartDrivingSpine" layer 6), `MainRotator` off, `CamRotator.SetRotationRange`, `SetIsInMidAction`, `FpCharacter` off, body kinematic without gravity, `SetPrimaryCollider(false)`, `ForceLocalPosZero` off and `ClearOffset`, `SetPlayerEffects(false)`, death callback; each frame `LocalPlayer.SetPositionAndRotation(pos, rot, false)`. Leaving is the exact reverse, then `EquipPreviouslyHeldItems`. Riders of other PCs are placed in late update. Leave with Drop, in the air held 0.8 s.
5. `GyroPage`: prefix on `BlueprintBookController.StartBlueprintSelectionMode` adds our page at the end of `_pages._pages` only while the blueprint is found; prefix on `CheckPageIsDiscovered` for our recipe; prefix on `EnterPlacementMode` for our recipe starts our own ghost. Set `PlayerState` "BlueprintBookPageIndex" back to 0 when it points at our page, otherwise the book may break without the mod. Page picture: own PNG.
6. Blueprint: look for a `PickUp` with item 394 near the player (layer PickUp) and lie beside it. In worlds where the chainsaw is already taken: near the bunker's entrance (about -1193 67 141, from the wiki, not checked), only if a player owns the chainsaw.
7. Prompts (`LinkUiElement`, "screen.take"), small text for materials and flight, `IFeature` in `CoreMod`, setting, `core gyro ...` tests, step files, `docs/TEST-GYRO.md`, pack list in `build.yml`, version.
8. Set `tools/api-lookup.txt` and `tools/calls-lookup.txt` back to their short lists.
