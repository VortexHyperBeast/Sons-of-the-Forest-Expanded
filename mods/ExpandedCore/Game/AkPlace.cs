using Sons.Gameplay;
using Sons.Gui.Input;
using Sons.Items.Core;
using SonsSdk;
using TheForest.Utils;
using UnityEngine;
using GameInput = Sons.Input.InputSystem;
using Object = UnityEngine.Object;

namespace ExpandedCore;

/// <summary>
/// The AK-74 lies in the Residential bunker, which needs the guest keycard and is one of the last. Every player finds one there, also when a
/// friend was first. The first who comes near something of the game's own there finds out the exact place, the world remembers it.
/// </summary>
internal static class AkPlace
{
    private const string DataName = "ak", SpotName = "ak spot", AskSpot = "ak spot", AskTake = "ak take", Answer = "ak yours";
    private const float LookEvery = 1.5f, SeeFrom = 25f, ShowFrom = 50f, Reach = 2.6f, AskAgain = 3f;

    /// <summary>What lies in that bunker, by the game's names, best first.</summary>
    private static readonly string[] Beside = { "Katana", "GoldMask", "GoldenMask", "SpaceSuit", "LeatherSuit" };

    /// <summary>The way in from the caves, from a map of the game (pindrop.gg): for a player who has emptied the bunker already.</summary>
    private static readonly Vector2 Entrance = new(1230f, -652f);

    private static readonly AkFinds Finds = new(); // On the host.
    private static readonly HashSet<int> Marks = new();
    private static GameObject _lies;
    private static GameObject _sign;
    private static Vector3? _spot;
    private static bool _have, _told;
    private static bool _test; // The test player owns one already and has emptied the bunker.
    private static float _nextLook, _nextAsk;
    private static string _readFrom;

    public static bool IsShown => _lies is not null;
    private static bool Host => !BoltNetwork.isClient;

    public static void Init()
    {
        Session.OnRequest(AskSpot, (_, text) =>
        {
            if (AkFinds.ReadSpot(text) is { } at)
                Found(at.X, at.Y, at.Z);
        });
        Session.OnRequest(AskTake, (guest, _) => TakenBy(guest, Session.KeyOf(guest)));
        Session.OnAnswer(Answer, text =>
        {
            _have = true;
            if (text == "yes")
            {
                Give();
                SonsTools.ShowMessage("AK-74M: thirty rounds, fully automatic. It uses rifle ammo.", 8f);
            }
        });
        Session.State.Changed += (name, value) =>
        {
            if (name == SpotName)
                _spot = AkFinds.ReadSpot(value) is { } at ? new Vector3(at.X, at.Y, at.Z) : null;
        };
        Session.State.Removed += name =>
        {
            if (name is null or SpotName)
                _spot = null;
        };
        Worlds.Saving += () =>
        {
            // What was loaded and not read yet stays as it is: an empty list would give everybody a second one.
            if (Host && _readFrom == null)
                Worlds.Data.Parts[DataName] = Finds.Write();
        };
        Worlds.Loaded += () => _readFrom = Worlds.Data.Parts.GetValueOrDefault(DataName) ?? "";
    }

    public static void Give()
    {
        LocalPlayer.Inventory.AddItem(AkItem.Id, 1, true, false, null);
        LocalPlayer.Inventory.AddItem(AkItem.Rounds, AkRules.FoundRounds, true, false, null);
    }

    /// <summary>What was found and taken, from the world. All that a dedicated server has to do here.</summary>
    public static void UpdateHost()
    {
        if (!Host || _readFrom == null)
            return;
        Finds.Read(_readFrom);
        _readFrom = null;
        Share();
    }

    public static void Update(float now)
    {
        UpdateHost();

        if (_have || !Settings.AssaultRifleOn || (!_test && LocalPlayer.Inventory.Owns(AkItem.Id)))
        {
            Remove();
            return;
        }

        var me = LocalPlayer.Transform.position;
        if (!AkFinds.IsInBunker(me.x, me.y, me.z))
        {
            Remove();
            return;
        }

        if (_spot is not { } spot)
        {
            if (now >= _nextLook)
            {
                _nextLook = now + LookEvery;
                Look(me);
            }

            return;
        }

        if ((spot - me).sqrMagnitude > ShowFrom * ShowFrom)
        {
            Remove();
            return;
        }

        if (_lies == null)
        {
            _lies = AkModel.Lying(0);
            _lies.transform.SetPositionAndRotation(spot, Quaternion.Euler(0f, 35f, 0f));
        }

        var near = Gyros.LooksAt(spot, Reach, 0.35f);
        Sign(near ? spot + Vector3.up * 0.15f : null);
        if (!near || now < _nextAsk || !GameInput.InputMapping.@default.Take.WasPressedThisFrame())
            return;
        _nextAsk = now + AskAgain;
        if (Host)
            TakenBy(Session.Myself, "host");
        else
            Session.Ask(AskTake, "");
    }

    public static void Reset()
    {
        Remove();
        Finds.Clear();
        (_spot, _have, _told, _nextLook, _nextAsk, _readFrom, _test) = (null, false, false, 0f, 0f, null, false);
    }

    /// <summary>On the host. Everybody gets one per world, however often they ask.</summary>
    private static void TakenBy(string who, string key)
    {
        if (key == null)
            return;
        var first = Finds.Take(key);
        CoreLog.Info($"ak: {(who == Session.Myself ? "the host" : who)} {(first ? "takes one" : "had one already")}, {Finds.Count} taken");
        Session.Tell(who, Answer, first ? "yes" : "no");
    }

