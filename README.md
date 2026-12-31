![Sons of the Forest Expanded](docs/images/banner.jpg)

A self-made modpack for **Sons of the Forest**, built mostly for multiplayer: smarter cannibals, tribes you can make peace with, a Kelvin and Virginia worth keeping alive, and many comforts for building and playing together.

> [!WARNING]
> **This is an unfinished test version. There is no release for players yet.**
> Much of it has not been proven in the game, and **co-op has had hardly any testing** for most features. Back up your saves before you let any build near them.

[Features](#features) · [Screenshots](#screenshots) · [Installation](#installation) · [Controls](#controls) · [Host settings](#host-settings) · [Credits](#credits-and-licences)

## Screenshots

Taken during one-player test runs.

| | |
|---|---|
| ![A brown bear](docs/images/bears.jpg) Brown bears | ![Shared GPS map with markings](docs/images/map.jpg) Shared markings on the GPS map |
| ![Trading window](docs/images/trading.jpg) Trading with a friendly tribe | ![A tribe becomes an ally](docs/images/allies.jpg) Allies wear a dark cloth |
| ![Kelvin's job list](docs/images/kelvin.jpg) Kelvin's list of jobs | ![Prompts for Virginia and for storage](docs/images/storage.jpg) Take logs from storage, tell Virginia when to shoot |
| ![Crates and logs on a golf cart](docs/images/carts.jpg) Golf carts that carry things | ![Character choice in the main menu](docs/images/menus.jpg) New menus and a choice of character |

## Features

✅ worked in a one-player test (some have changed since) · 🟡 partly proven · 🧪 built, not proven yet

None of these marks says anything about co-op.

### Companions
| | Feature |
|:-:|---|
| ✅ | **Virginia fights and guards** with the guns you give her, and guards a player on the ground. She goes down instead of dying. You can tell her to hold her fire. |
| ✅ | **Kelvin goes down instead of dying**, helps players up and works through a list of jobs. |
| 🧪 | Kelvin gets better at his work and braver when treated well. Hostile tribes may kidnap him. |
| ✅ | A stuck Kelvin or Virginia is freed automatically. |

### Cannibals, tribes and wildlife
| | Feature |
|:-:|---|
| 🟡 | **Smarter cannibals** split up, take turns, go around you, retreat, return with help and search for you. |
| 🟡 | **Tribes talk about you.** Stop the one who runs home, or his tribe hears of what you did. Scouts look for weak spots in your base. |
| 🟡 | **Peace and alliances.** Earn a tribe's respect until they fight beside you. |
| 🟡 | **Trading** with friendly tribes, in their camps or through a visiting trader. |
| 🟡 | **Brown bears** that warn you before they attack. |
| 🧪 | **World events** every few days: lost supplies, a tribe's wish or a night siege. |
| 🧪 | Old mutants return late in the game, and cannibals ride your ziplines. |

### Building, storage and vehicles
| | Feature |
|:-:|---|
| 🟡 | **Craft, cook and build from nearby storage**, including carts. |
| ✅ | Damaged bases slowly repair themselves. |
| ✅ | Triggered traps reset while you sleep. |
| ✅ | **Carry four logs**, and carry more of most small things. |
| 🟡 | **Carts that carry things:** storage on golf carts and a buildable cargo cart. |
| 🟡 | A two-seat **gyrocopter**, found late in the game. |
| 🧪 | An automatic **AK-74M**, found late in the game, one for every player. |
| 🧪 | A **3D printer** at your own base. |
| 🟡 | Carry the **Knight V** in your inventory, and never fall off it. |

### Playing together
| | Feature |
|:-:|---|
| ✅ | **One save for everyone.** Guests can save the world too, without writing over the host's saves. |
| ✅ | **Shared GPS map:** place symbols, write and draw. |
| 🟡 | Team panel, pings, kinder deaths, help for newcomers. |
| 🟡 | Version check, a list of allowed players and automatic world backups. |

### Comfort, light and view
| | Feature |
|:-:|---|
| ✅ | **Stronger guns:** a headshot kills any cannibal. |
| 🟡 | Better night vision goggles with a thermal mode. |
| ✅ | A wider, brighter flashlight. |
| 🟡 | A torch in the left hand that never burns out. Placed torches burn forever. |
| ✅ | See your buildings from further away, and keep more loose items lying around. |
| ✅ | Rebreather and wet suit go on by themselves when you swim. |
| ✅ | A fire melts the ice on water collectors. |
| 🧪 | Faster logs in rivers, and a much quieter solar panel hum. |
| ✅ | Modern menus and a choice of your character. |

## Installation

There is **no player release yet**. The pre-releases on the Releases page are test builds. This is how the mod installs (Windows, Steam):

1. **Back up your saves** and turn Steam Cloud off for the game.
2. Unzip `ExpandedCore.zip` into a folder of its own and double-click `Install.cmd`. It finds the game, installs or updates the mod, and can remove it again. It does not touch saves or settings.
3. If it says that [RedLoader](https://github.com/ToniMacaroni/RedLoader) **0.8.6** is missing, install that from its official page and run `Install.cmd` again.
4. Start the game. RedLoader's first start takes a few minutes.

More in `READ-ME-FIRST.txt` inside the zip.

**In multiplayer every player needs the mod, in the same version.** Host from the game's own menu: that is the tested way. A dedicated server can run the mod too, but nobody has played on one yet: [how to](docs/DEDICATED-SERVER.md).

## Controls

| Action | Keyboard | Gamepad |
|---|---|---|
| Virginia: hold your fire | `H` | Look at her, hold `LB` |
| Kelvin's list (next to him) | `K` | Hold `LB` |
| Big GPS map (GPS in hand) | `N` or hold zoom | Hold zoom |
| Show a place to friends | `O` | Hold `RB`; right stick in the big map |
| Call your allies | `U` twice | Hold left stick in the big map |
| Goggles: night vision / thermal | `N` | `LB` and `RB` together |
| Torch in the left hand | `J` | Choose it in the inventory |
| Take missing things from storage | `F` | Left stick; hold `RB` while building |
| Next recipe from storage | `Y` | Right stick |
| Help page: everything the mod can do | `F10` | Help in the pause menu |
| Bug report (no names or folders in it) | `F8` | |

Trading and storing the Knight V use the game's own interact button. Keys can be changed in the settings. The whole list: [docs/CONTROLS.md](docs/CONTROLS.md).

## Host settings

Open **MODS** in the main menu. In multiplayer the host's settings count for everybody for everything that changes the world. Looks and comforts (flashlight, goggles, view distance, sounds, menus) are each player's own choice.

Almost every feature can be switched off. The main choices:

| Setting | Default | Choices |
|---|---|---|
| Cannibals in fights | Smart | Off (as in the game), Normal, Smart, Brutal |
| Hours until a base is repaired | 8 | 6 to 12, in game time |
| What stays with you when you die | Weapons, tools and clothes | Or everything |
| Carry more | 2x | 1x to 3x |
| Power of golf carts | Stronger | As in the game, Stronger, Much stronger |
| Faster logs in rivers | Fast | Off, Fast, Faster |
| Only allowed players | Off | On or off |
| Back up worlds | On | On or off, and how many copies to keep |

## For developers

The mod is C# on RedLoader and is built by GitHub Actions. How the code is laid out is described in [CLAUDE.md](CLAUDE.md), and the details of each feature are in [docs/](docs). This repository holds only our own code and the third-party parts listed below, and never game files.

## Credits and licences

- **Brown bear model:** [Realistic Animated Bear 3D Model](https://sketchfab.com/3d-models/realistic-animated-bear-3d-model-bffc3c87d2d148ff8533e1cc8a11c9f1) by [WildMesh 3D](https://sketchfab.com/WildMesh_3D), [CC BY 4.0](http://creativecommons.org/licenses/by/4.0/). We converted and changed it.
- **Menu look:** changed parts of [Modern UI](https://sotf-mods.com/mods/shokocc/minimap) by Luis David Choque Castro, MIT ([licence text](mods/ExpandedMenus/THIRD-PARTY.md)).
- **3D printer:** reuses ideas and code of [Bring The Printer](https://github.com/ChoqueCastroLD/bringtheprinter) by Luis David Choque Castro, MIT ([licence text](THIRD-PARTY-NOTICES.md)).
- **Mod loader:** [RedLoader](https://github.com/ToniMacaroni/RedLoader) by ToniMacaroni.

Other community mods inspired several features. Apart from the parts above, no code, models or sounds of theirs are used.

This is an unofficial fan project, not affiliated with the makers of Sons of the Forest. The game, and what its screenshots show, belong to its owners.
