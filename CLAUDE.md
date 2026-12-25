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
- `mods/ExpandedProof/`: the proof mod (test only, never for players). `Network.cs` messages + allowlist, `Saves.cs` save lock patches + save check, `SaveLock.cs` / `Allowlist.cs` / `Delivery.cs` plain logic with unit tests.
- `mods/TestConsole/`: test PCs only, a package of its own, **never in a player's download**. `FastJoin.cs` main menu to a private game for two, `World.cs` cheats that check themselves, `Commands.cs` the command list, `Job.cs`/`Step.cs` commands over many frames, `Inbox.cs` commands from `tools/console.ps1`. Guide: `docs/TEST-CONSOLE.md`.
- `tests/`: `ExpandedProof.Tests` (`dotnet test`), `ally-test.ps1` and `console-test.ps1` (test the two scripts with a made-up game folder).
- `tools/ally.ps1`: on a test PC: backup, install, allow, command, check, report, remove. `docs/TEST-PROOF.md`: the checklist.
- `tools/get-references.sh` + `tools/InteropGen`: make the files to compile against. `tools/ApiDump` + `tools/api-lookup.txt`: print signatures of game types. `tools/InteropGen/Calls.cs` + `tools/calls-lookup.txt`: print which game methods a method calls, to learn what a button or debug command does.

## Build (GitHub Actions only, about 3 minutes)
- `build.yml` runs on every push to `claude/**`. It downloads 3 files of the free dedicated server (app 2465200) with DepotDownloader, makes the C# reference files with RedLoader's own Cpp2IL and Il2CppInterop, compiles, and throws them away.
- `[release]` in the commit message publishes `ExpandedProof.zip` and `ExpandedTestConsole.zip` as pre-release `test-runN`. `[api]` prints what the two lookup files list; read them with `gh api .../actions/jobs/<id>/logs | grep API`.
- Reference files come from the server program. The proof mod built from them loads on both test PCs.

## Facts
- RedLoader packets are not re-sent when lost, and the host relays them unchecked: confirm (`Delivery.cs`) and validate on the host.
- RedLoader's first start on a PC downloads Unity files and makes its own reference files: it takes minutes.
- `CoopServerCallbacks.Connected` = a guest connected to the host; `connection.Disconnect(CoopKickToken)` = what the game uses to kick.
- All saving goes through `SaveGameManager.Save(string, string, bool)`, loading through `Load(string, SaveGameType)`.
- Host menu by code: buttons `MultiplayerButton`, `HostButton`, `NewGameButton` (never `ContinueButton`: it opens saves), then `MultiplayerMenu.ShowNewSaveSlot()` and `ShowLobbyMenu()`; the lobby window makes the Steam lobby by itself, `OnStartClicked()` starts. Run up to `HostButton`; the pages after it are being listed.
- `LobbyInviteDialogController.OnOption2` ERASES the guest's save for that world. Only options 1 and 3 just join.
- Never use the start argument `--savegame`: it loads a single-player save.

## State
- 2026-12-25: proof mod 0.1.0 loads on both test PCs; `docs/TEST-PROOF.md` is being worked through. If it fails, stop and rethink before building features.
- 2026-12-25: test console 0.1.0 loads; `host` stopped after `HostButton` (fix committed, not built, waits for the list of the next pages). World commands not yet run. Next: `docs/TEST-CONSOLE.md` on both test PCs.