    private static void Found(float x, float y, float z)
    {
        if (!Finds.Find(x, y, z))
            return;
        CoreLog.Info(FormattableString.Invariant($"ak: lies at {x:0.0} {y:0.0} {z:0.0}"));
        Share();
    }

    private static void Share()
    {
        if (Finds.Spot != null)
            Session.State.Set(SpotName, Finds.WriteSpot());
    }

    private static void Remove()
    {
        if (_lies != null)
            Object.Destroy(_lies);
        _lies = null;
        Sign(null);
    }

    private static void Sign(Vector3? at)
    {
        if (at is not { } place)
        {
            if (_sign != null && _sign.activeSelf)
                _sign.SetActive(false);
            return;
        }

        if (_sign == null)
        {
            _sign = new GameObject("ExpandedAkSign");
            _sign.SetActive(false);
            var link = _sign.AddComponent<LinkUiElement>();
            link._applyText = link._applyTexture = link._applyMaterial = false;
            link._maxDistance = 12f;
            link._worldSpaceOffset = Vector3.zero;
            link.SetId("screen.take", false);
        }

        _sign.transform.position = place;
        if (!_sign.activeSelf)
            _sign.SetActive(true);
    }

    private static void Look(Vector3 me)
    {
        if (Marks.Count == 0)
        {
            foreach (var name in Beside)
            {
                var id = ItemDatabaseManager.ItemIdByName(name);
                if (id > 0)
                    Marks.Add(id);
            }

            CoreLog.Info($"ak: looks for {string.Join(", ", Marks)} in the Residential bunker");
        }

        foreach (var found in UnityEngine.Physics.OverlapSphere(me, SeeFrom, 1 << LayerMask.NameToLayer("PickUp"), QueryTriggerInteraction.Collide))
        {
            var pickUp = found.GetComponentInParent<PickUp>();
            if (pickUp == null || !Marks.Contains(pickUp._itemId))
                continue;
            Tell(Next(pickUp.transform.position), $"next to item {pickUp._itemId}");
            return;
        }

        var emptied = _test || Marks.Any(m => LocalPlayer.Inventory.Owns(m));
        if (!emptied)
            return;
        if (!_told)
        {
            _told = true;
            SonsTools.ShowMessage("Somebody left a rifle at the entrance of the Residential bunker, on the side of the caves", 10f);
        }

        var way = Entrance - new Vector2(me.x, me.z);
        if (way.magnitude < SeeFrom)
            Tell(OnFloor(me + new Vector3(way.x, 0f, way.y).normalized * Math.Min(2f, way.magnitude), me.y) ?? me, "at the entrance, the bunker was emptied before");
    }

    private static void Tell(Vector3 at, string where)
    {
        CoreLog.Info(FormattableString.Invariant($"ak: a place {where}, at {at.x:0.0} {at.y:0.0} {at.z:0.0}"));
        if (Host)
            Found(at.x, at.y, at.z);
        else
            Session.Ask(AskSpot, FormattableString.Invariant($"{at.x:0.00} {at.y:0.00} {at.z:0.00}"));
    }

    /// <summary>On the same table or floor, as near as there is room for it.</summary>
    private static Vector3 Next(Vector3 to)
    {
        for (var i = 0; i < 24; i++)
        {
            var at = to + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * (0.8f + i / 8 * 0.4f);
            if (OnFloor(at, to.y) is { } place && Mathf.Abs(place.y - to.y) < 1.2f)
                return place;
        }

        return OnFloor(to, to.y) ?? to;
    }

    private static Vector3? OnFloor(Vector3 at, float height)
    {
        at.y = height + 0.5f;
        return UnityEngine.Physics.Raycast(at, Vector3.down, out var hit, 2.5f, UnityEngine.Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && hit.normal.y > 0.9f
            ? hit.point + Vector3.up * 0.005f
            : null;
    }

    public static string Test(string[] words)
    {
        switch (words.FirstOrDefault())
        {
            case "found":
                return _spot is { } at ? FormattableString.Invariant($"PASS it lies at {at.x:0.0} {at.y:0.0} {at.z:0.0}, shown {IsShown}, this player has one {_have}, {Finds.Count} taken") : $"FAIL no place yet, looks for {string.Join(", ", Marks)}";
            case "entrance":
                if (!UnityEngine.Physics.Raycast(new Vector3(Entrance.x, 700f, Entrance.y), Vector3.down, out var ground, 1000f, UnityEngine.Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    return "FAIL no ground";
                var there = ground.point + Vector3.up * 1.5f;
                LocalPlayer.Transform.position = there;
                return FormattableString.Invariant($"PASS at {there.x:0} {there.y:0} {there.z:0}");
            case "goto" when _spot is { } spot:
                LocalPlayer.Transform.position = spot + new Vector3(0.8f, 0.6f, 0f);
                return "PASS";
            case "take" when _spot != null:
                if (Host)
                    TakenBy(Session.Myself, "host");
                else
                    Session.Ask(AskTake, "");
                return "PASS asked for it";
            case "had":
                return $"{(_have ? "PASS" : "FAIL")} this player has {(_have ? "" : "not ")}had one";
            case "forget" when Host:
                Finds.Clear();
                Session.State.Remove(SpotName);
                (_have, _told, _spot, _test) = (false, false, null, true);
                return "PASS nobody has found it";
            default:
                return "FAIL core ak place found, entrance, goto, take, had, forget (host)";
        }
    }
}
