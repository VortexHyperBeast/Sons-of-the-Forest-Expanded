using HarmonyLib;
using Sons.Cutscenes;
using Sons.Gameplay.GameSetup;
using Sons.Gui;
using Sons.Multiplayer;
using Sons.Save;
using SonsSdk;
using SotfExpanded.Shared;
using TheForest.Utils;

namespace ExpandedCore;

/// <summary>
/// When the host saves the world, every guest saves too, and everybody sees "3/3 saved" or who is missing. When a guest saves, the host's world
/// is saved into a slot of its own, never over one of the host's saves. The rules: <see cref="SaveRound"/>.
/// </summary>
internal sealed class SaveForAll : IFeature
{
    private const string TalkName = "save", SaidName = "save-said";
    private const string SaveFile = "SaveData.zip";
    private const float GoodMomentWithin = 60f, TryAgainAfter = 3f, WishAgainAfter = 30f, LookEvery = 0.5f;
    private const int MostTries = 3;
    private const string PretendedGuest = "pretended";

    /// <summary>File times are not exact.</summary>
    private static readonly TimeSpan Slack = TimeSpan.FromSeconds(3);

    /// <summary>On a guest: what the host has asked for.</summary>
    private sealed class Task
    {
        public int Number, Tries;
        public float Since, NextTry;
        public string Told;
    }

    private static readonly Dictionary<string, string> Names = new();
    private static SharedSlots _slots;
    private static SaveRound _round;
    private static float _roundBegan = -WishAgainAfter;
    private static int _number;

    /// <summary>The game has just written the world, or tried to. Handled in the next frame, outside of its work.</summary>
    private static bool? _worldSaved;
    private static bool? _mySave;
    private static bool _saving;
    private static bool _guestSaved;
    private static (string Who, float Until)? _wish;
    private static Task _task;
    private static int _doneNumber;
    private static bool _named;
    private static string _said = "";
    private static string _pretend = "";
    private static float _pretendAt;

    private float _nextLook;

    public string Name => "save for everyone";
    public float Rest => _worldSaved != null || _guestSaved ? 0f : 0.1f;
    public string Doing { get; private set; } = "";

    internal static void Init(string folder)
    {
        _slots = new SharedSlots(Path.Combine(folder, "shared-saves.txt"));
        Session.OnRequest(TalkName, OnHost);
        Session.OnAnswer(TalkName, FromHost);
        Session.OnAnswer(SaidName, Hear);
    }

    public void Reset()
    {
        Names.Clear();
        _round = null;
        _roundBegan = -WishAgainAfter;
        _worldSaved = _mySave = null;
        _guestSaved = _named = false;
        _wish = null;
        _task = null;
        _doneNumber = 0;
        _pretend = "";
        _nextLook = 0f;
    }

    public void Update(float now)
    {
        if (_worldSaved == null && !_guestSaved && now < _nextLook)
            return;
        _nextLook = now + LookEvery;
        if (!BoltNetwork.isRunning)
        {
            _worldSaved = null;
            return;
        }

        if (BoltNetwork.isClient)
            UpdateGuest(now);
        else
            UpdateHost(now);
    }

    /// <summary>Why this player should not be saved right now, null when nothing speaks against it. The words come after a name: "Anna (is down)".</summary>
    private static string Problem()
    {
        if (PlayerView.IsLoading)
            return "is still loading";
        if (CutsceneManager._instance != null && CutsceneManager.IsCutscenePlaying())
            return "is in a cutscene";
        if (Virginia.IsDying(LocalPlayer.GameObject) || LocalPlayer.Vitals == null || LocalPlayer.Vitals.GetHealth() <= 0f)
            return "is down";
        // What lies on the crafting mat is not in the bag and would not be saved.
        if (LocalPlayer.IsInInventory)
            return "has the inventory open";
        return !LocalPlayer.IsInWorld || LocalPlayer.IsInMidAction || StorageCraft.IsWaiting ? "is busy" : null;
    }

    // ---- host ----

