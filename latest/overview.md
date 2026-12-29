# Round of test-run420, commit 29bfb99

- Old saves: all 6 old save files are unchanged, 27 new files
- 21 parts OK, 13 with failed steps, 0 crashes, 2 cut off because the game was closed by hand (corrected afterwards, the script took them for crashes), 0 not run
- Core 0.21.4, 2026-12-28 22:03:12 to 2026-12-29 00:51:47
- `core cost` over its limit is a note, only `basics-solo` (idle) fails for it

## Parts
Times in ms per frame, the highest measured in that part.

| Part | Result | Failed | Skipped | Min | Own average | With stalls | Longest own |
|---|---|---|---|---|---|---|---|
| [menus-title](menus-title.md) | OK | 0 | 0 | 2.3 |  |  |  |
| [basics-solo](basics-solo.md) | OK | 0 | 0 | 0.7 | 0.133 | 0.150 | 0.6 |
| [menus-solo](menus-solo.md) | OK | 0 | 0 | 0.3 |  |  |  |
| [retest-solo](retest-solo.md) | OK | 0 | 2 | 8.8 | 0.240 | 0.268 | 21.1 |
| [peace-solo](peace-solo.md) | BAD | 3 | 5 | 11 | 0.219 | 0.246 | 44.6 |
| [trade-solo](trade-solo.md) | BAD | 6 | 14 | 7.7 | 0.266 | 0.275 | 237.3 |
| [virginia-solo](virginia-solo.md) | BAD | 11 | 8 | 9.8 | 0.194 | 0.196 | 21.2 |
| [kelvin-solo](kelvin-solo.md) | BAD | 1 | 4 | 4.1 | 0.233 | 0.252 | 36.0 |
| [kidnap-solo](kidnap-solo.md) | BAD | 2 | 12 | 2.4 | 0.216 | 0.227 | 8.6 |
| [cunning-solo](cunning-solo.md) | BAD | 2 | 8 | 5.5 | 0.216 | 0.225 | 11.6 |
| [storage-solo](storage-solo.md) | BAD | 2 | 14 | 3.8 | 0.178 | 0.197 | 40.2 |
| [save-solo](save-solo.md) | OK | 0 | 0 | 1.6 | 0.199 | 0.231 | 42.6 |
| [team-solo](team-solo.md) | OK | 0 | 0 | 2.3 | 0.312 | 0.331 | 3.1 |
| [carry-solo](carry-solo.md) | OK | 0 | 0 | 0.8 | 0.282 | 0.282 | 1.4 |
| [catchup-solo](catchup-solo.md) | OK | 0 | 0 | 0.9 | 0.296 | 0.296 | 5.7 |
| [solar-solo](solar-solo.md) | OK | 0 | 0 | 1 | 0.257 | 0.257 | 0.5 |
| [knightbag-solo](knightbag-solo.md) | BAD | 4 | 3 | 2.1 | 0.289 | 0.304 | 136.8 |
| [knightv-solo](knightv-solo.md) | OK | 0 | 0 | 5 | 0.251 | 0.256 | 4.2 |
| [logs-solo](logs-solo.md) | OK | 0 | 0 | 3.4 | 0.263 | 0.273 | 8.5 |
| [dive-solo](dive-solo.md) | OK | 0 | 0 | 1.1 | 0.260 | 0.275 | 8.5 |
| [map-solo](map-solo.md) | OK | 0 | 0 | 3.8 | 0.491 | 0.506 | 10.6 |
| [flashlight-solo](flashlight-solo.md) | OK | 0 | 0 | 3 | 0.250 | 0.259 | 2.9 |
| [torch-solo](torch-solo.md) | closed by hand | 10 | 4 | 4.6 |  |  |  |
| [goggles-solo](goggles-solo.md) | closed by hand | 2 | 10 | 3.6 |  |  |  |
| [virginia-death-solo](virginia-death-solo.md) | OK | 0 | 0 | 1.7 | 0.189 | 0.207 | 35.6 |
| [carts-solo](carts-solo.md) | OK | 0 | 2 | 3.8 | 0.279 | 0.302 | 43.8 |
| [gyro-solo](gyro-solo.md) | BAD | 3 | 21 | 3.6 | 0.445 | 0.484 | 37.4 |
| [printer-solo](printer-solo.md) | BAD | 4 | 38 | 2.8 | 0.373 | 0.379 | 2.8 |
| [repair-solo](repair-solo.md) | OK | 0 | 0 | 6.2 | 0.344 | 0.362 | 6.9 |
| [traps-solo](traps-solo.md) | OK | 0 | 0 | 5.8 | 0.290 | 0.297 | 6.5 |
| [river-solo](river-solo.md) | BAD | 3 | 19 | 0.6 | 0.302 | 0.302 | 0.7 |
| [creatures-solo](creatures-solo.md) | BAD | 3 | 33 | 5.6 | 0.329 | 0.380 | 50.9 |
| [ice-solo](ice-solo.md) | OK | 0 | 0 | 7.8 | 0.180 | 0.197 | 50.9 |
| [view-solo](view-solo.md) | BAD | 1 | 1 | 5.1 | 0.221 | 0.245 | 3.7 |
| [items-solo](items-solo.md) | OK | 0 | 0 | 17.9 | 0.226 | 0.238 | 3.7 |
| [deaths-solo](deaths-solo.md) | OK | 0 | 0 | 1.9 | 0.149 | 0.172 | 4.9 |

## The longest stutters of our own (109 of 3 ms or more)
- trade-solo 22:31:49 trading: saving 238.0 ms: own 237.3, of it compiling 0.7, waiting 0.7
- knightbag-solo 23:09:37 knight v in the inventory: looking 182.7 ms: own 136.8, of it compiling 18.0, waiting 45.9
- torch-solo 23:30:43 hands: 129.3 ms: own 128.7, waiting 0.6
- torch-solo 23:31:22 hands: 122.9 ms: own 122.5
- torch-solo 23:31:09 hands: 114.0 ms: own 113.9
- torch-solo 23:30:56 hands: 112.4 ms: own 112.0
- torch-solo 23:29:40 kelvin: inside the game's work 63.9 ms: own 63.9
- creatures-solo 00:11:50 ziplines: who takes one 54.8 ms: own 50.9, of it compiling 50.9, waiting 47.9
- trade-solo 22:30:58 trading: saving 48.4 ms: own 45.0, of it compiling 45.0, waiting 39.5
- peace-solo 22:19:00 peace: inside the game's work 44.6 ms: own 44.6
- carts-solo 23:46:09 carts: prompt 45.9 ms: own 43.8, of it compiling 43.8, waiting 39.6
- storage-solo 23:01:03 logs: logs of the others 40.7 ms: own 40.2, of it compiling 40.2, waiting 39.0

Searched for private details before writing: nothing found.
