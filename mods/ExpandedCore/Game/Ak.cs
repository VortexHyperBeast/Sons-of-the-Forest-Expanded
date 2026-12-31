using System.Reflection;
using Ballistics;
using HarmonyLib;
using RedLoader;
using Sons.Ai.Vail;
using Sons.Input;
using Sons.Multiplayer;
using Sons.Multiplayer.Client;
using Sons.Player;
using Sons.Weapon;
using SonsSdk;
using TheForest.Items.Inventory;
using TheForest.Utils;
using UnityEngine;
using UnityEngine.InputSystem;
using GameInput = Sons.Input.InputSystem;

namespace ExpandedCore;

/// <summary>
/// The AK-74: automatic fire, its own way of reloading, recoil, and what the others see of it. The item is <see cref="AkItem"/>, its looks
/// <see cref="AkOutfit"/>, where it is found <see cref="AkPlace"/>, its numbers <see cref="AkRules"/> and its damage <see cref="Guns"/>.
/// The game goes on doing what a rifle needs: bullets, casings, fire, sound, noise that is heard, telling the others, saving what is loaded.
/// </summary>
internal sealed class Ak : IFeature
{
    private const string SharedName = "ak";
    private const string Request = "ak reload";
    private const float LookEvery = 0.1f, OthersEvery = 0.2f;
    private const float ZeroedAt = 100f, FarthestPoint = 400f, NearestPoint = 2f;
    private const float MostTurned = 40f;
    private const float Walks = 1.2f;

    public static readonly Type[] GameTypes =
    {
        typeof(RangedWeaponController), typeof(RangedWeapon), typeof(BulletHandler), typeof(BulletData), typeof(SimpleMouseRotator), typeof(InventoryProps), typeof(CoopPlayerRemoteSetup),
    };

    private static readonly SafeMode Safe = new();
    private static readonly AkTrigger Trigger = new();
    private static readonly AkRecoil Recoil = new();
    private static readonly Dictionary<string, string> Guests = new();
    private static readonly Dictionary<ulong, AkOutfit> Others = new();
    private static readonly Dictionary<ulong, string> Heard = new();
    private static AkOutfit _mine;
    private static bool _patched, _ready, _wasPressed, _couldAim, _toldBullet;
    private static float _nextLook, _nextOthers;
    private static int _reloads;
    private static string _state = "", _told = "", _doing = "";

    // For tests.
    private static bool _testFires, _testAims;
    private static int _shots;
    private static float _firstShot, _lastShot, _turned, _worstOff;

    public string Name => "ak-74";
    public float Rest => _mine != null || Others.Count > 0 || AkPlace.IsShown || Recoil.IsBusy ? 0f : 0.1f;
    public string Doing => _doing;

    private static bool On => _ready && _patched && !Safe.Off;

    public static void Init(string folder)
    {
        AkModel.Read(folder);
        AkPlace.Init();
        Session.OnRequest(Request, (guest, text) =>
        {
            if (AkList.IsState(text))
                Guests[guest] = text;
        });
        GlobalEvents.OnLateUpdate.Subscribe(LateUpdate);
    }

    public static void Patch(HarmonyLib.Harmony harmony)
    {
        Patch(harmony, typeof(RangedWeaponController), nameof(RangedWeaponController.CheckFireInput), nameof(BeforeFireInput), null);
        Patch(harmony, typeof(RangedWeaponController), nameof(RangedWeaponController.SetIsReloading), nameof(BeforeReloading), null);
        Patch(harmony, typeof(RangedWeaponController), nameof(RangedWeaponController.OnFireWeaponNetwork), null, nameof(OthersShot));
        Patch(harmony, typeof(CoopPlayerRemoteSetup), nameof(CoopPlayerRemoteSetup.AddHeldItem), nameof(BeforeOthersHold), null);
        // Also when the game puts it into the hand while it loads a world. The versions with an ItemInstance have a Nullable, which patches do not take well.
        var hold = new HarmonyMethod(typeof(Ak).GetMethod(nameof(BeforeHold), BindingFlags.NonPublic | BindingFlags.Static));
        harmony.Patch(AccessTools.Method(typeof(PlayerInventory), nameof(PlayerInventory.TryEquip), new[] { typeof(int), typeof(bool), typeof(bool), typeof(bool) }), hold);
        harmony.Patch(AccessTools.Method(typeof(PlayerInventory), nameof(PlayerInventory.EquipPreviouslyHeldItems)), hold);
        _patched = true;
    }

