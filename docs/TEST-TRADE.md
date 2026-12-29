# Trading with tribes (step 8)

One PC, a new world: `console host alone`, then `console run trade-solo.txt` (about 10 minutes; part of `console round`). In co-op only when that works: `trade-host.txt` and `trade-guest.txt` together. In its first round (test-run296) the trader never came nearer than 8 m, so the window closed at once: it closes further than 6.5 m from him. If he does not come, `until ... trade near 5` fails and `core trade bring` puts him next to the player: its text says "BY COMMAND", and everything after it is tested all the same. Send both texts: they say where he wants to go and what he does.

Stutters: a deal and a hint should not make a frame over 3 ms of our own (`long frame, trading: a deal` in `core.log`). The line "the hidden place ... is on the map, looking for it took ... ms, the game's part ... ms" tells ours and the game's apart.

| Part | Right when |
|---|---|
| 1 | nobody trades with players they only tolerate |
| 2 | one of a friendly camp comes to within 5 m and stands still, with a sack on his back and an orange bag on the map |
| 3 | "E" appears in front of him, the window opens. Tape for meat alone is refused and all 4 pieces of meat are still there; for pills it works: 2 pills left, 1 tape, their stock is one less |
| 4 | made-up requests change nothing |
| 5 | with an ally: three creepy skins for a hidden place; `hidden` names another place after it |
| 6 | a trader comes out of the wood, about 100 m, and stops at the player |
| 7 | after two hits nobody trades |

Pictures: `trade-sack`: a round brown sack with a rope on the upper back, not inside the body, not floating, not white or pink. `trade-window`, `trade-agreed`: icons, numbers and names readable, nothing on top of something else; the button "Agree" is orange only in the second one.

A FAIL at `trade prompt` alone can also mean that he turned or stood behind something: look at `core trade status`.

## Only by hand
- Mouse and gamepad in the window (stick, D-pad, A, X, B). Esc must not open the game's menu.
- Does he look at the player? Does he stand naturally or slide?
- Are the prices fair? One circuit board costs 10: two grenades, or a grenade and four rounds of 9 mm.
- The new place on the GPS after a hint.
- Save, load again: `core trade stock 419 N` says the same as before.
