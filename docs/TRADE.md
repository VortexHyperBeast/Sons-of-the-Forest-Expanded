# Trading (step 8)

In test-run420 the window, a refused and an accepted deal, stock, made-up requests and a hint **worked in the game** (solo); coming to the player did not. "Read" = read in the game's calls. Test: `TEST-TRADE.md`. Name in `off.txt`: `trading`. It needs `peace` and `tribes`.

## Rules (`Logic/TradeRules.cs`, list of goods in `Logic/TradeGoods.cs`)
- Friends and allies trade. In their camp the nearest one does it; is nobody at home for 8 s, somebody comes out of the wood (25 to 45 m away, led to the player from there). Every 3 days (between 7 and 15 o'clock) one visits the players for 10 hours; the ally more often than other friends.
- Each thing has a fixed worth. Four levels: nature (paid with food), materials (medicine, drinks), machine parts (weapons, ammunition, armour), rare (only allies; parts of mutants, trophies). Half of the price must be paid with something of the same level or higher.
- One stock per tribe for all players, full again after 4 days; what they want is limited the same way. Allies pay 15 % less. Tribes are hunters, craftsmen or collectors of machine parts: twice as much of that, 20 % cheaper.
- A deal is worth 4 respect, once a day.
- Never traded: things of the story, keys, the knife, axes and other tools that exist only once. When you add something: not in both lists, and nothing crafted from goods may be worth more than they cost (a test checks the known ones).
- A hint (rare, 15) shows the nearest place of the game's own map that this player has not found, through `PlayerPointsOfInterest.TryDiscoverPointOfInterest` (read); the places are the `GPSLocator`s with a `_pointOfInterestName`. They are looked up once while the world loads: a look through all objects takes about 0.1 s, and two of them made one deal 237 ms long (test-run420).

## How it works
- Host: `Traders.cs` (who trades, walks to the player, stands still by a gate in `Creatures`), `Trading.cs` (stock, deals, publishing), `Logic/TradeBook.cs` (stock in the world, part `trading`).
- Every PC: `TraderLook.cs` (sack, bag on the map with the key `trader:...`, prompt), `TradeScreen.cs` (window), `HiddenPlaces.cs`.
- `ItemWindow.cs` is the window with squares for carts and trading: mouse, gamepad, buttons, letting go of the keys. A new window of this kind uses it too.
- A deal: things leave the bag, the host is asked with item numbers only, it judges by what is left and answers yes or no; no = everything comes back as it was, also what is special about a thing. What does not fit into the bag lies in front of the player.
- Shared state: `trade-dealers`, `trade-offer:N` (only while somebody of tribe N is there). Topic of requests: `trade`.
- People made for trading belong to their tribe through `PeaceBook.Sent` and are taken away when nobody has them near.

## Only a run can tell
- Does he stand still at the player, or stand up straight in a strange pose? Does he turn to the player?
- Place and look of the sack. Does "E" show in front of a moving body?
- Do residents of a camp (women, big ones) make good traders? Does any thing in the lists have another number of pieces than thought (resin)?
- Does the hint show the place on the GPS at once?

## Not built
Gestures with the bag in the hand, prices that change, traders with a camp of their own, trading with several players in one window.
