using Sons.Gameplay;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// The game removes the loose log, stick, rock, fish or bone furthest from the players once there are more of them
/// than its limit (<see cref="SpawnedObjectManager"/>, host only). This raises the limits to the host's choice,
/// and lets far items that hardly move rest, so that they cost no physics time.
/// </summary>
internal sealed class ItemLimits : IFeature
{
    private const float Every = 1f;
    private const int PerTurn = 100;
    private const float FarFrom = 40f;

    /// <summary>Off only for measuring what it is worth.</summary>
    internal static bool Rest = true;

    /// <summary>The game's own limit of each kind, 0 while not known.</summary>
    internal static readonly int[] GameLimits = new int[ItemLimitRules.Kinds.Length];

    private IntPtr _seen;
    private float _next;
    private int _list;
    private int _item;

    public string Name => "items";
    float IFeature.Rest => 0.1f;

    public void Update(float now)
    {
        if (now < _next)
            return;
        _next = now + Every;
        if (!Session.Ready || BoltNetwork.isClient)
            return;
        var manager = SpawnedObjectManager._instance;
        if (manager == null || manager._types == null)
            return;
        var lists = manager._types;
        // The game's own numbers are read once per manager, before anything of them is changed.
        if (manager.Pointer != _seen)
        {
            _seen = manager.Pointer;
            Array.Clear(GameLimits);
            for (var i = 0; i < lists.Count; i++)
            {
                var kind = (int)lists[i]._type;
                if (kind >= 0 && kind < GameLimits.Length)
                    GameLimits[kind] = lists[i]._maxSpawned;
            }

            CoreLog.Info($"items: the game's limits are {Describe()}");
        }

        for (var i = 0; i < lists.Count; i++)
        {
            var kind = (int)lists[i]._type;
            if (kind < 0 || kind >= GameLimits.Length)
                continue;
            var limit = ItemLimitRules.Limit(GameLimits[kind], Settings.ItemLimit(kind).Value);
            if (lists[i]._maxSpawned != limit)
                lists[i]._maxSpawned = limit;
        }

        if (Rest && lists.Count > 0 && LocalPlayer._instance != null)
            LetRest(lists);
    }

    /// <summary>A few items per turn, round and round.</summary>
    private void LetRest(Il2CppSystem.Collections.Generic.List<SpawnedObjectManager.SpawnedObjectList> lists)
    {
        var player = LocalPlayer.Transform.position;
        for (var n = 0; n < PerTurn; n++)
        {
            _list %= lists.Count;
            var items = lists[_list]._spawnedObjects;
            if (_item >= items.Count)
            {
                _item = 0;
                _list++;
                // Once round is enough, also when there is hardly anything.
                if (_list >= lists.Count)
                    return;
                continue;
            }

            var item = items[_item++];
            if (item == null || (item.position - player).sqrMagnitude < FarFrom * FarFrom)
                continue;
            var body = item.GetComponent<Rigidbody>();
            if (body != null && !body.isKinematic && !body.IsSleeping() && body.velocity.sqrMagnitude < 0.01f && body.angularVelocity.sqrMagnitude < 0.05f)
                body.Sleep();
        }
    }

    internal static string Describe() => string.Join(", ", ItemLimitRules.Kinds.Select((name, i) => $"{name} {GameLimits[i]}"));

    public void Reset()
    {
        _list = 0;
        _item = 0;
    }
}
