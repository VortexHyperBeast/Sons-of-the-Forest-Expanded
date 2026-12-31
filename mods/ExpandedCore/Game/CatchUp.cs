using System.Globalization;
using Sons.Ai.Vail;
using Sons.Gameplay;
using Sons.Items.Core;
using Sons.Multiplayer;
using Sons.PlayerActions;
using SonsSdk;
using TheForest.Utils;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ExpandedCore;

/// <summary>
/// Nobody falls behind: places that one player finds are on everybody's map, and who joins a world for the first time after some days gets a small
/// kit, half of the host's strength, and may go to a friend with one key. Rules: <see cref="CatchUpRules"/>.
/// The game keeps found places for each player, so every PC writes them down for its own player.
/// </summary>
internal sealed class CatchUp : IFeature
{
    private const string PlacesName = "places", NewName = "newcomer", GivenPart = "catch-up", PlacesPart = "places", ServerPart = "places-server";
    private const float LookEvery = 0.5f, FirstLook = 12f, OfferLasts = 150f, FarFrom = 100f, HoldFor = 1.2f, HighUp = 8f, AskAgain = 30f;
    private const int AtOnce = 6;

    /// <summary>Weapons and tools one has to find: who has one of them has played here before.</summary>
    private static readonly int[] Finds = { 355, 356, 358, 361, 365, 367, 386, 394, 431, 444, 485, 522 };

    private static readonly Dictionary<string, RateLimit> Limits = new();
    private static readonly HashSet<string> Given = new();
    private static readonly HashSet<string> AllFound = new();
    private static readonly List<string> Names = new();
    private static bool[] _mine;
    private static string _shared, _asked, _kit;
    private static float _askedAt;
    private static int _next;
    private static bool _wholeRound, _placesLeft;
    private static float _offerLeft, _held;
    private static bool _checked;
    private static string _welcome = "";
    private float _nextLook, _since = -1f;

    public string Name => "catch up";
    public float Rest => Offer != null ? 0f : 0.1f;
    public string Doing { get; private set; } = "";

    /// <summary>One line at the bottom of the screen while a newcomer may still go to a friend, else null.</summary>
    public static string Offer { get; private set; }

    public static void Init()
    {
        Session.OnRequest(PlacesName, (who, text) =>
        {
            if (Allowed(who))
                Merge(text);
        });
        Session.OnRequest(NewName, (who, _) =>
        {
            if (Allowed(who))
                Welcome(who, Session.KeyOf(who), VailWorldSimulation.Instance().DaysPassed);
        });
        // The host gives it only once, so it waits until this player can take it.
        Session.OnAnswer(NewName, text => _kit = text);
        Session.State.Changed += (name, value) =>
        {
            if (name != PlacesName)
                return;
            _shared = value;
            _placesLeft = true;
        };
        Session.State.Removed += name =>
        {
            if (name is null or PlacesName)
                _shared = null;
        };
        Worlds.Loaded += () =>
        {
            if (Worlds.Data.Parts.TryGetValue(GivenPart, out var given))
                Given.UnionWith(given.Split(',', StringSplitOptions.RemoveEmptyEntries));
            if (Worlds.Data.Parts.TryGetValue(PlacesPart, out var places))
                AllFound.UnionWith(places.Split(',', StringSplitOptions.RemoveEmptyEntries));
        };
        Worlds.Saving += () =>
        {
            Worlds.Data.Parts[GivenPart] = string.Join(',', Given);
            Worlds.Data.Parts[PlacesPart] = string.Join(',', AllFound);
        };
    }

    private static bool Allowed(string who)
    {
        if (!Limits.TryGetValue(who, out var limit))
            Limits[who] = limit = new RateLimit(5f, 0.5f);
        return limit.Allows(Time.realtimeSinceStartup);
    }

    public bool Prepare()
    {
        if (!Session.Ready || !PlayerView.MayPrepare)
            return false;
        // Nobody has the game's list of places on a dedicated server: there only what the guests send is put together.
        if (Server.IsDedicated)
        {
            if (Worlds.Data.Parts.TryGetValue(ServerPart, out var before))
                MergeUnseen(before);
            return true;
        }

        if (HiddenPlaces.Mine is not { } mine || mine == null || mine._pointsOfInterest == null)
            throw new InvalidOperationException("the game's list of places was not found");
        Names.Clear();
        foreach (var place in mine._pointsOfInterest.All)
        {
            if (place != null && place.IsDiscoverable && !string.IsNullOrEmpty(place.LinkName) && !Names.Contains(place.LinkName))
                Names.Add(place.LinkName);
        }

        // The same order on every PC, whatever the game does.
        Names.Sort(StringComparer.Ordinal);
        _mine = new bool[Names.Count];
        return true;
    }

