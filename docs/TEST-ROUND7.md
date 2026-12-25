# Test round 7: fear and tribes, then the fixes after round 6

Core 0.7.1, console 0.9.1. `console X` means `powershell -ExecutionPolicy Bypass -File .\console.ps1 X` in the unzipped `ExpandedTest.zip`, `ally X` the same with `ally.ps1`. New world only, private, only the two test accounts. Console commands only, no clicking.

There is one turn between the PCs: **A** (both in the game). A step fails: the script goes on by itself, and `SKIP` lines belong to the FAIL above them. Only if old saves changed (`ally check`): stop at once.

## Host
1. Game closed, unzip into a new folder, `console install`, `ally check`: PASS. Then `console host` (the guest runs `console guest`). `console report` shows `PASS loaded: ... 0.7.1` and no line `stay as in the game`. Tell the guest: **A**.
2. `console run round7-host.txt` (needs nobody, about 30 to 40 minutes).
3. Close the game, `ally check`, `console report`.

## Guest
1. Game closed, unzip into a new folder, `console install`, `console guest`.
2. On **A**, at the same time as the host: `console run round7-guest.txt` (needs nobody).
3. Close the game, `ally check`, `console report`.

## What it means
Parts 1 to 8, fear and tribes: all new, it has never run in the game. While `core tribes watch` is on, whatever normally happens by chance always happens, and the way home is ten times shorter.
- `core tribes watch`: villages, tribes and armour of the game were found, raids can be changed. On a FAIL the rest means little.
- `saw`, `ran`: a kill was seen, one of them ran. `away`: he got 55 m away from everybody. `home`: he came home and told it. If `ran` is PASS but `away` is not, copy the `tribes:` lines of `core.log`: they say how often he was pushed, and whether the game did it.
- `apart`: whoever runs home was never moved by the fight as well, and whoever fetches help was not sent home.
- `knows host`, `knows guest`: the tribe remembers the player who killed. In part 5 this must be the guest.
- `stopped`: he died on the run, his tribe learned nothing.
- `news ...` on the guest: the guest got the same message as the host.
- `refused`, `allowed`, `larger`: a tribe that is afraid does not send its raid, a calm one does, one that hates sends more. `core tribes raid` says what the game answered.
- `armour 2`: both players' armour is seen by the host. Then somebody alone runs at the sight of it.
- `saved`: what the tribes know can be written into the world and read again.
Part 9, cannibals, once more after the fixes: the fight begins when they chase or circle a player, a hurt one really runs, and whoever lost heart comes along as a helper. When one of them begins an action, the mod swaps it for another action of his own.
- `core cannibals steers` is the one everything rests on: the game does at least 8 of 10 swapped actions. On a FAIL copy the line and ten lines `cannibals:` of `core.log`; the other cannibal checks then mean nothing.
- `untouched`: with the level off nothing is swapped.
- `limit`: how many attacked one player at the same time. `around`: somebody went to his player's side or back. `split`: they went for both players in at least half of the looks. `bolder`: more attacks and less waiting than with the level off; "nothing seen" or fewer than 8 choices means the fight was too short, not that it is wrong.
- `joined`: calm ones near came because two players are there. `retreats`, `returns`, `helped`: one at 25 % health ran away, came back, and brought somebody. It is done twice: one PASS of `helped` is enough.
- `enemies ...` lines only set up the fight. A FAIL there is a fault of the test: copy it.
- `enemies seen` on the guest: the fight moves there too.

Part 10, guns:
- `core guns fell`: a leg shot brought a normal cannibal to the ground (about 10 s). `core guns staggered`: big ones do not fall.
- `shoot pistol leg lives`: one leg shot never kills somebody healthy.
- `shoot pistol plate lives`, then `body 1-2`: armour costs one shot more. The `guns: shot at` line must say `armour True`.
- `too late, the host is already at ...`: the guest was slower than the host's wait.

Part 11, Virginia:
- `virginia lies`, on both PCs: her head is less than 0.8 m above the ground. In round 6 the guest saw her standing. On a FAIL on the guest copy the lines `virginia: is down but stands here` and `virginia: lies on the ground here now` from its `core.log`: they show both poses and how many tries it took.
- `until 20 virginia up`, and `until 90 virginia up` when the guest helps: she gets up after help.

All parts:
- `core cost` fails when a feature's own part of a frame is over 1 ms: a finding, copy the line.
- `enemies ...`, `spawn ...` and `wear` only set up the test. A FAIL there is a fault of the test: copy it.

Not tested here: a real save and reload with news on the way, how often all this happens in normal play, fading over days, raids while sleeping (the game chooses those in another way, they stay as they are), and Virginia's aim, which passed in round 6.

## Report, one per PC
- The lines that are FAIL (not the SKIP ones).
- In one sentence, if somebody watched: does the runner look like he flees, or does he stop, twitch or turn back?
- In one sentence: how does a fall after a leg shot look, natural, or does he snap or slide?
- `core.log` and `console.log` as files.
