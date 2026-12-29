# Test of the Knight V in the inventory

`console X` and `ally X` as in `TEST-ROUND7.md`. New world only, private. Only if old saves changed (`ally check`): stop at once.

## One PC alone
1. `console install`, `ally check`, `console host alone`: PASS.
2. `console run knightbag-solo.txt` (about 4 minutes). `knightbag key` gives the key E to the game's input by itself, the window need not be in front.
3. Two pictures: with the Knight V in the hands (`core knightbag offered`): the prompt at the bottom right, key picture and text next to each other, on nothing else. `knightbag-open.jpg` (made by the script): the Knight V lies in plain view, usually on the ground left below the bag, on nothing else, right way up, not huge or tiny.
4. `ally command save`, wait 5 s, load the same test world (`TEST-CORE.md`, step 9), `console run knightbag-reload.txt`. **The most important step**: other mods lose it here.
5. By hand, if somebody is there: E next to a door or a thing on the ground must do only that; a real mouse click in the inventory; a gamepad shows A instead of E and A stores it.

## Two PCs (only when that passed)
Both in the game: `console run knightbag-host.txt` and `console run knightbag-guest.txt` at the same time. Then each PC looks at the other player: nobody holds a stored Knight V.

## Report
The FAIL lines, the lines `knight v:` of `core.log`, both pictures. The first of those lines (`the game's data`) also when all passed.