    public void Reset()
    {
        Limits.Clear();
        Given.Clear();
        AllFound.Clear();
        Names.Clear();
        _mine = null;
        _shared = _asked = _kit = null;
        _askedAt = 0f;
        _next = 0;
        _wholeRound = _placesLeft = _checked = false;
        _offerLeft = _held = _nextLook = 0f;
        _welcome = "";
        _since = -1f;
        Offer = null;
    }

    public void Update(float now)
    {
        if (!LocalPlayer.IsInWorld || _mine == null)
            return;
        if (Offer != null)
            HeldPad();
        if (now < _nextLook)
            return;
        _nextLook = now + LookEvery;
        if (_since < 0f)
            _since = now;
        if (_kit != null)
        {
            Doing = "the kit for a newcomer";
            var text = _kit;
            _kit = null;
            Receive(text);
        }

        if (!_checked && now - _since > FirstLook && InPlay)
        {
            Doing = "looks whether this player is new";
            _checked = true;
            if (BoltNetwork.isClient && IsNew())
                Session.Ask(NewName, "");
        }

        Doing = "looks for a friend to go to";
        LookForFriend();
        if (!Settings.SharePlacesOn || !BoltNetwork.isRunning || Names.Count == 0)
            return;
        Doing = "found places";
        LookAtPlaces();
        if (_wholeRound)
            SharePlaces();
    }

    /// <summary>Walking about, not in a menu, a cutscene or the chat.</summary>
    private static bool InPlay => Sons.Input.InputSystem.InputMapping.@default.enabled && !Team.IsDown && !MapScreen.IsOpen;

    // ---- found places ----

    private static bool HasFound(string name) => PlayerPointsOfInterest.GetPointOfInterestState(name);

    /// <summary>A few at a time. What was found stays found.</summary>
    private static void LookAtPlaces()
    {
        for (var i = 0; i < AtOnce; i++)
        {
            _mine[_next] = _mine[_next] || HasFound(Names[_next]);
            if (++_next < Names.Count)
                continue;
            _next = 0;
            _wholeRound = true;
        }
    }

    private static void SharePlaces()
    {
        if (!BoltNetwork.isClient && _shared == null && AllFound.Count > 0)
            Merge(CatchUpRules.Pack(Names.Select(AllFound.Contains).ToList()));
        var shared = CatchUpRules.Unpack(_shared, Names.Count) ?? new bool[Names.Count];
        if (_placesLeft)
            _placesLeft = !WriteDown(shared);

        if (!_mine.Where((found, i) => found && !shared[i]).Any())
            return;
        var text = CatchUpRules.Pack(_mine);
        // The host may not have been ready for it.
        if (text == _asked && Time.realtimeSinceStartup - _askedAt < AskAgain)
            return;
        if (!BoltNetwork.isClient)
            Merge(text);
        else if (!Session.Ask(PlacesName, text))
            return;
        (_asked, _askedAt) = (text, Time.realtimeSinceStartup);
    }

    /// <summary>What others found, for this player.</summary>
    /// <returns>False when the game is not ready for it yet.</returns>
    private static bool WriteDown(IReadOnlyList<bool> shared)
    {
        var state = LocalPlayer.GameObject.GetComponentInChildren<Sons.Player.PlayerState>();
        if (state == null)
            return false;
        var fresh = new List<string>();
        for (var i = 0; i < Names.Count; i++)
        {
            if (!shared[i] || _mine[i])
                continue;
            _mine[i] = true;
            if (HasFound(Names[i]))
                continue;
            state.Set(PlayerPointsOfInterest.GetPlayerStateKey(Names[i]), true);
            fresh.Add(Names[i]);
        }

        if (fresh.Count == 0 || HiddenPlaces.Mine is not { } mine || mine == null)
            return true;
        // As after loading: the map shows them, without the game's sound for each one.
        mine.UpdateAllDiscoveredPointsOfInterest();
        CoreLog.Info($"catch up: {fresh.Count} place(s) that others found are on the map: {string.Join(", ", fresh.Take(40))}");
        SonsTools.ShowMessage(fresh.Count == 1 ? "A friend found a place. It is on your map." : $"{fresh.Count} places your friends found are on your map.", 5f);
        return true;
    }

