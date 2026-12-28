# Test of the Knight V in the inventory

`console X` and `ally X` as in `TEST-ROUND7.md`. New world only, private. Only if old saves changed (`ally check`): stop at once.

## One PC alone
1. `console install`, `ally check`, `console host alone`: PASS.
2. `console run knightbag-solo.txt` (about 4 minutes). `knightbag key` fails with "not in front" when the game is in the background: bring it to the front and run that line again, it is the only proof of the real key.
3. Two pictures: with the Knight V in the hands (`core knightbag offered`): the prompt at the bottom right, key picture and text next to each other, on nothing else. With `knightbag open`: the Knight V lies in the inventory, on nothing else, right way up, not huge or tiny. Then `knightbag close`.
4. `ally command save`, wait 5 s, load the same test world (`TEST-CORE.md`, step 9), `console run knightbag-reload.txt`. **The most important step**: other mods lose it here.
5. By hand, if somebody is there: E next to a door or a thing on the ground must do only that; a real mouse click in the inventory; a gamepad shows A instead of E and A stores it.

## Two PCs (only when that passed)
Both in the game: `console run knightbag-host.txt` and `console run knightbag-guest.txt` at the same time. Then each PC looks at the other player: nobody holds a stored Knight V.

## Report
The FAIL lines, the lines `knight v:` of `core.log`, both pictures. The first of those lines (`the game's data`) also when all passed.
