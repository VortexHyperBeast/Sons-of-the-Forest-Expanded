# On a dedicated server

"Dedicated server" = the game's free server program (Steam app 2465200) that runs without a player. Hosting from the game's own menu is something else and stays the tested way.

## How to install it

1. Install [RedLoader](https://github.com/ToniMacaroni/RedLoader) 0.8.6: unzip its `RedLoader.zip` into the server's folder (next to `SonsOfTheForestDS.exe`). The loader supports the server on Windows; on Linux it needs Wine with `WINEDLLOVERRIDES="version=n,b"` (from the loader's own notes, not tried by us).
2. Unzip `ExpandedCore.zip` into the same folder. `ExpandedMenus` is only for players, the server refuses it.
3. Copy the server's saves somewhere safe, then start it. The first start takes a minute or more, because the loader prepares its files. A new server also stops with "Please restart the server" twice, once for each file it makes: just start it again (that is the game's, not ours).
4. Every player installs the same version of the mod, as for hosting from the menu. Whoever does not have it is sent away.

- Settings: there is no settings page. Change `UserData/ExpandedCore.cfg` while the server is off. The server's settings count for all.
- Only listed players: `only_allowed_players` in that file, and one Steam number per line in `UserData/ExpandedCore/allow.txt`.
- What it does is written into `UserData/ExpandedCore/core.log`. "the world is up" means that the features work from then on.

## What is different there

- Features that only do something for the player at the PC are left out: flashlight, goggles, diving gear, hands, four logs, Knight V, solar panel hum, view distance. Each player's own mod does them.
- The server saves by itself every few minutes, and everybody is saved with it. A guest who saves in between is told so, no extra slot is made.
- Newcomers get their kit, but no strength: there is no host to take half of it from.
- A world that must not be loaded (made by a newer version of the mod) stops the server, with the reason in the loader's log. Otherwise everybody would play in a world that is never saved.
- Places players found are shared, also after a restart.

## What was tried, and what was not

Tried on 2026-12-31 in GitHub's build on Windows, with the game's real server program, a new world and **nobody on it** (`tools/server-test.ps1`, commit message with `[server]`): the mod loads, every feature gets ready without an error, the world saves every minute, and after a restart the mod's data is back. Both runs lasted 6 minutes with the world up.

**Never tried: a player on a server.** That needs a PC with the game. In this order, in a new world:

1. A player with the same version joins and gets "same version" in the server's `core.log`. One without the mod is sent away.
2. Settings of the server count for the player (for example another bag size).
3. Kelvin's list, holding fire, trading, a ping, the shared map, the AK-74, a cart, crafting from storage: everything a guest asks a host for.
4. Shoot a cannibal: headshot, fear of the tribe, a runner. Virginia and Kelvin fight and get up. Bears.
5. Wait for the server's save: "1/1 saved" appears. Leave, restart the server, join again: all is back.
6. Two players at once, then one leaves.

## If more is wanted later

Nothing needs a big rebuild. Not built, small each: commands for whoever owns the server (bring back a world, allow players) instead of files; a guest who saves makes the server save at once.