    /// <summary>On the host: found by one is found by all.</summary>
    private static bool Merge(string text)
    {
        if (Server.IsDedicated)
            return MergeUnseen(text);
        if (!Settings.SharePlacesOn || Names.Count == 0 || CatchUpRules.Unpack(text, Names.Count) is not { } found)
            return false;
        for (var i = 0; i < Names.Count; i++)
        {
            if (found[i])
                AllFound.Add(Names[i]);
        }

        var all = CatchUpRules.Pack(Names.Select(AllFound.Contains).ToList());
        if (all != _shared)
            Session.State.Set(PlacesName, all);
        return true;
    }

    /// <summary>On a dedicated server: the texts of the guests, without knowing what the places are called.</summary>
    private static bool MergeUnseen(string text)
    {
        var known = _shared ?? Worlds.Data.Parts.GetValueOrDefault(ServerPart);
        if (!Settings.SharePlacesOn || CatchUpRules.Join(known, text) is not { } all)
            return false;
        Worlds.Data.Parts[ServerPart] = all;
        if (all != _shared)
            Session.State.Set(PlacesName, all);
        return true;
    }

    // ---- newcomers ----

    private static bool IsNew() => CatchUpRules.IsNew(LocalPlayer.Vitals.CurrentStrengthLevel, Finds.Count(id => LocalPlayer.Inventory.AmountOf(id) > 0));

    /// <summary>On the host. Once for each player in each world.</summary>
    private static bool Welcome(string who, string key, int day)
    {
        if (!Settings.CatchUp.Value || key == null || day < CatchUpRules.FromDay || (!Server.IsDedicated && LocalPlayer.Vitals == null) || !Given.Add(key))
            return false;
        CoreLog.Info($"catch up: {who} is new on day {day}");
        // A server has no strength to give half of.
        var strength = Server.IsDedicated ? 0 : LocalPlayer.Vitals.CurrentStrengthLevel;
        return Session.Tell(who, NewName, string.Create(CultureInfo.InvariantCulture, $"{day};{strength}"));
    }

    private static void Receive(string text)
    {
        var parts = (text ?? "").Split(';');
        if (parts.Length != 2 || !int.TryParse(parts[0], out var day) || !int.TryParse(parts[1], out var host))
            return;
        var kit = 0;
        foreach (var (item, count) in CatchUpRules.Kit(day))
        {
            var fits = Math.Min(count, LocalPlayer.Inventory.GetMaxAmountOf(item) - LocalPlayer.Inventory.AmountOf(item));
            if (ItemDatabaseManager.ItemById(item) == null || fits <= 0)
                continue;
            LocalPlayer.Inventory.AddItem(item, fits, true, false, null);
            kit += fits;
        }

        var own = LocalPlayer.Vitals.CurrentStrengthLevel;
        var strength = CatchUpRules.Strength(own, host);
        if (strength > own)
            LocalPlayer.Vitals.SetStrengthLevel(strength.ToString(CultureInfo.InvariantCulture));
        _offerLeft = OfferLasts;
        _welcome = $"{kit} things, strength {own} to {strength}";
        CoreLog.Info($"catch up: day {day}: {_welcome}");
        SonsTools.ShowMessage($"Welcome! The others are on day {day}. You got a small kit{(strength > own ? $" and strength {strength}" : "")}.", 10f);
    }

    // ---- to a friend ----

    private static void LookForFriend()
    {
        if (_offerLeft <= 0f)
        {
            Offer = null;
            return;
        }

        // The time of a cutscene does not count.
        if (!InPlay)
            return;
        _offerLeft -= LookEvery;
        Offer = FriendToGoTo() is { } friend ? $"{Pings.KeyName()}{(Gamepad.current == null ? "" : " or hold the right stick")}: go to {friend.Mate.Name}" : null;
        if (Offer == null)
            _held = 0f;
    }

    /// <summary>The host first, he is most likely at the base. Nobody in a cave: the way out may be closed to a newcomer.</summary>
    private static Team.Friend FriendToGoTo()
    {
        var me = LocalPlayer.Transform.position;
        return Team.Friends.Where(f => f.Mate != null && f.Mate.State is MateState.Up or MateState.Busy && Tactics.Distance(f.Place.x, f.Place.z, me.x, me.z) > FarFrom)
            .OrderBy(f => f.Who == Session.Myself ? 0 : 1).FirstOrDefault();
    }

