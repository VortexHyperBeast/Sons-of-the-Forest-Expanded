using System.Diagnostics;
using Sons.Gameplay;
using Sons.Gameplay.GPS;
using Sons.PlayerActions;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// A hint of a trader: the nearest place of the game's own map that this player has not found yet appears on it, as if the player had
/// found it. Only for the player who traded for it, because the game keeps these places for each player.
/// </summary>
internal static class HiddenPlaces
{
    private static readonly List<(string Name, Vector3 Place)> Places = new();
    private static PlayerPointsOfInterest _mine;
    private static bool _again;

    /// <summary>
    /// While the world loads: looking through all objects of the game takes about 0.1 s each time (measured: two looks made one deal 237 ms long).
    /// These places never move, so once is enough.
    /// </summary>
    public static void Prepare()
    {
        Places.Clear();
        foreach (var locator in Resources.FindObjectsOfTypeAll<GPSLocator>())
        {
            var name = locator._pointOfInterestName;
            // What is only a pattern for new ones is in no scene.
            if (!string.IsNullOrEmpty(name) && locator.gameObject.scene.IsValid())
                Places.Add((name, locator.transform.position));
        }
    }

    public static void Reset()
    {
        Places.Clear();
        _mine = null;
        _again = false;
    }

    private static (string Name, float Distance)? Nearest(PlayerPointsOfInterest known)
    {
        if (Find(known) is { } found)
            return found;
        if (_again)
            return null;
        // Perhaps a part of the island was loaded later. Only once in a world, because it is slow.
        _again = true;
        var before = Places.Count;
        Prepare();
        CoreLog.Info($"trading: no hidden place was left, looked again: {before} places before, {Places.Count} now");
        return Find(known);
    }

    private static (string Name, float Distance)? Find(PlayerPointsOfInterest known)
    {
        var me = LocalPlayer.Transform.position;
        (string Name, float Distance)? nearest = null;
        foreach (var (name, place) in Places)
        {
            var distance = Tactics.Distance(place.x, place.z, me.x, me.z);
            if (nearest is { } best && distance >= best.Distance)
                continue;
            if (known.IsADiscoverablePointOfInterest(name, out _) && !known.HasPointOfInterestBeenDiscovered(name, out _))
                nearest = (name, distance);
        }

        return nearest;
    }

    internal static PlayerPointsOfInterest Mine
    {
        get
        {
            if (_mine != null)
                return _mine;
            _mine = LocalPlayer.GameObject == null ? null : LocalPlayer.GameObject.GetComponentInChildren<PlayerPointsOfInterest>(true);
            return _mine != null ? _mine : _mine = UnityEngine.Object.FindObjectOfType<PlayerPointsOfInterest>();
        }
    }

    public static bool AnyLeft => Mine is { } mine && mine != null && Nearest(mine) != null;

    /// <returns>How far it is, null when there is none left.</returns>
    public static float? Reveal()
    {
        var clock = Stopwatch.StartNew();
        if (Mine is not { } mine || mine == null || Nearest(mine) is not { } place)
            return null;
        var looked = clock.Elapsed.TotalMilliseconds;
        if (!mine.TryDiscoverPointOfInterest(place.Name, out _))
            return null;
        CoreLog.Info(FormattableString.Invariant($"trading: the hidden place {place.Name} is on the map, looking for it took {looked:0.0} ms, the game's part {clock.Elapsed.TotalMilliseconds - looked:0.0} ms"));
        return place.Distance;
    }

    public static string Describe()
    {
        if (Mine is not { } mine || mine == null)
            return "the game keeps no places for this player";
        var all = mine._pointsOfInterest == null ? 0 : mine._pointsOfInterest.All.Count;
        return Nearest(mine) is { } place ? FormattableString.Invariant($"{all} places in the game, {Places.Count} on the island, the nearest hidden one is {place.Name}, {place.Distance:0} m away") : $"{all} places in the game, none is hidden any more";
    }
}
