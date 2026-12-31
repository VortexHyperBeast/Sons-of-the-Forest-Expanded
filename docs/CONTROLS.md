# Controls

Every key and button of the mod, when it works, and why it does not clash. The help page in the game shows the same controls from `Logic/Controls.cs`; change both. Keys can be changed in the settings of the mod, gamepad buttons cannot.

**One press never does two things.** `ControlTests.cs` fails when a default key of ours is one of the game's or is used twice.

## In the world
| What | Key (setting) | Gamepad | Works when |
|---|---|---|---|
| Virginia: hold your fire, shoot again | `H` (`hold_fire_key`) | Hold `LB` | Near her; on a gamepad look at her |
| Kelvin's list | `K` (`kelvin_key`) | Hold `LB` | Within 5 m of him and not looking at Virginia |
| Show a place, "come here", "help" | `O` (`show_place_key`) | Hold `RB` | In multiplayer, also on the ground |
| Go to a friend (newcomers) | `O` (the same key) | Hold `RB` 1.2 s | Only while the line offers it, at most 150 s; it comes before showing a place |
| Next logs from storage | `F` (`storage_take_key`) | Hold `RB` | Only while the line offers it, 25 s after the last log; it comes before the two above |
| Call your allies | `U` twice (`call_key`) | Big map: hold left stick 1 s | With allies |
| Goggles: night vision, thermal | `N` (`goggle_key`) | `LB` + `RB` | Wearing them, not with the GPS in the hand; the bumpers not in a golf cart |
| Open the big map | `N` (`map_key`), or hold middle mouse button | Hold `View` | GPS in the hand |
| Torch in the left hand | `J` (`torch_key`) | Choose it in the inventory | |
| Open a cart, trade, crate of an event | `E` | `A` | Looking at the crates or the trader |
| Take the gyrocopter's page, the AK-74; put the Knight V away | `E` | `A` | The line or sign is there |
| Printer at home: next printer | `X` | `X` | At a laptop with more than one printer |
| Bug report | `F8` (`report_key`) | Button in the mod's settings | |
| Help page | `F10` (`help_key`) | HELP in the pause menu | In the world, the pause menu and the main menu; not in another window |

`LB` and `RB` held (0.4 s) count only alone, on foot or on the ground, without a window, with nothing in the arms and not while the gyrocopter is being placed (`Bumpers.cs`, `Logic/PadHold.cs`).

## Gyrocopter
| What | Keyboard | Gamepad |
|---|---|---|
| Place, turn, cancel the outline | Left mouse button, `R` / `Q`, right mouse button | `RT`, `LB` / `RB`, `LT` |
| Add material, get in | `E` | `A` |
| Repair with Duct Tape | `R` | `X`, short |
| Take it down | Hold `X` | Hold `X` |
| More power, less power | Left mouse button or `Space`, right mouse button or `Ctrl` | `RT` or `Y`, `LT` or right stick |
| Steer | `W` `A` `S` `D` | Left stick |
| Get off (in the air: hold) | `G` | `B` |

## Inventory, pot and fire
| What | Key (setting) | Gamepad |
|---|---|---|
| Take what is missing from storage | `F` (`storage_take_key`) | Press left stick |
| Next recipe | `Y` (`storage_other_key`) | Press right stick |

## Big map
| What | Keyboard and mouse | Gamepad |
|---|---|---|
| Point, use the tool | Mouse, left button | Left stick, `A` |
| Move the map, zoom | Right or middle button, wheel | Right stick, `LT` `RT` |
| Tool, symbol, colour | Click | `LB` `RB`, D-pad left and right, D-pad up and down |
| Delete, undo | `Del`, `Ctrl`+`Z` | `X`, `Y` |
| Show the others this place | `O` | Press right stick |
| Call your allies | `U` twice, outside the map | Hold left stick 1 s |
| Close | `Esc` | `B` |

## Windows of carts, trading and Kelvin's list
| What | Keyboard and mouse | Gamepad |
|---|---|---|
| Point, choose | Mouse, left button | Left stick or D-pad, `A` |
| All of it | Right button | `X` |
| Page, scroll | Click, wheel | `LB` `RB`, `LT` `RT` |
| Close | `E` or `Esc` (Kelvin's list also `K`) | `B` |

## Help page
`Q` `E`, `LB` `RB` or up and down: group. Wheel, `W` `S` or a stick: scroll. `Esc`, `F10` or `B`: close, only the page.

## Menus
Pause menu: `Q` `E` or `LB` `RB` between the tabs, `Enter` or `A` opens. Character choice: arrow keys, `A` `D`, the mouse or the right stick turn the character.

## The game's own keys
Read from the bindings in the game's program with `[controls]` in a commit message (`tools/controls-lookup.py`), defaults only. A player may have changed them.

- Used somewhere: `A` `B` `C` `D` `E` `G` `I` `L` `M` `P` `Q` `R` `S` `T` `V` `W` `X` `Z`, `Space`, `Esc`, `Tab`, `Enter`, left `Shift`, `Ctrl`, `Alt`, digits, `F1` console, `F6` quick save, **`F7` quick load**, `F2` `F3` `F5` `F9` debug. `F8` is bound too, but nothing in the game reads it.
- Free, and not ours: comma, full stop, `F4`, `F11`. (`F12` is Steam's screenshot.)
- `P` is bound to the player list in multiplayer. Which part of the game reads it was not found.
- In the food bag at a fire `R` and `Q` turn its pages; in the inventory `X` changes its mode.
- Gamepad in the world: `A` use, `B` put away, `X` reload, `Y` jump, triggers, D-pad up book, down inventory, left lighter, right gadgets, left stick run, right stick crouch, `View` third action. `LB` and `RB` only turn things: a page in the hand, the action camera, a printer's plan, what is being built. In a golf cart: radio and next song.
- In the inventory and the food bag the two stick presses are free, in the world they are not.

## Changed on 2026-12-31
| What | Before | Now | Why |
|---|---|---|---|
| Show a place | `P` | `O` | The game's player list |
| Take from storage | `R` | `F` | Turned the food bag's page at a fire, reloaded |
| Next recipe | `X` | `Y` | Changed the inventory's mode |
| Virginia, Kelvin's list | Both sticks | Hold `LB` | The player crouched and ran |
| Next logs from storage | Hold left stick | Hold `RB` | The player ran |
| Go to a friend | Hold right stick | Hold `RB` | The player crouched |
| Show a place while walking | Nothing on a gamepad | Hold `RB` | Was only possible in the big map |
| Take the gyrocopter down | "Utility", D-pad right | Hold `X` | That button has no key on a keyboard, and takes out a gadget on a gamepad |
| Next printer | `R` | `X` | `R` also chose another plan. On a gamepad it was `X` already |
| Goggles in a golf cart | Both bumpers | Only `N` | Radio and next song |

Also: the storage keys do nothing while somebody writes in the chat.

## Not checked
None of this has run in the game: everything is read from the game's bindings and our code. By hand, 5 minutes with a gamepad: hold `LB` at Virginia and at Kelvin (no crouching, no running), hold `RB` while walking in multiplayer, `LB`+`RB` with the goggles on (no list, no place shown), `F` and `Y` in the inventory and at a fire, hold `X` at a gyrocopter with keyboard and gamepad. Known and left as it is: with a story page or the action camera in the hand, or at a printer's laptop, holding a bumper also turns it once.
