# printer-solo: BAD

test-run420, commit 29bfb99, core 0.21.4, 2026-12-28 23:51:09 to 23:54:00. 86 steps, 4 failed, 38 skipped, 2.8 min.

## Failed steps
- core printers gone: 0 printers and laptops are gone from bunkers
  ```
  23:53:06 core printers gone
  host, 0 guest(s), in the world, at -426 78 699, clock 12:34, god mode on, health 100
  ```
- core printers loose 2: 0 things on the ground, wanted 2
  ```
  23:53:07 core printers loose 2
  host, 0 guest(s), in the world, at -426 78 699, clock 12:34, god mode on, health 100
  ```
- core printers collect: 0 picked up; now 0 parts, 0 laptops, 1 blueprints
  ```
  23:53:09 core printers collect
  host, 0 guest(s), in the world, at -426 78 699, clock 12:35, god mode on, health 100
  ```
- core printers build: item 8391 is missing after 0
  ```
  23:53:49 core printers build
  host, 0 guest(s), in the world, at -787 81 945, clock 12:47, god mode on, health 100
  ```

## Time per frame, ms (over the limit is a note, not a failure)
| Own average | With stalls | Longest own | Longest with stalls | Over its limit |
|---|---|---|---|---|
| 0.373 | 0.379 | 2.84 | 19.31 | average over 0.2 |