    private static void Patch(HarmonyLib.Harmony harmony, Type type, string method, string before, string after)
    {
        HarmonyMethod Mine(string name) => name == null ? null : new HarmonyMethod(typeof(Ak).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static));
        harmony.Patch(AccessTools.Method(type, method) ?? throw new MissingMethodException(type.Name, method), Mine(before), Mine(after));
    }

    /// <summary>While a world loads: before the game reads what is in the bag, and once more when the player is there.</summary>
    public static void Loading()
    {
        AkItem.Register();
        if (!AkItem.Ready || !LocalPlayer.Inventory)
            return;
        AkItem.TeachHands(LocalPlayer.Inventory.InventoryProps);
        AkItem.LayOut();
    }

    public bool Prepare()
    {
        if (!Session.Ready || !PlayerView.MayPrepare)
            return false;
        Loading();
        _ready = AkItem.Ready;
        if (!_ready)
            CoreLog.Fail("ak: the item could not be made");
        return true;
    }

    public void Update(float now)
    {
        if (Server.IsDedicated)
        {
            if (!On || !Session.Ready || now < _nextOthers)
                return;
            _nextOthers = now + OthersEvery;
            Tell();
            AkPlace.UpdateHost();
            return;
        }

        if (!On || !Session.Ready || LocalPlayer._instance == null || LocalPlayer.Inventory == null)
            return;
        if (Recoil.IsBusy)
        {
            var (up, side) = Recoil.Step(Time.deltaTime);
            // As if the mouse had been moved.
            LocalPlayer.CamRotator.OffsetTargetAngles(up, 0f);
            LocalPlayer.MainRotator.OffsetTargetAngles(0f, side);
        }

        if (now >= _nextLook)
        {
            _nextLook = now + LookEvery;
            _doing = "own AK";
            LookAtHand();
        }

        if (now >= _nextOthers)
        {
            _nextOthers = now + OthersEvery;
            _doing = "AKs of others";
            Tell();
            LookAtOthers();
        }

        _doing = "the place of the AK";
        AkPlace.Update(now);
    }

    public void Reset()
    {
        _mine = null;
        Others.Clear();
        Guests.Clear();
        Heard.Clear();
        Recoil.Clear();
        AkPlace.Reset();
        Safe.Reset();
        _ready = _testFires = _testAims = false;
        _state = _told = "";
        _nextLook = _nextOthers = 0f;
    }

    // ---- who holds one ----

    /// <summary>On the host, for the damage: does the player with this body hold an AK?</summary>
    public static bool IsShotBy(Transform player)
    {
        if (!_ready || player == null)
            return false;
        if (!Server.IsDedicated && player == LocalPlayer.Transform.root)
            return _mine != null;
        var setup = player.GetComponentInChildren<CoopPlayerRemoteSetup>();
        return setup != null && setup._currentHeldItems != null && setup._currentHeldItems.Contains(AkItem.Id);
    }

    private static void LookAtHand()
    {
        var right = LocalPlayer.Inventory.RightHandItem;
        var weapon = right == null || right._itemID != AkItem.Id || right.ItemObject == null || !right.ItemObject.activeInHierarchy ? null : right.ItemObject.GetComponent<RangedWeapon>();
        if (_mine != null && !_mine.Fits(weapon))
            PutAway();
        if (weapon == null || _mine != null)
            return;
        var controller = weapon.GetComponentInChildren<RangedWeaponController>();
        if (controller == null || !controller._isInitialised)
            return; // Its model is still being loaded.
        _mine = new AkOutfit(controller, weapon, LocalPlayer.Animator, true);
        _mine.MagazineIn = MagazineIn;
        _couldAim = controller._canAim;
        Trigger.LetGoFirst();
    }

    private static void PutAway()
    {
        if (_mine.Alive)
        {
            _mine.Controller._canAim = _couldAim;
            _mine.Undress();
        }

        _mine = null;
        Recoil.Clear();
    }

    private static bool IsMine(RangedWeaponController controller) => _mine != null && _mine.Alive && _mine.Controller.Pointer == controller.Pointer;

    // ---- shooting ----

    /// <summary>In place of the game's: it shoots once per press and waits for the bolt of a hunting rifle.</summary>
    private static bool BeforeFireInput(RangedWeaponController __instance)
    {
        if (_mine == null || !On || !IsMine(__instance))
            return true;
        try
        {
            Shooting(__instance);
        }
        catch (Exception e)
        {
            Failed(e);
        }

        return false;
    }

    private static void Shooting(RangedWeaponController controller)
    {
        StopTestFire();
        if (_testAims)
        {
            // What the game does while the button is held (read in its calls, the animator's name is a guess).
            _mine.Weapon.IsAiming = true;
            LocalPlayer.Animator.SetBool("aimWeapon", true);
        }

        var now = Time.time;
        var pressed = _testFires || GameInput.InputMapping.@default.PrimaryAction.IsPressed();
        var first = pressed && !_wasPressed;
        _wasPressed = pressed;
        if (_mine.Reloads)
        {
            Trigger.Update(now, pressed, false);
            return;
        }

        controller._canAim = _couldAim;
        var ammo = _mine.Weapon._ammo;
        if (ammo.IsEmpty())
        {
            Trigger.Update(now, pressed, false);
            if (!first)
                return;
            AkModel.Play(AkModel.Dry, _mine.MuzzleAt);
            if (controller.CanReload())
                controller.OnReloadAction(new InputAction.CallbackContext());
            return;
        }

        var heat = Trigger.Heat(now);
        if (!Trigger.Update(now, pressed, true))
            return;
        var bullets = BulletHandler.instance.Bullets;
        var before = bullets.Count;
        controller.TriggerFireWeapon(); // Shakes the gamepad.
        controller.FireWeapon(); // Also takes the round out and shows the flash.
        // The game's animation of the hunting rifle must not begin: it would shoot a second time.
        controller.ClearTriggeredAttack();
        _mine.Shoot();
        Count(now);
        var aims = controller.IsAiming;
        Direct(bullets, before, AkRules.Spread(aims, LocalPlayer.Rigidbody.velocity.magnitude > Walks, heat));
        var (up, side) = AkRules.Kick(aims, heat, UnityEngine.Random.Range(-1f, 1f));
        Recoil.Kick(up, side);
        if (ammo.IsEmpty())
            Trigger.LetGoFirst();
    }

    /// <summary>
    /// The game sends the bullet where its rifle points, which ours only does roughly. So the bullet that was just made is turned: from the muzzle
    /// to what lies in the middle of the view, plus the spread. Its drop is made up for up to 100 m, as with sights set to that.
    /// </summary>
    private static void Direct(Il2CppSystem.Collections.Generic.List<BulletData> bullets, int before, float spread)
    {
        if (bullets.Count <= before)
        {
            if (!_toldBullet)
                CoreLog.Info("ak: the game made no bullet that can be turned");
            _toldBullet = true;
            return;
        }

        var bullet = bullets[bullets.Count - 1];
        var speed = bullet.velocity.magnitude;
        var view = Camera.main.transform;
        var chance = UnityEngine.Random.insideUnitCircle * spread;
        var way = view.rotation * Quaternion.Euler(chance.y, chance.x, 0f) * Vector3.forward;
        var far = UnityEngine.Physics.Raycast(view.position, way, out var hit, FarthestPoint, _mine.Weapon.GetHitMask(), QueryTriggerInteraction.Ignore) && hit.transform.root != LocalPlayer.Transform.root ? hit.distance : FarthestPoint;
        var target = view.position + way * Mathf.Max(NearestPoint, far);
        var takes = Mathf.Min(far, ZeroedAt) / Mathf.Max(speed, 1f);
        var drop = 0.5f * 9.81f * takes * takes * Mathf.Max(1f, far / ZeroedAt);
        var wanted = (target + Vector3.up * drop - bullet.position).normalized;
        _turned = Vector3.Angle(bullet.velocity, wanted);
        if (speed < 1f || _turned > MostTurned)
        {
            if (!_toldBullet)
                CoreLog.Info(FormattableString.Invariant($"ak: a bullet of {speed:0} m/s was not turned by {_turned:0} degrees"));
            _toldBullet = true;
            return;
        }

        bullet.velocity = wanted * speed;
        bullets[bullets.Count - 1] = bullet;
        if (_testFires)
            _worstOff = Mathf.Max(_worstOff, Vector3.Angle(bullets[bullets.Count - 1].velocity, view.forward));
    }

    // ---- reloading ----

    /// <summary>The game's way of starting it (button, both hands free, enough rounds), but our animation.</summary>
    private static bool BeforeReloading(RangedWeaponController __instance, bool value)
    {
        if (!value || _mine == null || !On || !IsMine(__instance))
            return true;
        try
        {
            if (_mine.Reloads)
                return false;
            var clip = AkRules.ReloadFor(_mine.Weapon._ammo._currentCount, UnityEngine.Random.value < 0.3f);
            _mine.Reload(clip);
            __instance._isReloading = true;
            __instance._timeSinceReload = Time.time;
            __instance._canAim = false;
            _state = $"{clip}:{++_reloads}";
            return false;
        }
        catch (Exception e)
        {
            Failed(e);
            return true;
        }
    }

    private static void MagazineIn()
    {
        var weapon = _mine.Weapon;
        _mine.Controller.ReloadAmmo(weapon, false);
        _mine.Controller._canAim = false; // Until the hands are back.
    }

    // ---- everybody ----

    private static void LateUpdate()
    {
        if (_mine == null && Others.Count == 0 || !On)
            return;
        try
        {
            var (now, seconds) = (Time.realtimeSinceStartup, Time.deltaTime);
            _mine?.LateUpdate(now, seconds, LocalPlayer.Inventory.LeftHandItem == null);
            foreach (var one in Others.Values)
                one.LateUpdate(now, seconds, true);
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    /// <summary>A guest tells the host that it reloads, the host tells everybody.</summary>
    private static void Tell()
    {
        if (BoltNetwork.isClient)
        {
            if (_told != _state && Session.Ask(Request, _state))
                _told = _state;
            return;
        }

        if (!BoltNetwork.isRunning)
            return;
        var all = new List<(ulong, string)>();
        foreach (var entity in MultiplayerUtilities._playerEntities)
        {
            if (entity == null || !entity.isAttached)
                continue;
            var state = entity.isOwner ? _state : entity.source == null ? "" : Guests.GetValueOrDefault(Session.WhoIs(entity.source), "");
            if (state != "" && all.All(a => a.Item1 != entity.networkId.PackedValue))
                all.Add((entity.networkId.PackedValue, state));
        }

        var me = LocalPlayer.Entity;
        if (_state != "" && me != null && me.isAttached && all.All(a => a.Item1 != me.networkId.PackedValue))
            all.Add((me.networkId.PackedValue, _state));
        var text = AkList.Pack(all);
        if (text != (Session.State.Get(SharedName) ?? ""))
            Session.State.Set(SharedName, text);
    }

    private static void LookAtOthers()
    {
        if (!BoltNetwork.isRunning)
            return;
        Dictionary<ulong, string> states = null;
        var seen = new HashSet<ulong>();
        foreach (var entity in MultiplayerUtilities._playerEntities)
        {
            if (entity == null || !entity.isAttached || entity.isOwner)
                continue;
            var setup = entity.GetComponentInChildren<CoopPlayerRemoteSetup>();
            if (setup == null || setup._currentHeldItems == null || !setup._currentHeldItems.Contains(AkItem.Id))
                continue;
            var id = entity.networkId.PackedValue;
            RangedWeapon weapon = null;
            foreach (var one in setup.GetComponentsInChildren<RangedWeapon>())
            {
                if (one._weaponItemId == AkItem.Id)
                    weapon = one;
            }

            var controller = weapon == null ? null : weapon.GetComponentInChildren<RangedWeaponController>();
            if (controller == null)
                continue; // Its model is still being loaded.
            seen.Add(id);
            states ??= AkList.Unpack(Session.State.Get(SharedName));
            var state = states.GetValueOrDefault(id, "");
            if (!Others.TryGetValue(id, out var ak) || !ak.Fits(weapon))
            {
                ak?.Undress();
                Others[id] = ak = new AkOutfit(controller, weapon, setup._playerAnimator, false);
                Heard[id] = state; // What was before is over.
            }

            if (Heard.GetValueOrDefault(id, "") == state)
                continue;
            Heard[id] = state;
            if (state != "")
                ak.Reload(state.Split(':')[0]);
        }

        foreach (var id in Others.Keys.Where(k => !seen.Contains(k)).ToList())
        {
            Others[id].Undress();
            Others.Remove(id);
        }
    }

    private static void OthersShot(RangedWeaponController __instance)
    {
        if (Others.Count == 0)
            return;
        foreach (var one in Others.Values)
        {
            if (one.Alive && one.Controller.Pointer == __instance.Pointer)
                one.Shoot();
        }
    }

    private static void BeforeOthersHold(CoopPlayerRemoteSetup __instance, int __0)
    {
        if (__0 != AkItem.Id)
            return;
        try
        {
            AkItem.TeachHands(__instance._inventoryProps);
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    private static void BeforeHold(PlayerInventory __instance)
    {
        try
        {
            AkItem.TeachHands(__instance.InventoryProps);
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    private static void Failed(Exception e)
    {
        CoreLog.Fail($"ak: {e}");
        if (!Safe.Error(Time.realtimeSinceStartup))
            return;
        CoreLog.Fail("ak: too many errors, it is a plain rifle until the main menu");
        PutAway();
        foreach (var one in Others.Values)
            one.Undress();
        Others.Clear();
    }

    // ---- tests ----

    private const string Help = "FAIL core ak give, status, look, held, gone, rounds 30, empty, fire SECONDS (then: rate, straight), reload, reloading, aim on|off, aims, seat X Y Z RX RY RZ, hands on|off, others, place ..., known";

    private static void Count(float now)
    {
        if (!_testFires)
            return;
        if (_shots++ == 0)
            _firstShot = now;
        _lastShot = now;
    }

    private static float _stopFire;

    /// <summary>Called while the test holds the trigger.</summary>
    internal static void StopTestFire()
    {
        if (_testFires && Time.time >= _stopFire)
            _testFires = false;
    }

    public static string Test(string line)
    {
        var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var word = words.FirstOrDefault() ?? "";
        if (word == "place")
            return AkPlace.Test(words.Skip(1).ToArray());
        if (!On)
            return $"FAIL not ready: item {AkItem.Ready}, patched {_patched}, too many errors {Safe.Off}";
        StopTestFire();
        var inventory = LocalPlayer.Inventory;
        switch (word)
        {
            case "give":
                AkPlace.Give();
                return $"{(inventory.Owns(AkItem.Id) ? "PASS" : "FAIL")} {inventory.AmountOf(AkItem.Id, true, true)} AK, {inventory.AmountOf(AkItem.Rounds, true, true)} rounds";
            case "status":
                return $"INFO owned {inventory.AmountOf(AkItem.Id, true, true)}, rounds {inventory.AmountOf(AkItem.Rounds, true, true)}, {(_mine == null ? "not held" : _mine.Describe())}, others {Others.Count}, sounds {AkModel.Mutes ?? "ready"}, shared \"{Session.State.Get(SharedName)}\"";
            case "gone":
                return _mine == null ? "PASS no AK in the hand" : "FAIL it is still held";
            case "others":
                var bad = Others.Values.Select(o => o.Wrong()).FirstOrDefault(w => w != null);
                return $"{(Others.Count > 0 && bad == null ? "PASS" : "FAIL")} {Others.Count} other player(s) with an AK {bad} {string.Join("; ", Others.Values.Select(o => o.Describe()))}";
            case "hands" when words.Length == 2:
                AkOutfit.LeadsHands = words[1] == "on";
                return $"PASS our hands {words[1]}";
            case "seat" when words.Length == 7:
                var n = words.Skip(1).Select(w => float.TryParse(w, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var f) ? f : 0f).ToArray();
                AkOutfit.Seat(new Vector3(n[0], n[1], n[2]), new Vector3(n[3], n[4], n[5]));
                return "PASS it lies differently now";
        }

        if (_mine == null)
            return word is "held" or "fire" or "reload" or "rounds" or "aims" or "empty" or "reloading" or "rate" or "straight" ? $"FAIL no AK in the hand, right hand: {inventory.RightHandItem?.Data?.Name ?? "empty"}" : Help;
        var ammo = _mine.Weapon._ammo;
        switch (word)
        {
            case "held":
                return _mine.Wrong() is { } wrong ? $"FAIL {wrong}; {_mine.Describe()}" : $"PASS {_mine.Describe()}";
            case "rounds":
                return $"{(ammo._currentCount.ToString() == words.LastOrDefault() ? "PASS" : "FAIL")} {ammo._currentCount} of {ammo._maxCount} loaded, {inventory.AmountOf(AkItem.Rounds, true, true)} in the bag";
            case "empty":
                ammo.Remove(ammo._currentCount);
                return $"{(ammo.IsEmpty() ? "PASS" : "FAIL")} {ammo._currentCount} loaded";
            case "fire" when words.Length == 2 && float.TryParse(words[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var seconds) && seconds is > 0f and < 10f:
                (_testFires, _stopFire, _shots, _worstOff, _wasPressed) = (true, Time.time + seconds, 0, 0f, false);
                Trigger.Update(Time.time, false, false);
                return "PASS the trigger is held";
            case "rate":
                var rate = _shots < 3 ? 0f : (_shots - 1) * 60f / (_lastShot - _firstShot);
                return FormattableString.Invariant($"{(Math.Abs(rate - AkRules.RoundsPerMinute) < 70f ? "PASS" : "FAIL")} {_shots} shots, {rate:0} per minute, {ammo._currentCount} left");
            case "straight":
                return FormattableString.Invariant($"{(_shots > 0 && !_toldBullet && _worstOff is > 0f and < 6f ? "PASS" : "FAIL")} the worst of {_shots} bullets flew {_worstOff:0.00} degrees off the middle of the view, the game would have sent the last one {_turned:0.0} degrees elsewhere");
            case "reload":
                if (!_mine.Controller.CanReload())
                    return $"FAIL cannot reload, {ammo._currentCount} loaded, {inventory.AmountOf(AkItem.Rounds, true, true)} in the bag";
                _mine.Controller.OnReloadAction(new InputAction.CallbackContext());
                return "PASS";
            case "reloading":
                return $"{(_mine.Reloads ? "PASS" : "FAIL")} {_mine.Describe()}";
            case "aim" when words.Length == 2:
                _testAims = words[1] == "on";
                if (!_testAims)
                {
                    _mine.Weapon.IsAiming = false;
                    LocalPlayer.Animator.SetBool("aimWeapon", false);
                }

                return $"PASS aiming {words[1]}";
            case "aims":
                var (degrees, off) = _mine.Sights();
                return FormattableString.Invariant($"{(_mine.Controller.IsAiming && degrees < 1f && off < 0.5f ? "PASS" : "FAIL")} aims {_mine.Controller.IsAiming}, sights {degrees:0.0} degrees and {off:0.0} cm off the middle");
            default:
                return Help;
        }
    }
}
