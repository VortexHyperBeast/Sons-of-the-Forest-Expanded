using Sons.Ai;
using Sons.Items.Core;
using Sons.Physics;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedTestConsole;

/// <summary>Gives the diving gear, and takes this player into deep water and back.</summary>
internal static class Diving
{
    private const float DeepEnough = 3f;
    private const float Farthest = 2500f;
    private static Vector3? _land;

    public static IEnumerable<Step> Run(string[] words)
    {
        switch (words.FirstOrDefault())
        {
            case "give":
                return Give();
            case "water":
                World.RequireWorld();
                _land ??= LocalPlayer.Transform.position;
                return World.GoTo(FindWater(LocalPlayer.Transform.position));
            case "land":
                var back = _land ?? throw new CommandFailed("dive water first");
                _land = null;
                return World.GoTo(back);
            default:
                throw new CommandFailed("dive give, dive water or dive land");
        }
    }

    private static IEnumerable<Step> Give()
    {
        foreach (var step in World.Give("444", 1))
            yield return step;
        var suit = 0;
        foreach (var item in ItemDatabaseManager.Items)
        {
            var name = item?.Name?.Replace(" ", "").ToLowerInvariant();
            if (name != null && (name.Contains("wetsuit") || name.Contains("divingsuit") || name.Contains("divesuit")))
                suit = item._id;
        }

        if (suit == 0)
            throw new CommandFailed("no item with a wet suit's name; \"list items suit\" shows what there is");
        foreach (var step in World.Give(suit.ToString(), 1))
            yield return step;
    }

    private static Vector3 FindWater(Vector3 from)
    {
        for (var ring = 20f; ring <= Farthest; ring += 20f)
        {
            for (var angle = 0; angle < 360; angle += 10)
            {
                var ground = Endnight.Environment.TerrainUtilities.GetTerrainPosition(from + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * ring);
                var depth = WaterUtilities.WorldPositionDepthInWater(ground, false);
                if (depth > DeepEnough)
                    return ground + Vector3.up * (depth - 1.5f);
            }
        }

        throw new CommandFailed($"no deep water within {Farthest:0} m");
    }
}
