using Sons.Ai.Vail;
using TheForest.Utils;
using UnityEngine;
using Numerics = System.Numerics;

namespace ExpandedCore;

/// <summary>The game's ground, water and walls for <see cref="GyroFlight"/>.</summary>
internal sealed class GyroSolid : IGyroWorld
{
    private const float LookFrom = 1f;
    private const float LookDown = 600f;
    private const float NoGround = -500f;
    private static int _mask;
    private float _water = float.MinValue;

    // High up nothing changes from step to step, and every look costs time: with these it takes a few a second instead of several in every frame.
    private const float High = 20f, LooksEvery = 0.12f;
    private const float TubeLength = 14f, TubeRoom = 1.4f, TubeLasts = 0.8f;
    private float _floorAt = -1f, _nextTube, _tubeSince = -1f;
    private GyroFloor _floor;
    private Collider _met;
    private Vector3 _tubeFrom, _tubeWay;

    /// <summary>Everything a player bumps into, but nobody who walks and nothing that lies around.</summary>
    private static int Mask
    {
        get
        {
            if (_mask != 0)
                return _mask;
            // The player's object itself lies on a layer that collides with nothing (first round in the game), the capsule in it is what bumps into things.
            var body = LocalPlayer.Rigidbody;
            var own = 0;
            foreach (var capsule in LocalPlayer.GameObject.GetComponentsInChildren<CapsuleCollider>(true))
            {
                if (!capsule.isTrigger && capsule.attachedRigidbody == body)
                    own |= 1 << capsule.gameObject.layer;
            }

            int mask = ProjectSettings.StandableLayerMask();
            for (var layer = 0; layer < 32; layer++)
            {
                for (var mine = 0; mine < 32; mine++)
                {
                    if ((own & 1 << mine) != 0 && !UnityEngine.Physics.GetIgnoreLayerCollision(mine, layer))
                        mask |= 1 << layer;
                }
            }

            foreach (var name in new[] { "Player", "PlayerNet", "PickUp", "Character", "Enemy", "Ragdoll", "Water" })
            {
                var layer = LayerMask.NameToLayer(name);
                if (layer >= 0)
                    mask &= ~(1 << layer);
            }

            return _mask = mask;
        }
    }

    /// <summary>For tests: null when a ray finds what the player stands on.</summary>
    public static string Problem()
    {
        if (Mask == 0)
            return "it would fly through everything";
        var from = LocalPlayer.Transform.position + Vector3.up;
        return UnityEngine.Physics.Raycast(from, Vector3.down, 4f, Mask, QueryTriggerInteraction.Ignore) ? null : "it does not feel the ground under the player";
    }

    public static string Layers() => string.Join(", ", Enumerable.Range(0, 32).Where(i => (Mask & 1 << i) != 0).Select(LayerMask.LayerToName));

    /// <summary>Once per frame, the water does not move faster than that.</summary>
    public void LookAtWater(Vector3 at)
    {
        if (IsHigh(at))
            return;
        var below = at + Vector3.down * 3f;
        var depth = Sons.Physics.WaterUtilities.WorldPositionDepthInWater(below, false);
        _water = depth > 0f ? below.y + depth : float.MinValue;
    }

    public GyroFloor Floor(Numerics.Vector3 wheels)
    {
        var at = wheels.ToUnity();
        if (IsHigh(at))
            return _floor;
        var (height, normal) = Ground(at);
        _floorAt = Time.time;
        return _floor = _water > height + 0.15f ? new GyroFloor(_water, Numerics.Vector3.UnitY, true) : new GyroFloor(height, normal.ToPlain(), false);
    }

    private bool IsHigh(Vector3 at) => _floorAt >= 0f && Time.time >= _floorAt && Time.time < _floorAt + LooksEvery && at.y > _floor.Height + High;

    /// <summary>For tests: something a gyrocopter bumps into on this way.</summary>
    public static bool Hits(Vector3 from, Vector3 to) =>
        UnityEngine.Physics.SphereCast(from, 1.5f, (to - from).normalized, out _, (to - from).magnitude, Mask & ~LayerMask.GetMask("Terrain"), QueryTriggerInteraction.Ignore);

    public static (float Height, Vector3 Normal) Ground(Vector3 at)
    {
        var (height, normal) = (NoGround, Vector3.up);
        if (UnityEngine.Physics.Raycast(at + Vector3.up * LookFrom, Vector3.down, out var hit, LookDown, Mask, QueryTriggerInteraction.Ignore))
            (height, normal) = (hit.point.y, hit.normal);
        // Far from every player the ground is not solid, but its height is known.
        var terrain = Endnight.Environment.TerrainUtilities.GetTerrainHeight(at);
        // Nothing at all below: it got under the ground, and would fall for ever.
        return terrain > height && (terrain < at.y + LookFrom || height <= NoGround) ? (terrain, Vector3.up) : (height, normal);
    }

    public bool Blocked(Numerics.Vector3 center, float radius, Numerics.Vector3 way, out float share, out Numerics.Vector3 normal)
    {
        (share, normal) = (1f, default);
        var length = way.Length();
        var from = center.ToUnity();
        if (IsInTube(from) && IsInTube(from + way.ToUnity()))
            return false;
        if (Time.time >= _nextTube || Time.time < _nextTube - 1f)
        {
            _nextTube = Time.time + LooksEvery;
            _tubeWay = (way / length).ToUnity();
            var free = !UnityEngine.Physics.CheckSphere(from, radius + TubeRoom, Mask, QueryTriggerInteraction.Ignore)
                       && !UnityEngine.Physics.SphereCast(from, radius + TubeRoom, _tubeWay, out _, TubeLength, Mask, QueryTriggerInteraction.Ignore);
            (_tubeFrom, _tubeSince) = (from, free ? Time.time : -1f);
            if (free)
                return false;
        }

        if (!UnityEngine.Physics.SphereCast(center.ToUnity(), radius, (way / length).ToUnity(), out var hit, length, Mask, QueryTriggerInteraction.Ignore))
            return false;
        _met = hit.collider;
        share = Math.Clamp((hit.distance - 0.01f) / length, 0f, 1f);
        normal = hit.normal.ToPlain();
        return true;
    }

    /// <summary>What it bumped into last, for the log.</summary>
    public string Met => _met == null ? "nothing" : $"{_met.name} ({LayerMask.LayerToName(_met.gameObject.layer)})";

    /// <summary>In the piece of air ahead that was found empty.</summary>
    private bool IsInTube(Vector3 at)
    {
        if (_tubeSince < 0f || Time.time < _tubeSince || Time.time > _tubeSince + TubeLasts)
            return false;
        var way = at - _tubeFrom;
        var along = Vector3.Dot(way, _tubeWay);
        return along is >= 0f and <= TubeLength && (way - _tubeWay * along).sqrMagnitude < TubeRoom * TubeRoom;
    }

    /// <summary>The ground does not count, its slope is checked apart.</summary>
    public static bool HasRoom(Vector3 at, Quaternion turn) =>
        !UnityEngine.Physics.CheckBox(at + Vector3.up * 1.6f, new Vector3(1.2f, 1.1f, 2.2f), turn, Mask & ~LayerMask.GetMask("Terrain"), QueryTriggerInteraction.Ignore);
}

internal static class GyroConvert
{
    public static Vector3 ToUnity(this Numerics.Vector3 v) => new(v.X, v.Y, v.Z);
    public static Numerics.Vector3 ToPlain(this Vector3 v) => new(v.x, v.y, v.z);
    public static Quaternion Turn(this GyroPose pose) => Quaternion.Euler(-pose.Nose, pose.Yaw, -pose.Bank);
}
