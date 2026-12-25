# Test round 7: fear and tribes, then the fixes after round 6

Two parts: first **solo** on one PC, and only when that works **co-op** on both. `console X` means `powershell -ExecutionPolicy Bypass -File .\console.ps1 X` in the unzipped `ExpandedTest.zip`, `ally X` the same with `ally.ps1`. New world only, private, only the two test accounts. Console commands only, no clicking. When a step fails the script goes on by itself, and `SKIP` lines belong to the FAIL above them. Only if old saves changed (`ally check`): stop at once.

## Solo, one PC
1. Game closed, unzip into a new folder, `console install`, `ally check`: PASS.
2. `console host alone`: PASS. It opens a private new world for two, but invites nobody. `console report` shows `PASS loaded: ... 0.7.3` and no line `stay as in the game`.
3. `console run round7-solo.txt` (needs nobody, about 25 to 35 minutes).
4. Close the game, `ally check`, `console report`.

## Co-op, both PCs (the solo part went well with test-run100)
There is one turn between the PCs: **A** (both in the game).
1. Both: game closed, unzip into a new folder, `console install`, `ally check`: PASS.
2. Host `console host`, guest `console guest`. Both in the game: **A**.
3. On **A**, both at the same time: host `console run round7-host.txt`, guest `console run round7-guest.txt` (needs nobody, about 15 to 20 minutes).
4. Both: close the game, `ally check`, `console report`.

## What it means
Fear and tribes: all new, it has never run in the game. While `core tribes watch` is on, whatever normally happens by chance always happens, and the way home is ten times shorter.
- `core tribes watch`: villages, tribes and armour of the game were found, raids can be changed. On a FAIL the rest means little.
- `saw`, `ran`: a kill was seen, one of them ran. `away`: he got 55 m away from everybody. `home`: he came home and told it. If `ran` is PASS but `away` is not, copy the `tribes:` lines of `core.log`: they say how often he was pushed, and whether the game did it.
- `apart`: whoever runs home was never moved by the fight as well, and whoever fetches help was not sent home.
- `knows host`, `knows guest`: the tribe remembers the player who killed. In co-op this must be the guest.
- `stopped`: he died on the run, his tribe learned nothing.
- `news ...` on the guest: the guest got the same message as the host.
- `refused`, `allowed`, `larger`: a tribe that is afraid does not send its raid, a calm one does, one that hates sends more. `core tribes raid` says what the game answered.
- `armour 1`, in co-op `armour 2`: the armour of every player is seen by the host. Then somebody alone runs at the sight of it.
- `saved`: what the tribes know can be written into the world and read again.

Cannibals, once more after the fixes: the fight begins when they chase or circle a player, a hurt one really runs, and whoever lost heart comes along as a helper. When one of them begins an action, the mod swaps it for another action of his own.
- `core cannibals steers` is the one everything rests on: the game does at least 8 of 10 swapped actions. On a FAIL copy the line and ten lines `cannibals:` of `core.log`; the other cannibal checks then mean nothing.
- `untouched`: with the level off nothing is swapped.
- `limit`: how many attacked one player at the same time. `around`: somebody went to his player's side or back. `split`: they went for both players in at least half of the looks. `bolder`: those whose turn it is attack more often than with the level off (whoever waits for his turn is not counted); "nothing seen" or fewer than 8 choices means the fight was too short, not that it is wrong.
- `split` and `joined` are checked in co-op only; `joined`: calm ones near came because two players are there. `retreats`, `returns`, `helped`: one at 25 % health ran away, came back, and brought somebody. It is done twice: one PASS of `helped` is enough.
- `enemies ...` lines only set up the fight. A FAIL there is a fault of the test: copy it.
- `enemies seen` on the guest: the fight moves there too.

Guns:
- `core guns fell`: a leg shot brought a normal cannibal to the ground. PASS only when his head really went down (below 45 % of its height); the line also says how long the game called it lying and whether his bones were moved (`bones were CullUpdateTransforms` = nobody looked, the test moves them itself). `core guns staggered`: big ones do not fall.
- `shoot pistol leg lives`: one leg shot never kills somebody healthy.
- `shoot pistol plate lives`, then `body 1-2`: armour costs one shot more. The `guns: shot at` line must say `armour True`. After it a line `armour taken off ... off now: True` or `came off by itself`. "no free line to the body" = the plate is still on him, a fault of the mod.
- `guns-solo.txt` runs only these, about 3 minutes.
- `too late, the host is already at ...`: the guest was slower than the host's wait.

Virginia (co-op only):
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
