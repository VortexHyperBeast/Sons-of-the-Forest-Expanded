# Test round 7: fear, and cannibals who warn their tribe

Core 0.7.0, console 0.9.0. `console X` means `powershell -ExecutionPolicy Bypass -File .\console.ps1 X` in the unzipped `ExpandedTest.zip`, `ally X` the same with `ally.ps1`. New world only, private, only the two test accounts. Console commands only, no clicking.

There is one turn between the PCs: **A** (both in the game). A step fails: the script goes on by itself, and `SKIP` lines belong to the FAIL above them. Only if old saves changed (`ally check`): stop at once.

## Host
1. Game closed, unzip into a new folder, `console install`, `ally check`: PASS. Then `console host` (the guest runs `console guest`). `console report` shows `PASS loaded: ... 0.7.0` and no line `stay as in the game`. Tell the guest: **A**.
2. `console run round7-host.txt` (needs nobody, about 10 to 15 minutes).
3. Close the game, `ally check`, `console report`.

## Guest
1. Game closed, unzip into a new folder, `console install`, `console guest`.
2. On **A**, at the same time as the host: `console run round7-guest.txt` (needs nobody).
3. Close the game, `ally check`, `console report`.

## What it means
Everything here is new and has never run in the game. While `core tribes watch` is on, whatever normally happens by chance always happens, and the way home is ten times shorter.
- `core tribes watch`: villages, tribes and armour of the game were found, raids can be changed. On a FAIL the rest means little.
- `saw`, `ran`: a kill was seen, one of them ran. `away`: he got 55 m away from everybody. `home`: he came home and told it. If `ran` is PASS but `away` is not, copy the `tribes:` lines of `core.log`: they say how often he was pushed, and whether the game did it.
- `apart`: whoever runs home was never moved by the fight as well, and whoever fetches help was not sent home.
- `knows host`, `knows guest`: the tribe remembers the player who killed. In part 5 this must be the guest.
- `stopped`: he died on the run, his tribe learned nothing.
- `news ...` on the guest: the guest got the same message as the host.
- `refused`, `allowed`, `larger`: a tribe that is afraid does not send its raid, a calm one does, one that hates sends more. `core tribes raid` says what the game answered.
- `armour 2`: both players' armour is seen by the host. Then somebody alone runs at the sight of it.
- `saved`: what the tribes know can be written into the world and read again.
- `core cost` fails when a feature's own part of a frame is over 1 ms: a finding, copy the line.
- `enemies ...`, `spawn ...` and `wear` only set up the test. A FAIL there is a fault of the test: copy it.

Not tested here: a real save and reload with news on the way, how often all this happens in normal play, fading over days, raids while sleeping (the game chooses those in another way, they stay as they are).

## Report, one per PC
- The lines that are FAIL (not the SKIP ones).
- In one sentence, if somebody watched: does the runner look like he flees, or does he stop, twitch or turn back?
- `core.log` and `console.log` as files.
