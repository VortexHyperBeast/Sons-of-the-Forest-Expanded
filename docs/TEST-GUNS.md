# Test of leg shots and armour

New world only, private, console commands only. `console X` and `ally X` as in `TEST-ROUND7.md`.

- One PC: `console host alone`, then `console run guns-solo.txt` (about 5 minutes).
- Two PCs: both in one world, `console run guns-host.txt` and at the same time `console run guns-guest.txt`.

## What it means
- `core guns fell` (host): his head really went below 45 % of its height. In the solo rounds: down after 1.6 s, up again about 9.4 s later. Big ones only stagger: `core guns staggered`.
- `core guns lying`: the same as this PC shows it, so also on the guest: the head is less than 0.6 m above his feet.
- `core guns bare body`: he wears nothing on the body on this PC. `! core guns bare body` before the shot shows that there was a plate at all.
- `guns stripped guest` and `guns stripped virginia`: armour the host took off after their hit. In `core.log`: `armour of ... taken off after a hit by ..., off now: True`.
- `armour any 2` only dresses him on the PC where it runs, so in co-op both do it. Both should find the same pieces; compare the `wears` lines. If they differ, a FAIL of `bare` on the other PC means nothing.

## Report
The FAIL lines and all lines with `guns:` around them in `core.log` of both PCs.
