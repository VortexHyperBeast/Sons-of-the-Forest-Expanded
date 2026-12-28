# Test: storage carts (cargo golf cart, cargo cart)

Part of the combined round: first **solo** on one PC, only then **co-op**. `console X` means `powershell -ExecutionPolicy Bypass -File .\console.ps1 X` in the unzipped `ExpandedTest.zip`, `ally X` the same with `ally.ps1`. New world only, private, only the two test accounts. Only if old saves changed (`ally check`): stop at once.

## Solo, one PC
1. `console host alone`: PASS.
2. `console run carts-solo.txt` (needs nobody, about 4 minutes). Small pictures while it waits 15 seconds: golf cart with empty crates (part 1: they must stand on the roof, without a gap), with three logs (part 3), cargo cart (part 4), window (part 5), and one while the golf cart drives (part 6).
3. Blueprint book: turn to the last pages. Is "Cargo cart" there, with a drawing and what it needs? If somebody is at the PC: place it, build it from sticks and logs, and check with `console core carts count N` that the finished one is a cargo cart (N = one more than before).
4. Save this test world, main menu, load **this same world**, then `console core carts list`: the same things are in the same carts, and `golf` holds its logs. If saving needs a click, leave it out and say so.
5. `console report`.

## Co-op, both PCs (after the solo part)
1. Host `console host`, guest `console guest`.
2. At the same time: host `console run carts-host.txt`, guest `console run carts-guest.txt` (about 4 minutes). One picture on the guest while the golf cart drives: is the cargo cart behind it, on the ground, without shaking?
3. `console report` on both.

## When something fails
- "no prompt right now": the text behind it says how far, how straight the player looks and what the game offers.
- Crates in the wrong place or too big: copy the `carts dump` lines of `core.log` (or run `console core carts dump`) and send the picture.
- `use` says "no prompt": was the player really next to the cart and looking at it?
- `makegolf` fails: the game has no golf cart to copy, use a real one on the golf course.

## By hand, once
Mouse and gamepad in the window, E at the crates and at the seats (both must work), driving with carts behind, hills, pushing a cargo cart by its handles, grabbing the handles of a pulled one (lets it go), all four seats with crates on the roof.