    private static void HeldPad()
    {
        _held = Gamepad.current is { } pad && pad.rightStickButton.isPressed ? _held + Time.unscaledDeltaTime : 0f;
        if (_held < HoldFor)
            return;
        _held = 0f;
        TakeKey();
    }

    /// <summary>The key for pings was pressed. While there is an offer it means yes.</summary>
    public static bool TakeKey()
    {
        if (Offer == null || !InPlay || FriendToGoTo() is not { } friend)
            return false;
        var place = friend.Place;
        var ground = Endnight.Environment.TerrainUtilities.GetTerrainHeight(place);
        // Never under the ground, and not into the air when the friend is flying.
        if (place.y < ground || place.y > ground + HighUp)
            place.y = ground;
        _offerLeft = 0f;
        Offer = null;
        PlayerTeleportUtil.GotoPosition(place + new Vector3(1.5f, 0.6f, 1.5f));
        CoreLog.Info("catch up: went to a friend");
        return true;
    }

    // ---- tests ----

    private const string Pretended = "test";

    public static string Test(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        switch (words.FirstOrDefault())
        {
            case "status":
                return $"INFO {Names.Count} places, {_mine?.Count(f => f) ?? 0} found here, {AllFound.Count} by everybody, shared \"{_shared}\", {Given.Count} welcomed, {(_welcome == "" ? "not welcomed" : _welcome)}, offer {(Offer == null ? "none" : "shown")}, new here {IsNew()}";
            case "places" when words.Length == 2 && int.TryParse(words[1], out var least):
                var known = _mine?.Count(f => f) ?? 0;
                return $"{(Names.Count > 0 && known >= least && known == Names.Count(HasFound) ? "PASS" : "FAIL")} {known} of {Names.Count} places found";
            // As if a friend had found the first place that is still hidden.
            case "found" when !BoltNetwork.isClient && _wholeRound:
                var hidden = Array.IndexOf(_mine, false);
                if (hidden < 0)
                    return "FAIL no hidden place left";
                var theirs = new bool[Names.Count];
                theirs[hidden] = true;
                _test = Names[hidden];
                return $"{(Merge(CatchUpRules.Pack(theirs)) ? "PASS" : "FAIL")} a friend found {_test}";
            case "onmap":
                return $"{(_test != null && HasFound(_test) ? "PASS" : "FAIL")} {_test ?? "nothing"}";
            case "garbage":
                return $"{(Merge("zz") || Merge(null) || Merge(new string('f', 500)) ? "FAIL" : "PASS")} refused";
            case "pretend" when words.Length == 2 && int.TryParse(words[1], out var day) && !BoltNetwork.isClient:
                // This PC as the newcomer: the real rules, only without another player.
                Given.Remove(Pretended);
                _welcome = "";
                return Welcome(Session.Myself, Pretended, day) && _welcome != "" ? $"PASS {_welcome}" : $"FAIL not welcomed on day {day}, from day {CatchUpRules.FromDay} on";
            case "again" when !BoltNetwork.isClient:
                return $"{(Given.Contains(Pretended) && !Welcome(Session.Myself, Pretended, 10) ? "PASS" : "FAIL")} only once";
            case "welcomed":
                return $"{(_welcome != "" ? "PASS" : "FAIL")} {(_welcome == "" ? "not welcomed" : _welcome)}";
            case "offer" when words.Length == 2 && words[1] is "yes" or "no":
                return $"{(Offer != null == (words[1] == "yes") ? "PASS" : "FAIL")} offer {(Offer == null ? "none" : "shown")}";
            case "go":
                var before = LocalPlayer.Transform.position;
                _test = null;
                _from = before;
                return TakeKey() ? "PASS on the way" : "FAIL there is no offer";
            case "moved":
                var far = Vector3.Distance(_from, LocalPlayer.Transform.position);
                return FormattableString.Invariant($"{(far > FarFrom ? "PASS" : "FAIL")} {far:0} m from the old place");
            default:
                return "FAIL core catchup status, places N, found, onmap, garbage, pretend DAY, again, welcomed, offer yes/no, go, moved";
        }
    }

    private static string _test;
    private static Vector3 _from;
}
