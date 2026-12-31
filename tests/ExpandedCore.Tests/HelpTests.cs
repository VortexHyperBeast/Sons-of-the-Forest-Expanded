using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using ExpandedCore;
using Xunit;

public class HelpTests
{
    private static readonly string[] Computed = { "deaths_tools", "deaths_all", "items" };

    private static string Source(string file, [CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "../../mods/ExpandedCore/Game", file));

    private static (string, string) Buttons(Control control) =>
        (Controls.Text(control, false, _ => "<Keyboard>/h", (_, _) => null), Controls.Text(control, true, _ => null, (_, _) => null));

    private static List<HelpEntry> All => HelpBook.Shown(s => s is not "kelvin_can_die" and not "deaths_all", _ => true, null, false);

    [Fact]
    public void Every_setting_and_part_it_names_exists()
    {
        var settings = Regex.Matches(Source("Settings.cs"), "Create(Keybind)?Entry(<[^>]*>)?\\(\"(\\w+)\"").Select(m => m.Groups[3].Value).ToHashSet();
        var parts = Regex.Matches(Source("CoreMod.cs"), "Parts\\.Add\\(\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToHashSet();
        Assert.True(settings.Count > 50 && parts.Count > 30);
        foreach (var entry in HelpBook.All)
        {
            foreach (var setting in (entry.Host ?? Array.Empty<string>()).Concat(entry.Own ?? Array.Empty<string>()).Select(s => s.TrimStart('!')))
                Assert.True(Computed.Contains(setting) || settings.Contains(setting), $"{entry.Id}: no setting {setting}");
            Assert.True(entry.Part == null || parts.Contains(entry.Part), $"{entry.Id}: no part {entry.Part}");
            Assert.Contains(entry.Group, HelpBook.Groups);
        }

        foreach (var control in Controls.All.Where(c => c.Action == null))
            Assert.True(settings.Contains(control.Setting), $"{control.Id}: no setting {control.Setting}");
    }

    [Fact]
    public void Every_key_of_the_settings_is_on_the_list()
    {
        var keys = Regex.Matches(Source("Settings.cs"), "CreateKeybindEntry\\(\"(\\w+)\"").Select(m => m.Groups[1].Value);
        Assert.Empty(keys.Except(Controls.All.Select(c => c.Setting)));
    }

    [Fact]
    public void Every_feature_has_a_line()
    {
        var parts = Regex.Matches(Source("CoreMod.cs"), "Parts\\.Add\\(\"([^\"]+)\"").Select(m => m.Groups[1].Value);
        // For finding bugs, and a repair nobody has to know about.
        Assert.Equal(new[] { "character log", "hands" }, parts.Except(HelpBook.All.Select(e => e.Part)).OrderBy(p => p));
    }

    [Fact]
    public void Ids_are_unique_and_buttons_known()
    {
        Assert.Equal(HelpBook.All.Length, HelpBook.All.Select(e => e.Id).Distinct().Count());
        Assert.Equal(Controls.All.Length, Controls.All.Select(c => c.Id).Distinct().Count());
        foreach (var id in HelpBook.All.SelectMany(e => e.Buttons ?? Array.Empty<string>()))
            Assert.NotNull(Controls.Find(id));
        Assert.All(HelpBook.All, e => Assert.DoesNotContain(",", e.Id));
    }

    [Fact]
    public void What_is_off_is_left_out_with_its_button()
    {
        var rows = HelpBook.Rows(HelpBook.Shown(s => s != "goggles", p => p != "bears", null, false), Buttons);
        Assert.DoesNotContain(rows, r => r[1].Contains("oggles"));
        Assert.DoesNotContain(rows, r => r[1] == "Brown bears");
        Assert.Contains(rows, r => r[1] == "Trade");
    }

    [Fact]
    public void A_guest_sees_what_the_host_has_and_his_own_choices()
    {
        var off = HelpBook.OffHere(s => s != "bears", p => p != "carts");
        // The guest's own setting for bears does not matter, neither does the host's for the goggles.
        var shown = HelpBook.Shown(s => s is "goggles" or "bears", _ => true, off, true).Select(e => e.Id).ToList();
        Assert.DoesNotContain("bears", shown);
        Assert.DoesNotContain("carts", shown);
        Assert.Contains("trading", shown);
        Assert.Contains("goggles", shown);
        Assert.DoesNotContain("flashlight", shown);
    }

    [Fact]
    public void Only_one_way_of_dying_is_told()
    {
        Assert.Contains(All, e => e.Id == "deaths_tools");
        Assert.DoesNotContain(All, e => e.Id == "deaths_all");
        Assert.Contains(All, e => e.Id == "kelvin_down");
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData("Off", false)]
    [InlineData("AsInTheGame", false)]
    [InlineData("AsInGame", false)]
    [InlineData("Smart", true)]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(null, false)]
    public void Values_mean_on_or_off(object value, bool on) => Assert.Equal(on, HelpBook.IsOn(value));

    [Theory]
    [InlineData("<Keyboard>/h", "H")]
    [InlineData("<Keyboard>/f10", "F10")]
    [InlineData("<Keyboard>/backquote", "Backquote")]
    [InlineData("<Keyboard>/numpad5", "Num 5")]
    [InlineData("<Gamepad>/buttonSouth", "A")]
    [InlineData("<Mouse>/leftButton", "Left mouse")]
    [InlineData("", null)]
    public void Buttons_have_names(string path, string name) => Assert.Equal(name, Controls.NameOf(path));

    [Fact]
    public void The_key_that_is_set_is_shown()
    {
        var call = Controls.Find("call_allies");
        Assert.Equal("Z twice", Controls.Text(call, false, s => s == "call_key" ? "<Keyboard>/z" : null, null));
        Assert.Equal("Not set", Controls.Text(call, false, _ => null, null));
        Assert.Equal("Y", Controls.Text(Controls.Find("trade"), true, null, (action, pad) => action == "Use" && pad ? "Y" : null));
        Assert.Equal("E", Controls.Text(Controls.Find("trade"), false, null, (_, _) => null));
        Assert.Null(Controls.Text(Controls.Find("report"), true, null, null));
    }

    [Fact]
    public void Rows_have_all_their_texts()
    {
        var rows = HelpBook.Rows(All, Buttons);
        Assert.All(rows, r => Assert.Equal(r[0] switch { "group" => 2, "entry" => 3, _ => 4 }, r.Length));
        Assert.All(rows, r => Assert.All(r, Assert.NotNull));
        Assert.Equal(HelpBook.Groups, rows.Where(r => r[0] == "group").Select(r => r[1]));
    }
}
