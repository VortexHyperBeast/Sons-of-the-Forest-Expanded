using HarmonyLib;
using Sons.Gameplay.GameSetup;
using Sons.Gui;
using Sons.Save;
using SonsSdk;
using SotfExpanded.Shared;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedProof;

/// <summary>What the mod stores inside the test world.</summary>
public sealed class ProofSaveData
{
    public string Token = "";
    public int Count;
    public float X, Y, Z;
}

/// <summary>Keeps real saves untouched, and checks that the test world comes back as it was saved.</summary>
internal sealed class Saves : ICustomSaveable<ProofSaveData>
{
    private const string Protected = "This world is protected. With the test mod only worlds that were made with it can be opened.";
    private const float PositionTolerance = 10f;
    private const float PositionCheckDelay = 5f;

    private static SaveLock _lock;
    private static string _stateFile;
    private static string _currentDir;
    private static ProofSaveData _data = new();
    private static ProofSaveData _loaded;
    private static float _spawnTime;

    public string Name => "ExpandedProof";
    public bool IncludeInPlayerSave => true;

    public static void Init(string folder)
    {
        _lock = new SaveLock(Path.Combine(folder, "testworlds.txt"));
        _stateFile = Path.Combine(folder, "last-save.txt");
        SonsSaveTools.Register(new Saves());
    }

    /// <summary>Back in the main menu: the next world starts with nothing.</summary>
    public static void Reset()
    {
        _data = new ProofSaveData();
        _loaded = null;
        _currentDir = null;
        _spawnTime = 0;
    }

    // ---- data in the save ----

    public ProofSaveData Save()
    {
        if (_data.Token == "")
            _data.Token = Guid.NewGuid().ToString("N");
        _data.Count++;
        if (LocalPlayer.IsInWorld)
        {
            var position = LocalPlayer.Transform.position;
            (_data.X, _data.Y, _data.Z) = (position.x, position.y, position.z);
        }

        File.WriteAllText(_stateFile, $"{_currentDir}|{_data.Token}|{_data.Count}");
        return _data;
    }

    public void Load(ProofSaveData data)
    {
        if (data == null)
        {
            ProofLog.Fail("save: the world has no data of this mod");
            return;
        }

        _data = _loaded = data;
        var wanted = $"{_currentDir}|{data.Token}|{data.Count}";
        var noted = File.Exists(_stateFile) ? File.ReadAllText(_stateFile) : "";
        if (wanted == noted)
            ProofLog.Pass($"save: mod data came back (save number {data.Count})");
        else
            ProofLog.Fail($"save: mod data differs from the last save (loaded save number {data.Count})");
    }

    public static void Update()
    {
        if (_loaded == null || !LocalPlayer.IsInWorld)
            return;
        if (_spawnTime == 0)
            _spawnTime = Time.realtimeSinceStartup;
        if (Time.realtimeSinceStartup < _spawnTime + PositionCheckDelay)
            return;

        var distance = Vector3.Distance(LocalPlayer.Transform.position, new Vector3(_loaded.X, _loaded.Y, _loaded.Z));
        if (distance <= PositionTolerance)
            ProofLog.Pass($"save: the player is back at the saved place ({distance:0.0} m away)");
        else
            ProofLog.Fail($"save: the player is {distance:0} m from the saved place");
        _loaded = null;
    }

    /// <summary>Saves the running hosted world, for test scripts.</summary>
    public static void SaveNow()
    {
        if (!LocalPlayer.IsInWorld || !BoltNetwork.isServer)
        {
            ProofLog.Fail("command save: only the host in a running game can do this");
            return;
        }

        var id = (int)GameSetupManager.GetSelectedSaveId();
        if (id == 0)
        {
            id = (int)SaveGameManager.GetNewRandomIndex(SaveGameType.Multiplayer);
            GameSetupManager.SetSaveId((uint)id);
        }

        SaveGameManager.Save(SaveGameType.Multiplayer, "ExpandedProofTest", id);
    }

    // ---- lock ----

