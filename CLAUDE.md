# Sons of the Forest Expanded

Read this first every session; update it when things change (replace old lines). Doc-only commits use `[skip ci]`.

## Vortex's rules
1. **Saves:** never load, overwrite or delete an existing save. Tests use a new world only. Test games are private: only the two test accounts.
2. Sonnet for builds, tests, docs, small fixes. Opus only for reverse-engineering, engine work, tricky crashes, complex features.
3. A fresh thread per piece of work; one for code and builds, one for testing. Give a new thread a short summary and the exact files.
4. Few, small screenshots, only as proof. From logs read only error lines or the exact line needed. Prefer a text check.
5. Several fixes per build per test round. The tester gets one numbered checklist and sends one report. Retest only what changed plus the basics.
6. Automate repeated steps with scripts. Shortcuts can cause false bugs: confirm with normal steps before fixing.
7. Status messages of one or two lines, result first. Report only finished, failed or needs Vortex. Plan big work first, just do small clear tasks.
8. Tokens low: finish the test, save state here, stop; continue after the limit resets.
9. Test before calling something fixed, and say what was not checked. Never commit game files, tokens, Steam IDs or real names.

## Layout
- `mods/ExpandedCore/`: the players' mod. `Logic/` = plain C# with unit tests (`Link.cs` messages that always arrive, `SharedState.cs` host values for everybody incl. late joiners, `SaveFormat.cs`, `Backups.cs`, `SafeMode.cs`, `CostMeter.cs`, `FreezeWatch.cs`, `Redact.cs`). `Game/` = `CoreMod.cs` start, `Features.cs` (every feature is an `IFeature`), `Session.cs` version check and allowlist, `Worlds.cs` data in the save, `Settings.cs` settings page, `Report.cs` bug report (F8), `CharacterLog.cs` + `KillWatch.cs`, `Rescue.cs` + `Landing.cs` (stuck Kelvin and Virginia; the decision is `Logic/StuckWatch.cs`, places where it happened `Logic/BadSpots.cs`), `Guns.cs` (gun damage and headshots; the numbers are `Logic/GunRules.cs`), `Virginia.cs` with `VirginiaFight.cs`, `VirginiaFall.cs`, `VirginiaGuard.cs` (rules: `Logic/VirginiaRules.cs`), `Cannibals.cs` (steers cannibals in a fight; the plan is `Logic/Tactics.cs`, what an action is `Logic/Moves.cs`), `Tribes.cs` (fear, running home with news, raids; numbers in `Logic/TribeRules.cs`, what tribes know and its text in the world in `Logic/TribeBook.cs`), `TestCommands.cs` (console: `core X`). `Logic/IlCalls.cs` compiles all our calls into the game ahead.
- `mods/Shared/BlockedLoad.cs`: built into Core and Proof: a refused world = no saving at all until the main menu, which it goes back to with a message.
- `mods/ExpandedProof/`: test PCs only: save lock (only worlds it made can be opened), test allowlist, messages.
- `mods/TestConsole/`: test PCs only, **never in a player's download**: `FastJoin.cs` main menu to a private game for two, `World.cs` cheats that check themselves, `Virginia.cs` her guns and players on the ground, `Enemies.cs` sets up fights, `Shooting.cs` aims and fires the real gun by itself, `Wear.cs` puts on armour, `Intro.cs` skips cutscenes, `Clicks.cs` why a menu click fails, `Commands.cs` the command list. Works only with Expanded Proof's save lock.
- `tests/`: unit tests (`dotnet test tests/X`, no game files needed), `ally-test.ps1` and `console-test.ps1`.
- `tools/ally.ps1` (backup, install, check, remove on a test PC), `tools/console.ps1` (install or update, commands, report). Checklists: `docs/TEST-*.md`, step files `docs/steps/`.
- `tools/get-references.sh` + `tools/InteropGen`: make the files to compile against. `tools/ApiDump` + `tools/api-lookup.txt`: print signatures of game types. `tools/InteropGen/Calls.cs` + `tools/calls-lookup.txt`: print what a game method calls, with `callers` who calls it, with `implements` which types have an interface.
- `tools/ai-lookup.py` + `tools/ai-lookup.txt`: with `[ai]` in the commit message `ai-lookup.yml` prints what characters can do (states, groups, thoughts, conditions).

