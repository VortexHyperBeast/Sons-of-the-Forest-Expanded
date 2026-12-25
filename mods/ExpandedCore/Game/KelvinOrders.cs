using Sons.Ai.Vail;
using Sons.Gameplay;

namespace ExpandedCore;

/// <summary>Kelvin's orders are a component of their own. Also built into the test console.</summary>
internal static class KelvinOrders
{
    /// <summary>Not on the same object as the character. Null when there is none.</summary>
    public static Robby Of(VailActor actor)
    {
        var robby = actor.GetRobbyCallbacks()?.TryCast<Robby>();
        if (robby != null)
            return robby;
        robby = actor.GetComponentInChildren<Robby>(true);
        if (robby == null)
            robby = actor.GetComponentInParent<Robby>();
        if (robby != null)
            return robby;
        // Slow, but only once per body.
        foreach (var other in UnityEngine.Object.FindObjectsOfType<Robby>(true))
        {
            if (other != null && other._actor != null && other._actor.Pointer == actor.Pointer)
                return other;
        }

        return null;
    }
}
