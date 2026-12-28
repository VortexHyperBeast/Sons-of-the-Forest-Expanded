# Quieter solar panels

Each player's own setting "Solar panel sound" (mod settings): AsInGame, Quieter10 to Quieter40 (default Quieter30, in decibels) or Silent. Only sounds of solar panels change (`SolarSound.cs`). Nobody can listen on the test PCs, so `core solar report` lists every sound on every panel with the game's volume ("before") and the one it has now ("after").

A panel has one sound, the loop of its battery upgrade (`electricFence_hum`); without the upgrade it is silent (test-run352: no emitter on the model, nothing playing). `core solar battery` gives the nearest panel the upgrade on this PC.

## Solo: `console host alone`, then `console run solar-solo.txt`
1. Every `core solar` line says PASS. In each report after `battery`, "after" is "before" x 0.0316 at Quieter30, equal at AsInGame, 0 when Silent.
2. **Copy the `core solar battery` line**: it says whether the game's own update started the loop or only the test did (then which condition the game has is still unknown, and a real battery next to a panel needs a look).
3. `core cost` (the whole mod's time; the solar line itself is about 0.005 ms).

## Co-op (after solo): the guest runs `console run solar-guest.txt`
The guest's reports PASS too (his PC starts its own sounds).

Not covered: a panel loaded from a save (no test loads one), how it sounds to the ear, a panel built by hand (`core solar place` uses the game's own building functions).

Ideas only from nexusmods.com/sonsoftheforest/mods/97 (its author forbids reuse).
