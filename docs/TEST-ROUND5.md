# Test round 5: the rescue of Kelvin and Virginia

Core 0.4.1, console 0.6.1. `console X` means `powershell -ExecutionPolicy Bypass -File .\console.ps1 X` in the unzipped `ExpandedTest.zip`, `ally X` the same with `ally.ps1`. New world only, private, only the two test accounts.

The game never holds these two with walls, so the console now takes their steps away while they want to walk. They run on the spot as against a rock until something puts them elsewhere. There is one turn between the PCs: **A** (both in the game). A step fails: go on, unless old saves changed (`ally check`), then stop at once.

## Host
1. Game closed, unzip into a new folder, `console install`, `ally check`: PASS. Then `console host` (the guest runs `console guest`). `console report` shows `PASS loaded: ... 0.4.1`. Tell the guest: **A**.
2. `console run round5-host.txt` (about 15 minutes, up to 30 if rescues fail; needs nobody). No screenshots needed.
3. Close the game, `ally check`, `console report`.

## Guest
1. Game closed, unzip into a new folder, `console install`, `console guest`.
2. On **A**, at the same time as the host: `console run round5-guest.txt` (needs nobody).
3. Close the game, `ally check`, `console report`.

## What it means
- `rescued kelvin nudge`, `hop`, `teleport`: PASS only when the core freed him and that was the last step it needed.
- `got out before any rescue`: the game itself was faster. For `map` and `water` that is no bug, for the others copy the line.
- `0 steps taken away`: the game moves them in another way than expected; the `put back` number then shows whether they were held in spite of that.
- `core rescue quiet`: PASS (nobody is rescued without a reason).
- `core cost`: a FAIL is a finding, copy the line.

## Report, one per PC
- PASS or FAIL per command that is not PASS, with its line.
- Host: the whole `core.log` and `console.log` as files. The lines `rescue: looks at` say every 4 seconds what the rescue saw and decided.
- Guest: the `where kelvin` lines, `core cost` and `long frame` lines.
