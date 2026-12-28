# Fire melts water collectors (winter)

Part of the combined test. Use a new test world.

1. Alone (host): `console run ice-solo.txt`. Expected: no FAIL lines. A new collector in winter is frozen, thaws 45 s after the fire burns, stays thawed for 2 minutes after it is out, then freezes. In summer it never freezes.
2. By eye once: the ice is visible on the collector, then water; drinking works when thawed.
3. Co-op: host `ice-host.txt`, guest `ice-guest.txt`. Expected: the guest sees the collector thaw and freeze.
4. Save while thawed, load: still thawed (frozen for at most a few seconds right after loading).

Not yet run in the game: the campfire of `core ice fire` (built the way Kelvin does; if a FAIL, light a fire by hand next to the collector). A standing torch counts as a fire too.
