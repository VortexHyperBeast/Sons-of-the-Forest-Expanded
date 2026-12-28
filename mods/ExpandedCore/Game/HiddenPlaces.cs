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
    /// <summary>Slow, a few milliseconds: only when a deal is made.</summary>
    private static (string Name, float Distance)? Nearest(PlayerPointsOfInterest known)
    {
        var me = LocalPlayer.Transform.position;
        (string Name, float Distance)? nearest = null;
        foreach (var locator in Resources.FindObjectsOfTypeAll<GPSLocator>())
        {
            var name = locator._pointOfInterestName;
            // What is only a pattern for new ones is in no scene.
            if (string.IsNullOrEmpty(name) || !locator.gameObject.scene.IsValid() || !known.IsADiscoverablePointOfInterest(name, out _) || known.HasPointOfInterestBeenDiscovered(name, out _))
                continue;
            var place = locator.transform.position;
            var distance = Tactics.Distance(place.x, place.z, me.x, me.z);
            if (nearest is not { } best || distance < best.Distance)
                nearest = (name, distance);
        }

        return nearest;
    }

    internal static PlayerPointsOfInterest Mine
    {
        get
        {
            var mine = LocalPlayer.GameObject == null ? null : LocalPlayer.GameObject.GetComponentInChildren<PlayerPointsOfInterest>(true);
            return mine != null ? mine : UnityEngine.Object.FindObjectOfType<PlayerPointsOfInterest>();
        }
    }

    public static bool AnyLeft => Mine is { } mine && mine != null && Nearest(mine) != null;

    /// <returns>How far it is, null when there is none left.</returns>
    public static float? Reveal()
    {
        if (Mine is not { } mine || mine == null || Nearest(mine) is not { } place || !mine.TryDiscoverPointOfInterest(place.Name, out _))
            return null;
        CoreLog.Info($"trading: the hidden place {place.Name} is on the map");
        return place.Distance;
    }

    public static string Describe()
    {
        if (Mine is not { } mine || mine == null)
            return "the game keeps no places for this player";
        var all = mine._pointsOfInterest == null ? 0 : mine._pointsOfInterest.All.Count;
        return Nearest(mine) is { } place ? FormattableString.Invariant($"{all} places in the game, the nearest hidden one is {place.Name}, {place.Distance:0} m away") : $"{all} places in the game, none is hidden any more";
    }
}
