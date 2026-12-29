using Sons.Gameplay;

namespace ExpandedCore;

/// <summary>
/// What a printer is doing. The game puts the thing onto the plate when a print begins, so its "HasCompletedPrintsOnTheBed" is true
/// the whole time, and stays true when the thing went away in another way than being taken from a finished print.
/// </summary>
internal static class PrinterPlate
{
    /// <summary>What still can be taken, finished or not.</summary>
    public static List<PickUp> Things(Resin3dPrinter printer)
    {
        var found = new List<PickUp>();
        if (!printer || printer._printedItemGameObjects == null)
            return found;
        foreach (var print in printer._printedItemGameObjects)
        {
            var pickup = print ? print.GetComponentInChildren<PickUp>() : null;
            if (pickup)
                found.Add(pickup);
        }

        return found;
    }

    /// <summary>The print is over and nobody has taken it yet.</summary>
    public static bool IsFinished(Resin3dPrinter printer) => printer && !printer.IsPrinting && Things(printer).Count > 0;

    /// <summary>Somebody still gets something from it.</summary>
    public static bool IsBusy(Resin3dPrinter printer) => printer && (printer.IsPrinting || Things(printer).Count > 0);
}
