# Test of the menus (Expanded Menus 0.1.0)
`console X` and `ally X` as in `TEST-ROUND7.md`; a single line runs with `console do <line>`. Only new worlds, never an existing save. Pictures small and few. One report at the end: passed, failed, FAIL lines of `UserData/ExpandedMenus/menus.log`.

## Part 1: main menu, one PC
1. `ally install`, `console install`, start the game with the console. Wait for the main menu.
2. `console run menus-title.txt`: all PASS.
3. Picture of the main menu. Expected: helicopter with a search light on the right, sea, rain, now and then lightning; on the left the logo and a plain list (CONTINUE only with a single-player save, SINGLE PLAYER, MULTIPLAYER, ..., CHARACTER, QUIT). Not the cave of the game. Nothing covers the list.
4. With `console do menus press X`, one picture each, then back: MULTIPLAYER (list changes), OPTIONS (settings page over a darker storm), MODS (list of mods), CHARACTER (nine lines, the last one is not cut off).
5. Is the picture smooth, and is the helicopter heard, not too loud? If nobody can listen: `menus status` says "sound playing".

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
14. A page with the list of saves: only look, open and delete nothing.
15. Switch "Modern menus" off in MODS, start again: the menus of the game with the storm behind them.
