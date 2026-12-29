using HarmonyLib;
using Sons.Gameplay;
using TheForest.Utils;

namespace ExpandedCore;

/// <summary>
/// Nobody falls off the Knight V: the rider gets off only by choice, when going down or dying, or in deep water. Each PC sees to its own rider,
/// so nothing but the host's switch is sent. Crashes, landings and long flights are the game's checks against numbers in its data, which are
/// put out of reach. A hit of an enemy goes another way: the knock-down itself is left out while riding, the damage stays.
/// </summary>
internal sealed class KnightV : IFeature
{
    private const float CheckEvery = 0.1f;
    private const float Never = 1e9f;

    public static readonly Type[] GameTypes = { typeof(PlayerKnightVAction), typeof(KnightVControlDefinition), typeof(PlayerAnimatorControl) };

    private static PlayerKnightVAction _action;
    private static KnightVControlDefinition _definition;
    private static (float Collision, float Landing, float MinSpeed, float AirTime, float AirHeight) _game;
    private static bool _stays;
    private static int _knockdownsLeftOut;
    private float _next;

    public string Name => "knight v";
    public float Rest => 0.1f;

    private static bool Riding => _action != null && _action._state is { } state && state._IsRiding_k__BackingField;

    private static bool Down => Team.IsDown || LocalPlayer.Stats.IsDying() || LocalPlayer.Stats.IsDead() || LocalPlayer.Vitals.GetHealth() <= 0f;

    public void Update(float now)
    {
        if (now < _next)
            return;
        _next = now + CheckEvery;
        if (!Session.Ready || !LocalPlayer.IsInWorld || (_action == null && !Find()))
            return;
        Stay(Settings.KnightVOn);
        // The game only takes the dead off; somebody who is down must not stay on either.
        if (_stays && Riding && Down)
        {
            _action.TriggerDismount(false, false, false);
            CoreLog.Info("knight v: off, because the rider is down");
        }
    }

    public void Reset()
    {
        // The definition outlives the world, the next one starts from the game's numbers.
        if (_definition != null)
            Stay(false);
        _action = null;
        _next = 0f;
        _knockdownsLeftOut = 0;
    }

    private static bool Find()
    {
        var action = LocalPlayer.Transform.root.GetComponentInChildren<PlayerKnightVAction>(true);
        var definition = action == null ? null : action._controlDefinition;
        if (definition == null)
            return false;
        _action = action;
        // Read only once: later they may be ours.
        if (_definition == null)
        {
            _definition = definition;
            _game = (definition._CollisionWipeoutMinChangeInVelocity_k__BackingField, definition._FallWipeoutMinChangeInVelocity_k__BackingField,
                definition._WipeoutMinVelocity_k__BackingField, definition._FallDismountMinTime_k__BackingField, definition._FallDismountMinDistance_k__BackingField);
            CoreLog.Info(FormattableString.Invariant(
                $"knight v: the game's limits: hit {_game.Collision:0.##}, landing {_game.Landing:0.##}, lowest speed {_game.MinSpeed:0.##}, in the air {_game.AirTime:0.##} s and {_game.AirHeight:0.##} m"));
        }

        return true;
    }

    private static void Stay(bool stays)
    {
        if (stays == _stays)
            return;
        _stays = stays;
        _definition._CollisionWipeoutMinChangeInVelocity_k__BackingField = stays ? Never : _game.Collision;
        _definition._FallWipeoutMinChangeInVelocity_k__BackingField = stays ? Never : _game.Landing;
        _definition._WipeoutMinVelocity_k__BackingField = stays ? Never : _game.MinSpeed;
        _definition._FallDismountMinTime_k__BackingField = stays ? Never : _game.AirTime;
        _definition._FallDismountMinDistance_k__BackingField = stays ? Never : _game.AirHeight;
        CoreLog.Info($"knight v: {(stays ? "nobody falls off" : "as in the game")}");
    }

    [HarmonyPatch(typeof(PlayerAnimatorControl), nameof(PlayerAnimatorControl.StartKnockdown))]
    internal static class KnockdownPatch
    {
        private static bool Prefix(PlayerAnimatorControl __instance)
        {
            if (!_stays || !Riding || __instance != LocalPlayer.AnimControl || Down)
                return true;
            _knockdownsLeftOut++;
            CoreLog.Info("knight v: stayed on, the knock-down is left out");
            return false;
        }
    }

    // ---- for the test console ----

    public static string Test(string what)
    {
        if (what is "on" or "off")
        {
            if (BoltNetwork.isClient)
                return "FAIL the host's setting counts";
            Settings.KnightV.Value = what == "on";
            return $"PASS never falling off is {what}";
        }

        if (!LocalPlayer.IsInWorld && what != "walking")
            return "FAIL the player is not in a world";
        var text = $"never falling off {(_stays ? "on" : "off")}, riding {(Riding ? "yes" : "no")}, knock-downs left out {_knockdownsLeftOut}";
        return what switch
        {
            "status" => $"{(_definition != null ? "PASS" : "FAIL")} {text}",
            "walking" => $"{(Riding ? "FAIL" : "PASS")} {text}",
            _ => "FAIL core knightv status, on, off, walking",
        };
    }
}
