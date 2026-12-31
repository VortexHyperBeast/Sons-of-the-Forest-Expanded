using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using ExpandedCore;
using Xunit;

public class ControlTests
{
    // Every key of the game's own bindings, whatever is open (tools/controls-lookup.py). F1 to F9: console, quick save and load, debug.
    private const string GameKeys = "a b c d e g i l m p q r s t v w x z space escape tab enter leftShift leftCtrl rightCtrl alt 0 1 2 3 4 5 6 7 8 9 f1 f2 f3 f5 f6 f7 f9";

    // Only one of them can mean something: the goggles leave the key to the GPS while it is in the hand.
    private static readonly string[] MayBeShared = { "goggle_key", "map_key" };

    private static List<(string Name, string Key)> Ours([CallerFilePath] string here = "")
    {
        var settings = File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "../../mods/ExpandedCore/Game/Settings.cs"));
        return Regex.Matches(settings, "CreateKeybindEntry\\(\"(\\w+)\", EInputKey\\.(\\w+)").Select(m => (m.Groups[1].Value, m.Groups[2].Value)).ToList();
    }

    [Fact]
    public void No_key_of_ours_is_used_by_the_game()
    {
        Assert.True(Ours().Count >= 10);
        Assert.Empty(Ours().Where(k => GameKeys.Split(' ').Contains(k.Key, StringComparer.OrdinalIgnoreCase)));
    }

    [Fact]
    public void No_key_means_two_things() =>
        Assert.Empty(Ours().Where(k => !MayBeShared.Contains(k.Name)).GroupBy(k => k.Key).Where(g => g.Count() > 1 || Ours().Any(o => MayBeShared.Contains(o.Name) && o.Key == g.Key)));

    [Fact]
    public void A_held_button_counts_once()
    {
        var hold = new PadHold();
        Assert.False(hold.Look(true, true, 10f));
        Assert.False(hold.Look(true, true, 10.3f));
        Assert.True(hold.Look(true, true, 10.4f));
        Assert.False(hold.Look(true, true, 12f));
        Assert.False(hold.Look(false, false, 12.1f));
        Assert.False(hold.Look(true, true, 13f));
        Assert.True(hold.Look(true, true, 13.5f));
    }

    [Fact]
    public void A_press_that_was_for_something_else_never_counts_later()
    {
        var hold = new PadHold();
        Assert.False(hold.Look(true, true, 1f));
        Assert.False(hold.Look(true, false, 1.2f)); // The other bumper too: the goggles.
        Assert.False(hold.Look(true, true, 3f));
        Assert.False(hold.Look(false, false, 3.1f));
        Assert.False(hold.Look(true, true, 4f));
        Assert.True(hold.Look(true, true, 4.4f));
    }

    [Fact]
    public void A_short_press_is_nothing()
    {
        var hold = new PadHold();
        Assert.False(hold.Look(true, true, 1f));
        Assert.False(hold.Look(false, false, 1.2f));
        Assert.False(hold.Look(true, true, 1.5f));
    }
}