New feature: a class that is an `IFeature`, added in `CoreMod.cs`; host values through `Session.State.Set/Get`; saved text in `Worlds.Data.Parts`; do nothing unless `Session.Ready`; host decides (`!BoltNetwork.isClient`).

## Build (GitHub Actions only, about 3 minutes)
- `build.yml` runs on every push to `claude/**`. It downloads 3 files of the free dedicated server (app 2465200) with DepotDownloader, makes the C# reference files with RedLoader's own Cpp2IL and Il2CppInterop, compiles, and throws them away.
- `[release]` in the commit message publishes `ExpandedCore.zip` (players) and `ExpandedTest.zip` (test PCs: all three mods, scripts, checklists) as pre-release `test-runN`. `[api]` prints what the two lookup files list; read them with `gh api .../actions/jobs/<id>/logs | grep API`.
- Reference files come from the server program. The proof mod built from them loads on both test PCs.

## Facts
- RedLoader packets are not re-sent when lost, and the host relays them unchecked: confirm (`Delivery.cs`) and validate on the host.
- RedLoader's first start on a PC downloads Unity files and makes its own reference files: it takes minutes.
- `CoopServerCallbacks.Connected` = a guest connected to the host; `connection.Disconnect(CoopKickToken)` = what the game uses to kick.
- All saving goes through `SaveGameManager.Save(string, string, bool)`, loading through `Load(string, SaveGameType)`.
- Host menu by code: `MultiplayerButton`, `HostButton`, `NewGameButton` (never `ContinueButton`: it opens saves), mode (`NormalButton`, `PeacefulButton`...), `StartHostButton` (opens the lobby), `StartGameButton`. "Friends Only" is the game's private flag, the console sets Steam's own "private" on top.
- Lobby: Steam announces the start once (`LobbyGameCreated`), and only an enabled `CoopLobbyDialogGui` hears it. A guest who just joined misses it and waits for ever; `CoopLobbyManager.ActiveServerId()` is valid once the game runs, `OnActiveGameStarted()` starts the join again.
- Cutscenes (`Intro.cs`): the game's skip only ends one part of the crash. `OpeningCutscene.TransitionToCrashCutscene()` and `CrashCutsceneBase.CrashWakeUpFinalize()` are their natural ends.
- `TimeOfDayHolder.GetHoursCached()` gives whole hours only, use `GetTimeOfDay()`. Item and character names have no spaces.
- `LobbyInviteDialogController.OnOption2` ERASES the guest's save for that world. Only options 1 and 3 just join.
- Lobby: Steam announces the start once (`LobbyGameCreated`), and only menus that are open by then hear it (`CoopLobbyBrowser` joins, `CoopLobbyDialogGui` only shows it). A guest who just joined can miss it and waits for ever; `CoopLobbyManager.ActiveServerId()` is valid once the game runs, `CoopLobbyManager.OnActiveGameStarted.Invoke()` tells them again (read in the calls, not yet run).
- Island anger (0 to 1) only ever rises, confirmed in the game: +0.05 per cannibal a player kills (for good, also after reloading), +0.02 per village sighting, +0.033 per day after day 2 (0.14 on day 1, 0.24 on day 5, 0.273 on day 6, same kills); trees cut add too (formula). Peace needs a layer of our own.
- After 2 kills the 2 family members near: fear 22 to 58 within 60 s, anger 50 to 45 (one measurement, killed by command, the player stood near).
- A family id is made per village, patrol, search party and spawner point. Measured: 239 families for 931 cannibals and 59 villages, largest 12, none in two villages. A tribe needs a layer of our own.
- RedLoader's message box (`GenericModalDialog`) is no dialog of the game and has no gamepad support: always use `Box.Show` (`mods/Shared/Box.cs`).
- Stats of a character have the type's name: `AngerStat`, `FearStat` (0 to 100, both fade by themselves), `HealthStat`.
- The first use of a game type can cost up to 80 ms: do it while loading (`CharacterLog.Warm`) or in `IFeature.Prepare`. `core cost` splits a frame over 1 ms (`LongFrame.cs`) and only fails for the feature's own part, compiling included; each one is a `long frame` line in `core.log`. "waiting" with "compiling" or "loading X" = the first use read a DLL of the game from the disk; `LoadedCode.cs` reads them at the start.
- Guests only get "is angry" and "is scared" of a character over the network, no numbers. `IPlayerState.PlayerArmourIds` = armour of other players.
- Refusing `SaveGameManager.Load` makes the game go on with an empty world under the refused number.
- Mod data is loaded with the world on the host, and guests save and load their own copy: ignore it there.
- The game's own help for a stuck character (`VailActor.CheckForMovementProgress`): ends the walk (`InterruptReason.MovementStuck`) and, if no player looks, snaps to the walkable ground next to it. Then it starts the same walk again. Kelvin's orders are separate from his walk, so `InterruptCurrentAction` and `SetPositionAndRotation` keep them (read in the calls).
- Walls do not stop Kelvin and Virginia: their layer (19 Character) collides with nothing (measured), only the map of walkable ground leads them. A position under the ground is lifted by the game within seconds. The step itself is `VailActor.MoveState.Move`, called by `Tick`; `VailActor.MoveActor` is called by nobody.
- `criticalKnockdown` of `ServerProcessImpact` brings nobody down (run in the game). Nor do the status `KnockDown` and staggers (run). `VailActor.PerformAction(group, stimuli, thought, false)` starts any action at once, without its conditions (run with Virginia). The reaction `Got Hit Explosion` brings a normal cannibal down for about 10 s, FacelessMale only staggers (run); `Trip and Fall` runs but leaves him standing. All names: `core guns falls` writes them to `core.log`.
- The game itself makes damage x5 for somebody who is not in a fight (states World and OnTree, measured).
- A cannibal who cannot hurt a player in god mode leaves the fight after about 30 s and walks away: spawn right before he is needed.
- Step files: indented lines are skipped when a line of their block failed.
- `GraphNode.Area` is the same number for all ground one can walk between: use it to put nobody into a closed place.
- Only characters near a player have a body (`VailActorManager.FindActiveActor`), the others are data and move without obstacles. Kelvin is in state `Injured` until a player helps him up.
- A bullet's way (read in the calls): `DamageNode.OnImpact` on the PC that shoots, then `VailActor.OnImpactServer`, or `OnImpactClient` which sends a `VailHitEvent`; both end in `VailActor.ServerProcessImpact` and `DamageActor` on the host. The event has no gun, only the kind of bullet.
- Never patch tiny or empty game methods: the compiler merged equal ones, so one patch hits thousands (`ProjectileImpactObject.OnDamageSuccess` is shared by 13566 callers). `callers X` in the lookup shows it.
- Full health in a two-player game: normal cannibals 100, Elise 120, FatMale and FatFemale 170.
- `game aiarmortier 0` to `4` sets the armour cannibals spawn with (from the wiki, not run).
- Virginia: full health 120; the game lets her stand up from state `Dying` at about 30 health, and heals her there by itself (2 to 27 in 50 s). Her actions ("groups") have names such as `Shoot Enemy` with the animations `AimAndFirePistol` and `AimAndFireShotgun`. Every shot of an NPC's gun goes through `RangedWeapon.Sons_Ai_Vail_IVailRangedWeapon_Shoot` on the host. `IPlayerState.Dying` is 1 for a player on the ground.
- Do not patch `VailControllerBase.Run` or `IsValidStimuli`: called for every character, every frame.
- Fear 90 and more lets normal cannibals flee by themselves ("Flee Area", priority High, read in the data); raising `FearStat` is enough, no swapped action needed.
- Raids: `VailWorldEvents.Update` (host) picks the day's events by island anger and starts each with `RunEvent`; `CreateSearchParty` makes the people with `spawnCount` to `spawnCountMax` of the event, as a new family that starts at a village near a player. A raid during sleep goes through `TryGetSleepInterruptEvent` and `SleepInterruptEvent` and not through `RunEvent` (all read in the calls, not run).
- `VailActor.UniqueId` stays with somebody, his body (`VailActor` object) is used again for others. `WorldSimActor.SetDestination` lets somebody without a body walk.
- Never use the start argument `--savegame`: it loads a single-player save.
- How a character chooses (read in calls and data): `ChooseNextAction` goes through the groups of his state by priority, tests the conditions (they are "unless" conditions; `ActorPassesConditions(..., false)` true = allowed) and ends in `PerformAction`, which is only called when something new begins. `Cannibals.cs` swaps the action there. The game's own "surround target" is there but switched off (priority Ignored). Below about 40 anger they do not attack.
- The first time our code calls a game method costs compiling (17.7 of 28 ms at the rescue's first hop, measured).

## State
- 2026-12-25: proof mod passed on both test PCs. Test console 0.3.0: all host menu pages, intro skipping, clock, names and spawn messages fixed after its first game test; these fixes, the invite and the join are **not yet run in the game**.
- 2026-12-25: core 0.1.0 passed on both test PCs (join, late join, refusals, blocked load, backup, save). 0.1.1 fixes: fear and anger were not read, long frames, the game's "kicked" box over ours, clicks not seen. Next: "Retest of 0.1.1" in `docs/TEST-CORE.md`.
- Open: RedLoader's MODS window did not react to the mouse on one test PC; `clicks on` shows why.
- Rescue (step 2) **works in the game** (test-run66, `core.log` checked): stuck is noticed after 20 s of wanting to walk; the hop freed Kelvin (twice) and Virginia, the teleport each of them once, 14 to 41 s after the first step, while the test still held them. Kelvin's order was kept, nobody was rescued without a reason. Not proven: that a nudge alone helps (there the test itself lets go after the nudge), being under the map (the game was faster), in deep water, and a natural obstacle. Open, small: single frames of 28 to 37 ms at some rescue steps, mostly not the mod's own time (at most 14 ms). Fixed after it, unit test only: Virginia rested at her goal after a teleport and got a second, needless one when she set off.
- The lobby repair works in the game (host waits for the guest, guest repairs a missed start).
- Guns in the game (test-run43): headshots kill in one, with helmet and for big ones too, body shots as designed, host and guest. Fixed after it, **not proven in the game**: leg shots bring down (`LegShots.cs`: the reaction to an explosion, seen to work in the trial `core guns falls`, not yet after a real leg shot; big ones only stagger) and never kill at once, armour hits of the shooter keep their "armour" (armour calls `OnImpact` of the body behind it with itself as sender), FacelessMale counts as big. Next: part 10 of `docs/TEST-ROUND7.md`.
- Virginia (step 4): **works in the game**: fighting with the game's own `AimAndFire...` action (`VailActor.PerformAction`, `TryRunGroup` always refuses), gun rules, quiet without enemies, guarding on host and guest, going down, being helped by host and guest, getting up alone after 3 minutes and weak at first. Open: at both shots of round 5 the muzzle was about 100 degrees off; now she turns to the enemy first (`MoveState.AddYaw`) and the log measures body, arms and gun apart: **not run yet**. Next: part 11 of `docs/TEST-ROUND7.md`. Missing: a "hold fire" order; only pistol and shotgun.
- Left from step 3 for later: gunshots that attract tribes, fear of guns, panic after a headshot (5 and 6).
- Cannibals (step 5: split between players, turns and a limit of attackers, going around, bolder, retreat and return with help, a few more against several players; levels off, normal, smart, brutal, set by the host): steering, going around, splitting, one retreat and return **work in the game** (test-run83, 26 of 26 swapped actions taken). Fixed after it, **not yet run**: the fight also begins when they chase or circle a player in anger, the retreat is a real run (the game's name is `FleeFromStimuli`), whoever lost heart is rallied as a helper, first-use long frames. Calm cannibals (anger under 40) never attack by themselves: tests use `enemies angry`. Not tested: calm ones joining, a player on the ground as bait, solo, normal and brutal.
- Tribes (step 6): built, unit tests only, **not yet run in the game**. Next: `docs/TEST-ROUND7.md`. A tribe = one of 6 areas of villages. Fear and hatred are kept per tribe and per player (a hash, no account), and fade by half in 3 and 5 days. One who saw a kill may run home; the tribe learns only what he saw, only when he gets there. Island anger is not touched: afraid tribes refuse raids instead. Missing: raids during sleep, dropping the weapon, respect for sparing somebody (step 7), gunshots that attract or scare.
- Next: step 7, respect, alliances, dark cloth, map icons.