    private void UpdateHost(float now)
    {
        if (_worldSaved is { } saved)
        {
            _worldSaved = null;
            Doing = "asks everybody to save";
            if (!saved)
            {
                CoreLog.Fail("save for everyone: the game did not write the world");
                Say("The world was NOT saved. Is the disk full?");
            }
            else if (Settings.SaveForEveryone.Value)
            {
                Begin(now);
            }
        }

        if (_wish is { } wish)
        {
            Doing = "saves for a guest";
            var problem = Problem();
            if (problem == null)
            {
                _wish = null;
                if (SaveWorld() is { } refused)
                    SayToAll($"The world was not saved: {refused}");
            }
            else if (now > wish.Until)
            {
                _wish = null;
                SayToAll($"The world was not saved: the host {problem}");
            }
        }

        if (_round == null)
            return;
        Doing = "waits for the others";
        var here = Session.Welcome.Select(w => w.Who).ToHashSet();
        foreach (var member in _round.Members.Where(m => m.Who != Session.Myself && m.Who != PretendedGuest && !here.Contains(m.Who)).ToList())
            _round.Left(member.Who, now);
        Pretend(now);
        foreach (var who in _round.Update(now))
        {
            CoreLog.Info($"save for everyone: {who} is asked again");
            Session.Tell(who, TalkName, SaveTalk.Go(_round.Number));
            _pretendAt = now + 1f;
        }

        if (_round.Done)
            Finish();
        else if (_round.TellWaiting(now))
            SayToAll(_round.Text());
    }

    private static void Begin(float now)
    {
        _round = new SaveRound(++_number, now);
        _roundBegan = now;
        _round.Add(Session.Myself, "host", now, SaveState.Saved);
        foreach (var (who, _) in Session.Welcome)
        {
            _round.Add(who, Names.GetValueOrDefault(who, "a player"), now);
            Session.Tell(who, TalkName, SaveTalk.Go(_round.Number));
        }

        if (_pretend != "")
            _round.Add(PretendedGuest, "Test", now);
        _pretendAt = now + 1f;
    }

    private static void Finish()
    {
        var text = _round.Text();
        if (_round.SavedCount == _round.Members.Count)
            CoreLog.Pass($"save for everyone: {_round.SavedCount} of {_round.Members.Count} saved");
        else
            CoreLog.Fail($"save for everyone: {_round.Describe()}");
        SayToAll(text);
        _round = null;
    }

    private static void OnHost(string who, string text)
    {
        var now = UnityEngine.Time.realtimeSinceStartup;
        if (SaveTalk.Named(text) is { } name)
        {
            Names[who] = name;
            return;
        }

        if (SaveTalk.Answered(text) is var (number, state, why))
        {
            if (_round == null || _round.Number != number || !_round.Hear(who, state, why, now))
                return;
            CoreLog.Info($"save for everyone: {who} {state} {why}");
            return;
        }

        if (text != SaveTalk.Wish || !Settings.SaveForEveryone.Value)
            return;
        CoreLog.Info($"save for everyone: {who} has saved and wants the world saved");
        if (!Settings.GuestSaves.Value)
            Session.Tell(who, SaidName, "Only you were saved. Ask the host to save the world.");
        else if (_round == null && _wish == null && now - _roundBegan >= WishAgainAfter)
            _wish = (who, now + GoodMomentWithin);
        else
            Session.Tell(who, SaidName, "Everybody was saved a moment ago.");
    }

