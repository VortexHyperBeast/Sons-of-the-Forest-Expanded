# Quieter solar panels

Each player's own setting "Solar panel sound" (mod settings): AsInGame, Quieter10 to Quieter40 (default Quieter30, in decibels) or Silent. Only sounds of solar panels change (`SolarSound.cs`). Nobody can listen on the test PCs, so `core solar report` lists every sound on every panel with the game's volume ("before") and the one it has now ("after").

A panel has two hums, read in the game's code and files (not heard):
- `ElectricGrid_batteryHum`, the "grid loop": while the panel is wired to a power grid and at work.
- `electricFence_hum`, the "battery loop": with the battery upgrade.

The game starts both in `SolarPanel.UpdateSfx`, which the panel's `Refresh` calls, on each PC for itself; our change sits there, so panels placed later or loaded from a save go the same way. The model has no sound emitter. The low-power warning pulse stays as in the game. `core solar battery` gives the nearest panel the upgrade on this PC.

What test-run420 proved: the game's method starts the battery loop when the **test** calls it, and the volume it wrote was read back right. It did not show that the game calls it, and never looked at the grid loop (which stayed at full volume).

## Solo: `console host alone`, then `console run solar-solo.txt`
1. `core solar game` (near the end) PASS: the game itself updates the panel's sound.
2. Every `core solar` line says PASS. For every loop that plays, "after" is "before" x 0.0316 at Quieter30, equal at AsInGame, 0 when Silent.
3. **Copy the first `report plain`**: it says whether the grid loop plays on a fresh panel, or why not (no grid, not at work). If it never plays, the loop still has to be measured on a wired panel.
4. `core cost` (the whole mod's time; the solar line itself is about 0.005 ms).

## Co-op (after solo): the guest runs `console run solar-guest.txt`
The guest's reports PASS too (his PC starts its own sounds).

Not covered: a panel loaded from a save (no test loads one; same method as a new panel), how it sounds to the ear, a panel built by hand (`core solar place` uses the game's own building functions).

Ideas only from nexusmods.com/sonsoftheforest/mods/97 (its author forbids reuse).