    private static bool Allowed(string what, string dir, Func<string, bool> rule)
    {
        var allowed = false;
        try
        {
            allowed = rule(dir);
        }
        catch (Exception e)
        {
            ProofLog.Fail($"lock: {what}: {e}");
        }

        if (allowed)
            return true;
        ProofLog.Info($"lock: {what} BLOCKED for {ShortName(dir)}, not a test world");
        SonsTools.ShowMessage("Expanded Proof: this save is protected", 8f);
        return false;
    }

    /// <summary>Kind of game and world number only: the full path holds the Windows and Steam account.</summary>
    private static string ShortName(string dir) =>
        string.Join("/", (dir ?? "?").Split('/', '\\').Where(p => p != "").TakeLast(2));

    [HarmonyPatch(typeof(SaveGameManager), nameof(SaveGameManager.Save), typeof(string), typeof(string), typeof(bool))]
    internal static class SavePatch
    {
        [HarmonyPriority(Priority.First)]
        private static bool Prefix(string dir, ref bool __state)
        {
            __state = Allowed("save", dir, d => !BlockedLoad.Active && _lock.MayWrite(d));
            if (__state)
                _currentDir = dir;
            return __state;
        }

        private static void Postfix(string dir, bool __state)
        {
            if (__state)
                ProofLog.Info($"save: {ShortName(dir)} written");
        }
    }

    [HarmonyPatch(typeof(SaveGameManager), nameof(SaveGameManager.Load), typeof(string), typeof(SaveGameType))]
    internal static class LoadPatch
    {
        [HarmonyPriority(Priority.First)]
        private static bool Prefix(string dir, ref bool __result)
        {
            if (Allowed("load", dir, _lock.MayTouch))
            {
                _currentDir = dir;
                ProofLog.Info($"save: loading {ShortName(dir)}");
                return true;
            }

            BlockedLoad.Block(Protected);
            __result = false;
            return false;
        }
    }

    /// <summary>Stops in the load menu already. The check while loading stays for every other way.</summary>
    [HarmonyPatch(typeof(LoadMenu), nameof(LoadMenu.LoadSlotActivated))]
    internal static class LoadMenuPatch
    {
        [HarmonyPriority(Priority.First)]
        private static bool Prefix(int saveId)
        {
            if (Allowed("load menu", SaveGameManager.GetSaveFolderForId(GameSetupManager.GetSaveGameType(), saveId), _lock.MayTouch))
                return true;
            SonsTools.ShowMessageBox("World not loaded", Protected);
            return false;
        }
    }

    [HarmonyPatch(typeof(SaveGameManager), nameof(SaveGameManager.Delete), typeof(SaveGameType), typeof(int))]
    internal static class DeletePatch
    {
        [HarmonyPriority(Priority.First)]
        private static bool Prefix(SaveGameType saveGameType, int saveId) =>
            Allowed("delete", SaveGameManager.GetSaveFolderForId(saveGameType, saveId), _lock.MayTouch);
    }

    [HarmonyPatch(typeof(SaveGameManager), nameof(SaveGameManager.ClearSaveGame), typeof(SaveGameType), typeof(int))]
    internal static class ClearPatch
    {
        [HarmonyPriority(Priority.First)]
        private static bool Prefix(SaveGameType saveGameType, int existingSaveId, ref bool __result)
        {
            if (Allowed("clear", SaveGameManager.GetSaveFolderForId(saveGameType, existingSaveId), _lock.MayTouch))
                return true;
            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(SaveGameManager), nameof(SaveGameManager.RestoreSaveBackup), typeof(SaveGameType), typeof(int), typeof(string))]
    internal static class RestorePatch
    {
        [HarmonyPriority(Priority.First)]
        private static bool Prefix(SaveGameType saveGameType, int saveId, ref bool __result)
        {
            if (Allowed("restore", SaveGameManager.GetSaveFolderForId(saveGameType, saveId), _lock.MayTouch))
                return true;
            __result = false;
            return false;
        }
    }
}