    /// <summary>The world, into the slot for shared saves. The host's own saves stay as they are.</summary>
    /// <returns>Why it was not done, null when the game was told to save.</returns>
    private static string SaveWorld()
    {
        var type = GameSetupManager.GetSaveGameType();
        var world = GameSetupManager.GetGameId();
        if (type != SaveGameType.Multiplayer || string.IsNullOrWhiteSpace(world) || !Sons.Save.GameState.TryGetInstance(out var state) || state == null)
            return "this world cannot be saved";
        var slot = _slots.Of(world);
        if (slot > 0 && !IsOurs(type, slot, world))
            slot = 0;
        if (slot == 0)
        {
            SaveGameManager.TryGetSaveGameIds(type, out var all);
            if (all != null && all.Count >= SaveMenu.MaxNumberOfSaves)
                return "the host has no free save slot";
            slot = (int)SaveGameManager.GetNewRandomIndex(type);
            if (slot <= 0 || HasFiles(SaveGameManager.GetSaveFolderForId(type, slot)))
                return "no free save slot was found";
            _slots.Set(world, slot);
            CoreLog.Info("save for everyone: a new slot for the saves of guests");
        }
        else
        {
            Worlds.Backup(SaveGameManager.GetSaveFolderForId(type, slot), "saving for a guest");
        }

        var own = state.GetGameName();
        if (string.IsNullOrEmpty(own))
            own = state.GenerateSaveGameName();
        var name = SharedSlots.NameFor(own);
        try
        {
            state.SetGameName(name);
            SaveGameManager.Save(type, name, slot);
        }
        finally
        {
            state.SetGameName(own);
        }

        return null;
    }

    /// <summary>Only a slot that holds this very world is written over.</summary>
    private static bool IsOurs(SaveGameType type, int slot, string world)
    {
        if (!HasFiles(SaveGameManager.GetSaveFolderForId(type, slot)))
            return false;
        var data = SaveGameManager.GetData<GameStateData>(type, slot);
        return data != null && data.MatchesGameId(world) && data.GameName is { } name && name.EndsWith(SharedSlots.Mark);
    }

    private static bool HasFiles(string folder) => Directory.Exists(folder) && Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Any();

    private static void SayToAll(string text)
    {
        foreach (var (who, _) in Session.Welcome.ToList())
            Session.Tell(who, SaidName, text);
        Say(text);
    }

    // ---- guest ----

    private void UpdateGuest(float now)
    {
        if (!Session.Ready)
            return;
        if (!_named)
            _named = Session.Ask(TalkName, SaveTalk.Name(Steamworks.SteamFriends.GetPersonaName()));
        if (_guestSaved)
        {
            _guestSaved = false;
            if (_task == null)
                Session.Ask(TalkName, SaveTalk.Wish);
        }

        if (_task == null || now < _task.NextTry)
            return;
        Doing = "saves the player";
        var problem = Problem();
        if (problem != null)
        {
            if (now - _task.Since > GoodMomentWithin)
                Answer(SaveState.Failed, problem);
            else if (_task.Told != problem)
                Session.Ask(TalkName, SaveTalk.Answer(_task.Number, SaveState.Waiting, _task.Told = problem));
            return;
        }

        if (SaveMe())
        {
            Answer(SaveState.Saved, "");
            return;
        }

        _task.NextTry = now + TryAgainAfter;
        if (++_task.Tries >= MostTries)
            Answer(SaveState.Failed, "the save could not be written");
    }

    private static void Answer(SaveState state, string why)
    {
        Session.Ask(TalkName, SaveTalk.Answer(_task.Number, state, why));
        if (state == SaveState.Saved)
        {
            _doneNumber = _task.Number;
            CoreLog.Pass("save for everyone: this player is saved");
        }
        else
        {
            CoreLog.Fail($"save for everyone: this player is not saved, {why}");
        }

        _task = null;
    }

    private static bool SaveMe()
    {
        _mySave = null;
        _saving = true;
        try
        {
            CoopSaveUtils.SavePlayerData();
        }
        catch (Exception e)
        {
            CoreLog.Info($"save for everyone: {e.Message}");
            return false;
        }
        finally
        {
            _saving = false;
        }

        return _mySave == true;
    }

    private static void FromHost(string text)
    {
        if (!BoltNetwork.isClient || SaveTalk.Asked(text) is not { } number)
            return;
        if (number == _doneNumber)
            Session.Ask(TalkName, SaveTalk.Answer(number, SaveState.Saved, ""));
        else
            _task = new Task { Number = number, Since = UnityEngine.Time.realtimeSinceStartup };
    }

