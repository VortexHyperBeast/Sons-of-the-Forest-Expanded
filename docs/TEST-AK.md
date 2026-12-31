# Test: AK-74

First **solo** on one PC, and only when that works **co-op** on both. `console X` means `powershell -ExecutionPolicy Bypass -File .\console.ps1 X` in the unzipped `ExpandedTest.zip`. New world only, private, only the two test accounts.

## Solo, one PC
1. `console host alone`, then `console run ak-solo.txt` (about 7 minutes; part of the solo round).
2. Save this test world with the AK in the hand, back to the main menu, load **this same test world**: `console core ak status` shows it owned with the same rounds, `console hold AK-74M`, `console core ak held`.
3. `console core ak place found` after loading shows the same place.

## Co-op, both PCs (after the solo part)
Host `console run ak-host.txt`, guest `console run ak-guest.txt` at the same time.

## Pictures
| Picture | What to see |
|---|---|
| `ak-held` | only the AK, no hunting rifle; both hands on it, right finger at the trigger, colours normal, not pink or black |
| `ak-fires` | fire at the muzzle |
| `ak-magazine`, `ak-bolt` | the left hand at the magazine, then at the bolt; fingers not twisted |
| `ak-aims` | front sight in the rear sight, in the middle |
| `ak-gone` | the hunting rifle looks as always |
| `ak-found` | the AK lies on a floor or table, not in it |
| `ak-host`, `ak-guest`, `ak-guest-reloads` | the other one holds the AK with both hands |

If the rifle sits wrong: `core ak seat 0 0.01 0 0 0 0` moves it (right, up, ahead in metres, then turns in degrees). `core ak hands off` shows the game's own pose. Send the numbers that fit.

## By hand, needs somebody at the PC
- Hold the button: it goes on shooting, the view climbs, and stops when empty (click, then it reloads). Aim with the right button. The gamepad too.
- Is the shot loud enough, do magazine and bolt sound right?
- Walk to the Residential bunker (guest keycard): the AK lies there with the take sign.
- Open the inventory: the AK lies in the picture and can be clicked. The view through the scope of the hunting rifle is as before.
