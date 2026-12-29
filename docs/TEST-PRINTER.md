# Test of the 3D printer at the base

Rounds of test-run352 and test-run420: found, offered, broken, laptop taken, the page closed and open, printing in a bunker and placing both blueprints WORK. Building, wires and printing at home were never reached: in test-run420 the test took the blueprint a second before the print was over, and the game then kept that printer as used for ever. `console X` and `ally X` as in `TEST-ROUND7.md`. New world only, private, only the two test accounts.

## Solo, one PC
1. `console host alone`, then `console run printer-solo.txt` (about 10 minutes, needs nobody).
2. No FAIL is wanted (the line with `!` has to fail and counts as passed). Copy every one, and the `printers:` lines of `core.log`.

## Co-op, only when solo went well
3. `console host` and `console guest`. Both in the game: host `console run printer-host.txt`, guest `console run printer-guest.txt` at the same time. On the host `done home` may FAIL when the guest is quicker in taking it.

## What it means
- `ready`: the game's own printers were found and the blueprint is on their laptops. On a FAIL nothing else counts. If the printers only exist while somebody is in their bunker, `status` says `NOT ready` until then: go into a bunker with a 3D printer and start again.
- `page closed`, `page open`: the page in the blueprint book, in normal and creative mode, for printer and laptop.
- `printed`: finished, and 100 ml of resin are gone. The game has the thing on the plate from the start of a print, so "on the plate" alone does not mean finished (`PrinterPlate.cs`). `free`: nothing prints and nothing lies on the plate.
- `supply`, `putup`, `current on`: give things, put up both devices, give power by command. Each part of the test runs also when one before it failed; "given by command" or "put up by command" in the log says that the real way did not work.
- `break` while it prints: nobody loses a print, so it stays (`back` must be PASS there).
- `gone`, `loose 2`: broken, and parts and laptop lie there. `back`: complete again after everybody was more than 60 m away; `goto start` goes back to where the player was before `goto bunker` for that (`goto apart` alone only moves a few metres).
- `homes 2`: both were built and have the real printer and laptop in them. `power`, `linked 1`: the wires work.
- `waits home` after `current off`, `printing home` after `current on`: the print waited and went on. `power off` after `unwire`: the wires really count.
- `saved`: what goes into the world can be read again. It is not a real save.

## What no script can check, by hand once
- **Save and reload** of the test's own new world: printer, laptop, resin, a print that is half done, a printer in an unfinished blueprint, parts on the ground. Everything there once, nothing twice.
- Looks, one screenshot each: the paper on the plate and in the hand, the three things on the inventory mat (do they overlap something?), the page in the book, the ghost and the rebuilt printer on a floor.
- Real wires from a solar panel, with the wire item. The key hints at the rebuilt laptop and printer, the reload key with two printers on one laptop, the message with two laptops on one wire.
- Breaking a bunker printer with a real axe (three hits), the sounds.
- With a gamepad: next print, start, reload button.
