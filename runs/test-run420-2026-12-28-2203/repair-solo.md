# repair-solo: OK

test-run420, commit 29bfb99, core 0.21.4, 2026-12-28 23:54:02 to 00:00:17. 63 steps, 0 failed, 0 skipped, 6.2 min.

## Errors in core.log
```
INFO repairs: the game cannot repair BeamStructure 13 (1 part(s), ForwardSupport=BeamStructure LeftFloor=RampStructure RightFloor=RampStructure LeftBackBeam=BeamStructure RightBackBeam=BeamStructure), it is mended here: System.NullReferenceException: Object reference not set to an instance of an obj ...
```

## Time per frame, ms (over the limit is a note, not a failure)
| Own average | With stalls | Longest own | Longest with stalls | Over its limit |
|---|---|---|---|---|
| 0.314 | 0.357 | 6.90 | 35.33 | average over 0.2, longest over 3 |
| 0.270 | 0.303 | 3.19 | 42.05 | average over 0.2, longest over 3 |
| 0.277 | 0.299 | 3.19 | 42.05 | average over 0.2, longest over 3 |
| 0.344 | 0.362 | 2.88 | 44.69 | average over 0.2 |

## Stutters of our own of 3 ms or more: 4
- 23:54:27 view distance: looking for pieces 23.4 ms: own 6.9, of it compiling 6.9, waiting 17.9
- 23:54:37 items: 7.3 ms: own 3.2, waiting 4.1
- 23:56:19 repairs: a step 42.1 ms: own 3.2, of it compiling 0.4, waiting 38.9
- 23:55:38 repairs: looking for damage 3.0 ms: own 3.0, of it compiling 2.4