    private static void Hear(string text)
    {
        if (BoltNetwork.isClient)
            Say(text);
    }

    private static void Say(string text)
    {
        _said = text;
        SonsTools.ShowMessage(text, 6f);
    }

    // ---- the game's own saving ----

    [HarmonyPatch(typeof(SaveGameManager), nameof(SaveGameManager.Save), typeof(string), typeof(string), typeof(bool))]
    internal static class SavePatch
    {
        private static void Prefix(out DateTime __state) => __state = DateTime.UtcNow;

        private static void Postfix(string dir, bool savePlayerOnly, DateTime __state)
        {
            if (BlockedLoad.Active || !BoltNetwork.isRunning)
                return;
            var good = IsWritten(dir, __state);
            if (BoltNetwork.isClient)
                _mySave = good;
            else if (!savePlayerOnly)
                _worldSaved = good;
        }
    }

    /// <summary>The game writes what goes wrong only into its log, so the file has to show it.</summary>
    private static bool IsWritten(string dir, DateTime since)
    {
        try
        {
            var file = new FileInfo(Path.Combine(dir, SaveFile));
            return file.Exists && file.Length > 0 && file.LastWriteTimeUtc >= since - Slack;
        }
        catch (Exception e)
        {
            CoreLog.Fail($"save for everyone: {e.Message}");
            return false;
        }
    }

    /// <summary>A guest used a bed or a shelter to save. The game's own saving in between does not come this way.</summary>
    [HarmonyPatch(typeof(CoopSaveUtils), nameof(CoopSaveUtils.SavePlayerData))]
    internal static class GuestPatch
    {
        private static void Postfix()
        {
            if (!_saving && BoltNetwork.isClient)
                _guestSaved = true;
        }
    }

    // ---- tests ----

    private static void Pretend(float now)
    {
        if (_pretend == "" || now < _pretendAt)
            return;
        _pretendAt = float.MaxValue;
        _round.Hear(PretendedGuest, _pretend == "good" ? SaveState.Saved : SaveState.Failed, _pretend == "good" ? "" : "only a test", now);
    }

    public static string Test(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var rest = string.Join(' ', words.Skip(1));
        switch (words.FirstOrDefault())
        {
            case "status":
                return $"INFO last message \"{_said}\", {(_round == null ? "nothing is being saved" : _round.Describe())}, now: {Problem() ?? "a good moment"}";
            case "said":
                return $"{(rest != "" && _said.Contains(rest, StringComparison.OrdinalIgnoreCase) ? "PASS" : "FAIL")} last message \"{_said}\"";
            case "forget":
                _said = "";
                _roundBegan = -WishAgainAfter;
                return "PASS forgotten";
            case "guest" when BoltNetwork.isClient:
                CoopSaveUtils.SavePlayerData();
                return _mySave == true ? "PASS saved as at a bed" : "FAIL the save was not written";
        }

        if (!BoltNetwork.isRunning || BoltNetwork.isClient)
            return "FAIL only the host of a running game can do this";
        switch (words.FirstOrDefault())
        {
            case "pretend":
                _pretend = rest == "off" ? "" : rest;
                return $"PASS a pretended guest: {rest}";
            case "wish":
                // As if a guest had saved: always into the slot for shared saves.
                OnHost(PretendedGuest, SaveTalk.Wish);
                return _wish != null ? "PASS the world will be saved" : "FAIL not now";
            case "slot":
                var slot = _slots.Of(GameSetupManager.GetGameId());
                return $"{(slot > 0 && IsOurs(GameSetupManager.GetSaveGameType(), slot, GameSetupManager.GetGameId()) ? "PASS" : "FAIL")} {(slot > 0 ? "this world has a slot for shared saves" : "no slot for shared saves yet")}";
            default:
                return "FAIL core save status, said 1/1, forget, pretend good, pretend bad, pretend off, wish, slot, guest";
        }
    }
}
