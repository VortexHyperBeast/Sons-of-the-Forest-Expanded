using Sons.Gameplay;
using TheForest.Utils;

namespace ExpandedCore;

/// <summary>
/// Strength holds you on the Knight V. Each PC raises the limits of its own rider by its own Strength, so nothing but the host's setting is sent.
/// The game's checks are not touched, only the numbers they compare with; the numbers are <see cref="KnightVRules"/>.
/// </summary>
internal sealed class KnightV : IFeature
{
    private const float CheckEvery = 0.5f;

    public static readonly Type[] GameTypes = { typeof(PlayerKnightVAction), typeof(KnightVControlDefinition), typeof(Vitals) };

    private static KnightVControlDefinition _definition;
    private static (float Collision, float Landing, float MinSpeed, float AirTime, float AirHeight) _game;
    private static KnightVRules.Grip _applied = KnightVRules.Grip.Game;
    private float _next;

    public string Name => "knight v";
    public float Rest => 0.1f;

    public void Update(float now)
    {
        if (now < _next)
            return;
        _next = now + CheckEvery;
        if (!Session.Ready || !LocalPlayer.IsInWorld || (_definition == null && !Find()))
            return;
        var vitals = LocalPlayer.Vitals;
        Apply(KnightVRules.For(vitals.CurrentStrengthLevel, vitals._maxStrengthLevel, Settings.KnightVPercent));
    }

    public void Reset()
    {
        // The definition outlives the world, the next one starts from the game's numbers.
        if (_definition != null)
            Apply(KnightVRules.Grip.Game);
        _next = 0f;
    }

    private static bool Find()
    {
        var action = LocalPlayer.Transform.root.GetComponentInChildren<PlayerKnightVAction>(true);
        var definition = action == null ? null : action._controlDefinition;
        if (definition == null)
            return false;
        _definition = definition;
        _game = (definition._CollisionWipeoutMinChangeInVelocity_k__BackingField, definition._FallWipeoutMinChangeInVelocity_k__BackingField,
            definition._WipeoutMinVelocity_k__BackingField, definition._FallDismountMinTime_k__BackingField, definition._FallDismountMinDistance_k__BackingField);
        _applied = KnightVRules.Grip.Game;
        CoreLog.Info(FormattableString.Invariant(
            $"knight v: the game's limits: hit {_game.Collision:0.##}, landing {_game.Landing:0.##}, lowest speed {_game.MinSpeed:0.##}, in the air {_game.AirTime:0.##} s and {_game.AirHeight:0.##} m"));
        return true;
    }

    private static void Apply(KnightVRules.Grip grip)
    {
        if (grip == _applied)
            return;
        _applied = grip;
        _definition._CollisionWipeoutMinChangeInVelocity_k__BackingField = _game.Collision * grip.Hit;
        _definition._FallWipeoutMinChangeInVelocity_k__BackingField = _game.Landing * grip.Hit;
        _definition._WipeoutMinVelocity_k__BackingField = _game.MinSpeed * grip.Speed;
        _definition._FallDismountMinTime_k__BackingField = _game.AirTime * grip.Air;
        _definition._FallDismountMinDistance_k__BackingField = _game.AirHeight * grip.Air;
        CoreLog.Info(Describe());
    }

    private static string Describe() => FormattableString.Invariant(
        $"knight v: hit limit x{_applied.Hit:0.00}, lowest speed x{_applied.Speed:0.00}, air x{_applied.Air:0.00}");

    public static string Test(string what)
    {
        if (what != "status")
            return "FAIL core knightv status";
        if (!LocalPlayer.IsInWorld || _definition == null)
            return "FAIL knight v: the game's limits were not found";
        return FormattableString.Invariant(
            $"PASS {Describe()}, Strength {LocalPlayer.Vitals.CurrentStrengthLevel} of {LocalPlayer.Vitals._maxStrengthLevel}, setting {Settings.KnightVPercent} %, now: hit {_definition._CollisionWipeoutMinChangeInVelocity_k__BackingField:0.##}, landing {_definition._FallWipeoutMinChangeInVelocity_k__BackingField:0.##}");
    }
}
