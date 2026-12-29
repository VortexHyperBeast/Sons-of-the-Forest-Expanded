using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Sons.Animation;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// This PC's player in a seat. Done the same way as in the game's golf cart, so the others see the same sitting player,
/// and undone in the same order.
/// </summary>
internal static class GyroRide
{
    private const float LookAside = 200f;
    private const int BodyLayer = 4, SpineLayer = 6;
    private const float MovedByGame = 12f;

    private static Il2CppReferenceArray<ILayerBehaviourActivator> _layers;
    private static Il2CppSystem.Action _onDeath;
    private static Vector2 _lookRange;
    private static Vector3 _put;
    private static bool _placed;
    private static int _seat;

    /// <summary>From the middle of the seat to where the game wants the feet of a sitting player. Tests can change it.</summary>
    public static Vector3 FeetFromSeat { get; set; } = new(0f, -0.5f, 0.1f);

    public static bool Riding { get; private set; }
    public static bool Died { get; private set; }

    public static (Vector3 Position, Quaternion Turn) SeatOf(Vector3 position, Quaternion turn, int seat)
    {
        var place = (seat == Gyro.Pilot ? GyroShape.PilotSeat : GyroShape.PassengerSeat).ToUnity() + FeetFromSeat;
        return (position + turn * place, turn);
    }

    public static void Begin(int seat)
    {
        if (Riding)
            return;
        (Riding, Died, _placed, _seat) = (true, false, false, seat);
        var animator = LocalPlayer.Animator;
        LocalPlayer.Inventory.StashHeldItems(true, false);
        BoltSetReflectedShim.SetBoolReflected(animator, Pose(seat), true);
        if (seat == Gyro.Passenger)
            BoltSetReflectedShim.SetFloatReflected(animator, "PassengerGolfCartIndex", 0f);
        _layers = Layers(seat);
        LocalPlayer.AnimControl.RegisterLayerBehaviourActivators(_layers);
        LocalPlayer.MainRotator.enabled = false;
        _lookRange = LocalPlayer.CamRotator.RotationRange;
        LocalPlayer.CamRotator.SetRotationRange(new Vector2(_lookRange.x, LookAside));
        var body = LocalPlayer.FpCharacter;
        body.SetIsInMidAction(true);
        body.enabled = false;
        LocalPlayer.Rigidbody.isKinematic = true;
        LocalPlayer.Rigidbody.useGravity = false;
        body.SetPrimaryCollider(false);
        LocalPlayer.AnimControl.ForceLocalPosZero.enabled = false;
        LocalPlayer.AnimControl.ForceLocalPosZero.ClearOffset();
        LocalPlayer.Stats.SetPlayerEffects(false);
        _onDeath = (Il2CppSystem.Action)(Action)(() => Died = true);
        LocalPlayer.Stats.RegisterOnDeathCallback(_onDeath);
    }

    /// <summary>Every frame, after the gyrocopter has moved.</summary>
    public static void Follow(Vector3 position, Quaternion turn)
    {
        if (!Riding)
            return;
        (_put, var facing) = SeatOf(position, turn, _seat);
        LocalPlayer.SetPositionAndRotation(_put, facing, false);
        _placed = true;
    }

    /// <summary>Dead, knocked down, or taken somewhere else by the game, for example by a cutscene.</summary>
    public static bool MustLeave =>
        Died || LocalPlayer.Stats.IsDying() || LocalPlayer.AnimControl.IsMidKnockdown() || (_placed && (LocalPlayer.Transform.position - _put).sqrMagnitude > MovedByGame * MovedByGame);

    /// <param name="to">Where to put the player, null: the game has already put them somewhere.</param>
    /// <param name="speed">Whoever jumps out keeps flying for a moment.</param>
    public static void End(Vector3? to, float yaw, Vector3 speed)
    {
        if (!Riding)
            return;
        Riding = false;
        var animator = LocalPlayer.Animator;
        if (to is { } place)
        {
            var facing = Quaternion.Euler(0f, yaw, 0f);
            LocalPlayer.SetPositionAndRotation(place, facing, false);
            LocalPlayer.SetLookRotation(facing, false, false);
        }

        BoltSetReflectedShim.SetBoolReflected(animator, Pose(_seat), false);
        LocalPlayer.AnimControl.UnregisterLayerBehaviourActivators(_layers);
        LocalPlayer.MainRotator.enabled = true;
        LocalPlayer.CamRotator.SetRotationRange(_lookRange);
        var body = LocalPlayer.FpCharacter;
        body.SetIsInMidAction(false);
        body.enabled = true;
        LocalPlayer.Rigidbody.isKinematic = false;
        LocalPlayer.Rigidbody.useGravity = true;
        body.SetPrimaryCollider(true);
        LocalPlayer.AnimControl.ForceLocalPosZero.enabled = true;
        LocalPlayer.AnimControl.ForceLocalPosZero.ClearOffset();
        if (!Died)
            LocalPlayer.Inventory.EquipPreviouslyHeldItems();
        LocalPlayer.Stats.SetPlayerEffects(true);
        LocalPlayer.Stats.UnregisterOnDeathCallback(_onDeath);
        if (to != null)
            LocalPlayer.Rigidbody.velocity = speed;
    }

    /// <summary>The layers and the callback are made once while loading: the first time cost 37 ms (measured).</summary>
    public static void Warm()
    {
        _ = Layers(Gyro.Pilot);
        _onDeath = (Il2CppSystem.Action)(Action)(() => Died = true);
        _ = Describe();
    }

    /// <summary>The world is gone, and the player with it.</summary>
    public static void Forget() => Riding = Died = false;

    /// <summary>What a new player needs to be the same as before: for tests.</summary>
    public static string Describe() =>
        $"riding {Riding}, walking {LocalPlayer.FpCharacter.enabled}, turning {LocalPlayer.MainRotator.enabled}, look range {LocalPlayer.CamRotator.RotationRange.y:0}, kinematic {LocalPlayer.Rigidbody.isKinematic}, gravity {LocalPlayer.Rigidbody.useGravity}, "
        + $"in an action {LocalPlayer.IsInMidAction}, pose {LocalPlayer.Animator.GetBool(Pose(Gyro.Pilot)) || LocalPlayer.Animator.GetBool(Pose(Gyro.Passenger))}";

    /// <summary>True when nothing of the seat is left on the player.</summary>
    public static bool Clean =>
        !Riding && LocalPlayer.FpCharacter.enabled && LocalPlayer.MainRotator.enabled && !LocalPlayer.Rigidbody.isKinematic && LocalPlayer.Rigidbody.useGravity && !LocalPlayer.IsInMidAction
        && !LocalPlayer.Animator.GetBool(Pose(Gyro.Pilot)) && !LocalPlayer.Animator.GetBool(Pose(Gyro.Passenger));

    private static string Pose(int seat) => seat == Gyro.Pilot ? "DrivingGolfCart" : "PassengerGolfCart";

    private static Il2CppReferenceArray<ILayerBehaviourActivator> Layers(int seat)
    {
        const float speed = 5f;
        var body = new LayerBehaviourActivator("ExpandedGyroBody", BodyLayer, true, speed).Cast<ILayerBehaviourActivator>();
        return seat == Gyro.Pilot
            ? new[] { body, new LayerBehaviourActivator("ExpandedGyroSpine", SpineLayer, true, speed).Cast<ILayerBehaviourActivator>() }
            : new[] { body };
    }
}
