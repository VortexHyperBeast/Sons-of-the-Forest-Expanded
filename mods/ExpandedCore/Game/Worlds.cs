using HarmonyLib;
using Sons.Gameplay.GameSetup;
using Sons.Gui;
using Sons.Save;
using SonsSdk;
using SotfExpanded.Shared;

namespace ExpandedCore;

/// <summary>Keeps the mod's data in the world, makes a copy of a world before it is loaded, and refuses worlds of a newer mod.</summary>
internal sealed class Worlds : ICustomSaveable<WorldData>
{
    private static Backups _backups;

    public string Name => "SotfExpanded";
    public bool IncludeInPlayerSave => true;

    /// <summary>The data of the world that is running. On a guest it is empty.</summary>
    public static WorldData Data { get; private set; } = new();

    /// <summary>The host's world is back, before <see cref="Data"/> is used by anybody else.</summary>
    public static event Action Loaded;

    /// <summary>The last moment to put something into <see cref="Data"/>. Only on the host.</summary>
    public static event Action Saving;

    public static void Init(string folder)
    {
        _backups = new Backups(Path.Combine(folder, "backups"));
        SonsSaveTools.Register(new Worlds());
    }

    public static void Reset() => Data = new WorldData();

    public WorldData Save()
    {
        // Guests save too, but only the host's data counts.
        if (BoltNetwork.isClient)
            return new WorldData { ModVersion = Session.Version };
        Tell(Saving);
        if (Data.WorldId == "")
            Data.WorldId = Guid.NewGuid().ToString("N");
        Carts.BeforeSaving();
        Data.SotfExpandedFormat = SaveFormat.Current;
        Data.ModVersion = Session.Version;
        Data.Saves++;
        Gyros.WriteDown();
        CoreLog.Info($"save: number {Data.Saves}, {Data.Parts.Count} part(s)");
        return Data;
    }

    public void Load(WorldData data)
    {
        if (data == null || BoltNetwork.isClient)
            return;
        data.Parts ??= new Dictionary<string, string>();
        Data = data;
        CoreLog.Pass($"save: mod data is back (save number {data.Saves}, {data.Parts.Count} part(s), written by {data.ModVersion})");
        TestCommands.Loaded();
        Tell(Loaded);
    }

    /// <summary>One that fails must not keep the others, or the world itself, from being saved.</summary>
    private static void Tell(Action listeners)
    {
        foreach (var listener in listeners?.GetInvocationList() ?? Array.Empty<Delegate>())
        {
            try
            {
                ((Action)listener)();
            }
            catch (Exception e)
            {
                CoreLog.Fail($"world data: {e}");
            }
        }
    }

    /// <summary>Null when the world may be loaded.</summary>
    private static string Refusal(string dir)
    {
        try
        {
            return SaveFormat.Read(dir) > SaveFormat.Current
                ? "This world was saved with a newer version of Sons of the Forest Expanded. Update the mod to play it."
                : null;
        }
        catch (Exception e)
        {
            // A damaged save is the game's business.
            CoreLog.Fail($"load: the version of the world could not be read: {e.Message}");
            return null;
        }
    }

    private static void Backup(string dir)
    {
        if (!Settings.Backups.Value)
            return;
        try
        {
            var copy = _backups.Make(dir, DateTime.UtcNow);
            if (copy != null)
                CoreLog.Pass($"backup: {Path.GetFileName(Path.GetDirectoryName(copy))}/{Path.GetFileName(copy)} made before loading");
        }
        catch (Exception e)
        {
            CoreLog.Fail($"backup: {e.Message}");
        }
    }

    [HarmonyPatch(typeof(SaveGameManager), nameof(SaveGameManager.Load), typeof(string), typeof(SaveGameType))]
    internal static class LoadPatch
    {
        private static bool Prefix(string dir, ref bool __result)
        {
            CoreMod.Freeze.Doing = "loading a world";
            if (BlockedLoad.Active)
                return true; // Another check already refused it.
            var refusal = Refusal(dir);
            if (refusal == null)
            {
                Backup(dir);
                return true;
            }

            CoreLog.Pass("load: a world of a newer version was refused");
            BlockedLoad.Block(refusal);
            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(SaveGameManager), nameof(SaveGameManager.Save), typeof(string), typeof(string), typeof(bool))]
    internal static class SavePatch
    {
        [HarmonyPriority(Priority.First)]
        private static bool Prefix()
        {
            if (!BlockedLoad.Active)
                return true;
            CoreLog.Pass("save: refused, because this empty world stands in for one that was not loaded");
            return false;
        }
    }

    /// <summary>Better to say it in the load menu than after loading.</summary>
    [HarmonyPatch(typeof(LoadMenu), nameof(LoadMenu.LoadSlotActivated))]
    internal static class MenuPatch
    {
        private static bool Prefix(int saveId)
        {
            var refusal = Refusal(SaveGameManager.GetSaveFolderForId(GameSetupManager.GetSaveGameType(), saveId));
            if (refusal == null)
                return true;
            CoreLog.Pass("load menu: a world of a newer version was refused");
            Box.Show("World not loaded", refusal);
            return false;
        }
    }
}
