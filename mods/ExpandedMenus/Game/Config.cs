using UnityEngine;
using RedLoader;
using RedLoader.Preferences;

namespace ExpandedMenus;

/// <summary>The settings page of the mod (main menu > MODS). Everything counts for this player alone.</summary>
public static class Config
{
    public static ConfigEntry<string> Character;
    public static ConfigEntry<bool> StormEntry, LightningEntry, MenusEntry, PauseBarEntry;
    public static ConfigEntry<float> SoundEntry;
    private static ConfigCategory _category;

    public static bool Menus => MenusEntry.Value;
    public static bool PauseBar => PauseBarEntry.Value;
    public static bool Storm => StormEntry.Value;

    internal static void Init()
    {
        _category = ConfigSystem.CreateFileCategory("ExpandedMenus", "Expanded Menus", "ExpandedMenus.cfg");
        Character = _category.CreateEntry("character", Looks.Any, "Character",
            "Who you are in every world, also for the other players. It counts from the next world you start or join, never in the middle of a game. As in the game: the game chooses.");
        Character.SetOptions(Looks.All);
        StormEntry = _category.CreateEntry("storm", true, "Helicopter in the storm",
            "A helicopter over a stormy sea behind the main menu. Off: the background of the game.");
        LightningEntry = _category.CreateEntry("lightning", true, "Lightning", "Flashes of lightning in the storm. Off: no flashing light at all.");
        SoundEntry = _category.CreateEntry("helicopter_sound", 40f, "Helicopter sound", "How loud the helicopter of the main menu is, in percent. 0: silent.");
        SoundEntry.SetRange(0, 100);
        MenusEntry = _category.CreateEntry("modern_menus", true, "Modern menus",
            "The clean look of the main menu, its pages, the loading screen and the message boxes. Counts after the next start of the game.");
        PauseBarEntry = _category.CreateEntry("pause_bar", true, "Pause bar",
            "The pause menu as a bar along the top, with the day and the time. Counts after the next start of the game.");
    }

    public static void ChooseCharacter(string name)
    {
        Character.Value = Looks.Clean(name);
        try
        {
            _category.SaveToFile(false);
        }
        catch (Exception e)
        {
            Core.Err(e);
        }
    }
}
