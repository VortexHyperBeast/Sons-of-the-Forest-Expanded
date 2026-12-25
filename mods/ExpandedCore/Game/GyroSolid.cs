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

    /// <summary>Everything a player bumps into, but nobody who walks and nothing that lies around.</summary>
    private static int Mask
    {
        get
        {
            if (_mask != 0)
                return _mask;
            var player = TheForest.Utils.LocalPlayer.GameObject.layer;
            var mask = 0;
            for (var layer = 0; layer < 32; layer++)
            {
                if (layer != player && !UnityEngine.Physics.GetIgnoreLayerCollision(player, layer))
                    mask |= 1 << layer;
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

    public static string Layers() => string.Join(", ", Enumerable.Range(0, 32).Where(i => (Mask & 1 << i) != 0).Select(LayerMask.LayerToName));

    /// <summary>Once per frame, the water does not move faster than that.</summary>
    public void LookAtWater(Vector3 at)
    {
        var below = at + Vector3.down * 3f;
        var depth = Sons.Physics.WaterUtilities.WorldPositionDepthInWater(below, false);
        _water = depth > 0f ? below.y + depth : float.MinValue;
    }

    public GyroFloor Floor(Numerics.Vector3 wheels)
    {
        var at = wheels.ToUnity();
        var (height, normal) = Ground(at);
        return _water > height + 0.15f ? new GyroFloor(_water, Numerics.Vector3.UnitY, true) : new GyroFloor(height, normal.ToPlain(), false);
    }

    public static (float Height, Vector3 Normal) Ground(Vector3 at)
    {
        var (height, normal) = (NoGround, Vector3.up);
        if (UnityEngine.Physics.Raycast(at + Vector3.up * LookFrom, Vector3.down, out var hit, LookDown, Mask, QueryTriggerInteraction.Ignore))
            (height, normal) = (hit.point.y, hit.normal);
        // Far from every player the ground is not solid, but its height is known.
        var terrain = Endnight.Environment.TerrainUtilities.GetTerrainHeight(at);
        return terrain > height && terrain < at.y + LookFrom ? (terrain, Vector3.up) : (height, normal);
    }

    public bool Blocked(Numerics.Vector3 center, float radius, Numerics.Vector3 way, out float share, out Numerics.Vector3 normal)
    {
        (share, normal) = (1f, default);
        var length = way.Length();
        if (!UnityEngine.Physics.SphereCast(center.ToUnity(), radius, (way / length).ToUnity(), out var hit, length, Mask, QueryTriggerInteraction.Ignore))
            return false;
        share = Math.Clamp((hit.distance - 0.01f) / length, 0f, 1f);
        normal = hit.normal.ToPlain();
        return true;
    }

    public static bool HasRoom(Vector3 at, Quaternion turn) =>
        !UnityEngine.Physics.CheckBox(at + Vector3.up * 1.6f, new Vector3(1.2f, 1.1f, 2.2f), turn, Mask, QueryTriggerInteraction.Ignore);
}

internal static class GyroConvert
{
    public static Vector3 ToUnity(this Numerics.Vector3 v) => new(v.X, v.Y, v.Z);
    public static Numerics.Vector3 ToPlain(this Vector3 v) => new(v.x, v.y, v.z);
    public static Quaternion Turn(this GyroPose pose) => Quaternion.Euler(-pose.Nose, pose.Yaw, -pose.Bank);
}
