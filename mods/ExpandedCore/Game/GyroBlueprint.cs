using Sons.Gameplay;
using SonsSdk;
using TheForest.Utils;
using UnityEngine;
using GameInput = Sons.Input.InputSystem;
using Object = UnityEngine.Object;

namespace ExpandedCore;

/// <summary>
/// The sheet of paper next to the chainsaw in the Entertainment bunker. The first player who comes near finds out where exactly
/// the chainsaw lies, from then on the place is part of the world.
/// </summary>
internal static class GyroBlueprint
{
    private const int Chainsaw = 394;
    private const float LookEvery = 1.5f;
    private const float SeeFrom = 25f;
    private const float ShowFrom = 60f;
    private const float Reach = 2.6f;

    /// <summary>The bunker lies between its two doors. Numbers from the wiki's list of places to teleport to.</summary>
    private static readonly Vector3 Entrance = new(-1192.75f, 66.94f, 140.7f), Exit = new(-986.07f, 93.35f, 120.83f);

    private static GameObject _sheet;
    private static float _nextLook;
    private static bool _told;

    /// <summary>Where the last chainsaw was seen, for tests.</summary>
    public static Vector3? ChainsawSeen { get; private set; }

    public static bool IsShown => _sheet is not null;

    public static void Update(float now)
    {
        if (Gyros.Known)
        {
            Remove();
            return;
        }

        var me = LocalPlayer.Transform.position;
        if (Gyros.Spot is not { } spot)
        {
            Remove();
            if (now >= _nextLook)
            {
                _nextLook = now + LookEvery;
                Look(me);
            }

            return;
        }

        var near = (spot.Position - me).sqrMagnitude < ShowFrom * ShowFrom;
        if (!near)
        {
            Remove();
            return;
        }

        if (_sheet == null)
        {
            _sheet = MakeSheet();
            _sheet.transform.SetPositionAndRotation(spot.Position, Quaternion.Euler(0f, spot.Yaw, 0f));
        }

        if (!Gyros.LooksAt(spot.Position, Reach, 0.35f))
            return;
        GyroHud.Sign(spot.Position + Vector3.up * 0.12f);
        GyroHud.Say("Blueprint: Gyrocopter");
        if (GameInput.InputMapping.@default.Take.WasPressedThisFrame())
            Gyros.Ask(GyroBook.AskFound());
    }

    private static GameObject MakeSheet() => GyroModel.Sheet(GyroPage.Picture, 0.42f, 0.6f);

    /// <summary>The first sheet costs 50 ms (measured), so that happens while loading.</summary>
    public static void Warm()
    {
        var sheet = MakeSheet();
        sheet.SetActive(false);
        Object.Destroy(sheet);
    }

    public static void Remove()
    {
        if (_sheet != null)
            Object.Destroy(_sheet);
        _sheet = null;
    }

    public static void Reset()
    {
        Remove();
        (_told, ChainsawSeen, _nextLook) = (false, null, 0f);
    }

    private static void Look(Vector3 me)
    {
        var middle = (Entrance + Exit) / 2f;
        var away = new Vector2(me.x - middle.x, me.z - middle.z).magnitude;
        var owns = LocalPlayer.Inventory.Owns(Chainsaw);
        if (owns && !_told)
        {
            // Whoever has the chainsaw was there before the blueprint was.
            _told = true;
            SonsTools.ShowMessage("Somebody left a blueprint at the entrance of the Entertainment bunker", 10f);
        }

        if (away > 220f)
            return;
        if (FindChainsaw(me) is { } saw)
        {
            ChainsawSeen = saw;
            Tell(Beside(saw), "next to the chainsaw");
        }
        else if (owns && (me - Entrance).magnitude < SeeFrom)
        {
            Tell(OnFloor(me + (Entrance - me).normalized * Math.Min(2f, (Entrance - me).magnitude), me.y) ?? me, "at the entrance, the chainsaw was taken before");
        }
    }

    private static void Tell(Vector3 at, string where)
    {
        CoreLog.Info(FormattableString.Invariant($"gyrocopter: the blueprint lies {where}, at {at.x:0.0} {at.y:0.0} {at.z:0.0}"));
        Gyros.Ask(GyroBook.AskSpot(at.ToPlain(), 25f));
    }

    private static Vector3? FindChainsaw(Vector3 me)
    {
        foreach (var found in UnityEngine.Physics.OverlapSphere(me, SeeFrom, 1 << LayerMask.NameToLayer("PickUp"), QueryTriggerInteraction.Collide))
        {
            var pickUp = found.GetComponentInParent<PickUp>();
            if (pickUp != null && pickUp._itemId == Chainsaw)
                return pickUp.transform.position;
        }

        return null;
    }

    /// <summary>On the same table or floor, as near as there is room for it.</summary>
    private static Vector3 Beside(Vector3 saw)
    {
        for (var i = 0; i < 16; i++)
        {
            var at = saw + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * (i < 8 ? 0.65f : 0.95f);
            if (OnFloor(at, saw.y) is { } place && Mathf.Abs(place.y - saw.y) < 0.45f)
                return place;
        }

        return OnFloor(saw, saw.y) ?? saw;
    }

    private static Vector3? OnFloor(Vector3 at, float height)
    {
        at.y = height + 0.5f;
        return UnityEngine.Physics.Raycast(at, Vector3.down, out var hit, 2.5f, UnityEngine.Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && hit.normal.y > 0.9f
            ? hit.point + Vector3.up * 0.012f
            : null;
    }
}
