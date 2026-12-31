# Test of the menus (Expanded Menus 0.3.0)
`console X` and `ally X` as in `TEST-ROUND7.md`; a single line runs with `console do <line>`. Only new worlds, never an existing save. Pictures small and few. One report at the end: passed, failed, FAIL lines of `UserData/ExpandedMenus/menus.log`.

## Part 1: main menu, one PC
1. `ally install`, `console install`, start the game with the console. Wait for the main menu.
2. `console run menus-title.txt`: all PASS.
3. Picture of the main menu. Expected: the cave of the game in red light instead of blue, the arms in the water low on the right, the camera drifts slowly; on the left the logo and a plain list (CONTINUE only with a single-player save, SINGLE PLAYER, MULTIPLAYER, ..., CHARACTER, QUIT). No helicopter.
4. With `console do menus press X`, one picture each, then back: MULTIPLAYER (list changes), OPTIONS (settings page, black with a red glow), MODS (list of mods), CHARACTER (nine lines, the last one is not cut off).
5. Back from OPTIONS and MODS the red cave is there again: `menus cave` = PASS.


### The picture of the character (new in 0.2.0, only this part when the rest has passed before)
`menus-title.txt` checks all eight: head, jacket, eyes in their place, on the screen, drawn. What only a picture shows:
- `menus press CHARACTER`, `menus point ASIAN`, wait 5 seconds, picture. Expected: right of the list, in front of the arms, somebody from the chest up in the dark tactical jacket, arms down, skin and hair clearly visible, turning slowly and looking at the camera. The red cave is behind.
- The same with `menus point BLACK 3` and `menus point WHITE 2` (sunglasses are his own, from the game). Three pictures are enough.
- New in 0.3.0, eyes: `menus-black3` must show a dark iris with at most a small glint, not white eyes. `menus-gloss-none` and `menus-gloss-more` are to compare; report the best number for `menus gloss X`.
- New in 0.3.0, turning: `menus turn 160`, then `menus side back`, and `menus side front` after 9 seconds. `menus-back`: the back of the jacket and the head from behind, no holes. A small line below him says how to turn him.
- Too dark or too bright: `menus light 2` or `menus light 0.5` changes it at once. Report the number that looks right.
- Look for: missing or white eyes, a hole between head and jacket, bent arms, somebody hidden by a rock.

## Part 2: character, one PC
6. `console host alone`: must still work with the new menus (it presses the game's own buttons).
7. `console run menus-solo.txt`: all PASS. The player is "Asian" and stays it after another choice.
8. Pause menu (Escape), one picture: bar along the top with day and time, no map. `menus bar` = PASS. The HUD in the game is as before, no mini map.
9. `console do title`, `console host alone` again: `menus look Black 1` = PASS (the choice was kept).
10. Close and start the game: `menus character` still says Black 1.

## Part 3: two PCs
11. Host: `menus character White 2`, guest: `menus character Latin 2`, both before the world. Join as usual. On both PCs: `menus look` with the own character = PASS.
12. One picture on each PC of the other player: the right character.

## By hand, when somebody sits in front of it
13. Mouse and gamepad: list, character list (B or Escape goes back), settings, host, server list, loading screen, a message box, pause bar with LB and RB.
    In the character list: hold the left mouse button beside the list and drag (he follows the hand, the choice in the list stays), right stick, arrow keys left and right. Let go: after 4 seconds he turns back slowly. A click on a name still chooses. The line below him changes between "Drag to turn" and "Right stick: turn".
14. A page with the list of saves: only look, open and delete nothing.
15. Switch "Modern menus" off in MODS, start again: the menus and the blue cave of the game.

## The help page (new, not run in the game yet)
Files: `mods/ExpandedCore/Logic/HelpBook.cs` (what it says), `Logic/Controls.cs` (the one list of keys and buttons), `Game/Help.cs` (what is on), `mods/ExpandedMenus/Look/HelpPage.cs` (draws it).
16. `console run help-solo.txt`: all PASS. Three pictures: the list of keys, the group of Kelvin and Virginia, the same scrolled. Expected: groups on the left with a red mark at the chosen one, on the right each feature with a title, a text that wraps and small plates with the key and the Xbox button. Nothing cut off or on top of each other.
17. By hand, keyboard and mouse: F10 in the world opens and closes it. Pause menu, HELP in the bar: opens it; Escape closes only the page, the pause menu is still there; Escape again goes back to the game. Q, E, arrows, wheel, a click on a group, BACK.
18. By hand, gamepad: pause menu, RB until HELP, A. LB, RB or the D-pad change the group, both sticks scroll, B closes only the page. Afterwards A in the pause bar presses what is marked, and the player walks as before. The same with HELP in the main menu.
19. Change a key in MODS, open the page: the new key is there.
20. Two PCs: the host switches bears off (`core bears off`). Guest, 2 seconds later: `core help hasnot Brown bears` = PASS. The guest's own flashlight switch only counts on the guest's page.
