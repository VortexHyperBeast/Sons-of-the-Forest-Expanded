using Sons.Wearable.Armour;
using TheForest.Utils;

namespace ExpandedTestConsole;

/// <summary>Puts armour on this player, as many pieces as fit, the strongest first.</summary>
internal static class Wear
{
    private const int MostPieces = 10;

    public static IEnumerable<Step> Best()
    {
        World.RequireWorld();
        var system = LocalPlayer.GameObject.GetComponentInChildren<PlayerArmourSystem>(true) ?? throw new CommandFailed("this player has no armour system");
        var pieces = new List<ArmourPiece>();
        foreach (var piece in system._armourPieces)
        {
            if (piece != null)
                pieces.Add(piece);
        }

        foreach (var piece in pieces.OrderByDescending(p => p.ArmourRating))
        {
            while (Worn(system).Count < MostPieces)
            {
                var before = Worn(system).Count;
                system.EquipToNextAvailableSlot(piece);
                yield return Step.Wait(0.2f);
                if (Worn(system).Count <= before)
                    break;
            }
        }

        var worn = Worn(system);
        if (worn.Count == 0)
            throw new CommandFailed($"none of {pieces.Count} kinds of armour could be put on");
        ConsoleLog.Info($"wears {worn.Count} pieces: {string.Join("+", worn)}");
    }

    private static List<int> Worn(PlayerArmourSystem system) => system.GetCurrentArmourIds()?.Where(id => id > 0).ToList() ?? new List<int>();
}
