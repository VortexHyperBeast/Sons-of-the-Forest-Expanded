using TheForest.Utils;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace ExpandedTestConsole;

/// <summary>Pictures of a player from outside: a second camera next to them draws over the game's own view for a moment. The player does not move.</summary>
internal static class SideView
{
    private const float Far = 2.8f;
    private const float Settle = 1f; // Seconds. The light of a new camera needs some frames.
    private static readonly float[] Turns = { 0f, 20f, -20f, 40f, -40f };

    /// <param name="name">Name of the picture.</param>
    /// <param name="side">front, right, back or left of the player.</param>
    /// <param name="partner">The other player instead of this one.</param>
    public static IEnumerable<Step> Picture(string name, string side, bool partner)
    {
        World.RequireWorld();
        var body = partner ? World.Partner() : LocalPlayer.Transform;
        var angle = side switch
        {
            "front" => 20f,
            "right" => 80f,
            "back" => 150f,
            "left" => 280f,
            _ => throw new CommandFailed("picture NAME from front, right, back or left, and partner behind it for the other player"),
        };
        var ahead = Vector3.ProjectOnPlane(body.forward, Vector3.up).normalized;
        var middle = body.position + Vector3.up * 1.4f;
        var turn = Turns.Cast<float?>().FirstOrDefault(t => Free(middle, Way(ahead, angle + t.Value)));
        if (turn == null)
            ConsoleLog.Info("something stands in the way on this side, the picture may show it");
        var main = LocalPlayer.MainCam;
        var place = new GameObject("ExpandedSideView");
        try
        {
            var camera = place.AddComponent<Camera>();
            camera.CopyFrom(main);
            var from = main.GetComponent<HDAdditionalCameraData>();
            if (from != null)
                from.CopyTo(place.AddComponent<HDAdditionalCameraData>());
            camera.depth = main.depth + 10f;
            camera.fieldOfView = 50f;
            camera.nearClipPlane = 0.05f;
            void Look()
            {
                if (body == null)
                    throw new CommandFailed("the player is gone");
                var at = body.position + Vector3.up * 1.4f;
                place.transform.position = at + Way(ahead, angle + (turn ?? 0f)) * Far + Vector3.up * 0.5f;
                place.transform.LookAt(at);
            }

            Look();
            yield return Step.WaitUpTo(Settle, () =>
            {
                Look();
                return false;
            });
            foreach (var step in Goggles.Picture(name, Look))
                yield return step;
        }
        finally
        {
            UnityEngine.Object.Destroy(place);
        }
    }

    private static Vector3 Way(Vector3 ahead, float angle) => Quaternion.AngleAxis(angle, Vector3.up) * ahead;

    /// <summary>From a step away from the body, so that the player's own colliders do not count.</summary>
    private static bool Free(Vector3 middle, Vector3 way) => !Physics.Linecast(middle + way * 0.9f, middle + way * Far + Vector3.up * 0.5f);
}
