using Bolt;
using Sons.Multiplayer;
using SonsSdk;
using TheForest.Items.Inventory;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// Every player tells the host how they are, the host tells everybody. Each PC keeps the list of the others and shows it at the edge of the
/// screen (<see cref="TeamPanel"/>). Other features take names and places from here.
/// </summary>
internal sealed class Team : IFeature
{
    private const string TalkName = "team", SharedName = "team:", Pretended = "test";
    private const float LookEvery = 0.5f, FindEvery = 2f;

    /// <summary>One of the others.</summary>
    internal sealed class Friend
    {
        public string Who;
        public Mate Mate;
        public float ToldAt;
        public Transform Body;
        public float NextFind;

        /// <summary>The body shows it better than what was told seconds ago.</summary>
        public Vector3 Place => Body != null ? Body.position : new Vector3(Mate.X, Mate.Y, Mate.Z);
    }

    private static readonly Dictionary<string, Friend> Others = new();
    private static readonly Dictionary<string, RateLimit> Limits = new();
    private static Mate _told;
    private static float _toldAt;
    private static string _name;
    private float _nextLook;

    public string Name => "team";
    public float Rest => TeamPanel.Rows > 0 ? 0f : 0.1f;
    public string Doing { get; private set; } = "";

    /// <summary>The others, without this player.</summary>
    public static IReadOnlyCollection<Friend> Friends => Others.Values;

    /// <summary>This player's name, as the others see it.</summary>
    public static string MyName => _name ??= SaveRound.CleanName(Steamworks.SteamFriends.GetPersonaName());

    private static string MyNet => LocalPlayer.Entity is { } me && me != null && me.isAttached ? me.networkId.PackedValue.ToString("x") : "";

    public static void Init()
    {
        Session.OnRequest(TalkName, (who, text) =>
        {
            if (!Limits.TryGetValue(who, out var limit))
                Limits[who] = limit = new RateLimit(10f, 2f);
            if (limit.Allows(Time.realtimeSinceStartup) && Mate.Read(text) is { } mate)
                Session.State.Set(SharedName + who, mate.ToString());
        });
        Session.State.Changed += (name, value) =>
        {
            if (name.StartsWith(SharedName, StringComparison.Ordinal))
                Heard(name[SharedName.Length..], Mate.Read(value));
        };
        Session.State.Removed += name =>
        {
            if (name == null)
                Others.Clear();
            else if (name.StartsWith(SharedName, StringComparison.Ordinal))
                Others.Remove(name[SharedName.Length..]);
        };
    }

    public bool Prepare()
    {
        if (!Session.Ready || !PlayerView.MayPrepare || !MapArt.Ready())
            return false;
        if (Server.IsDedicated)
            return true;
        TeamPanel.Build();
        _ = MyName;
        _ = Mate.Read(Me()?.ToString());
        return true;
    }

    public void Reset()
    {
        Others.Clear();
        Limits.Clear();
        _told = null;
        TeamPanel.Hide();
        _nextLook = 0f;
    }

    public void Update(float now)
    {
        if (now >= _nextLook)
        {
            _nextLook = now + LookEvery;
            Doing = "tells how this player is";
            if (BoltNetwork.isRunning && Session.Ready && PlayerView.IsThere && !Server.IsDedicated)
                Tell(now);
            if (!BoltNetwork.isClient && Others.Count > 0)
                Forget();
        }

        Doing = "panel";
        TeamPanel.Update(now);
    }

    // ---- telling ----

    private static void Tell(float now)
    {
        if (Me() is not { Net: not "" } mate || !Mate.IsNews(_told, mate, now - _toldAt))
            return;
        if (!BoltNetwork.isClient)
            Session.State.Set(SharedName + Session.Myself, mate.ToString());
        else if (!Session.Ask(TalkName, mate.ToString()))
            return;
        (_told, _toldAt) = (mate, now);
    }

    private static Mate Me()
    {
        var vitals = LocalPlayer.Vitals;
        if (vitals == null)
            return null;
        var place = LocalPlayer.Transform.position;
        var down = IsDown;
        var state = down ? MateState.Down : LocalPlayer.IsInCaves ? MateState.Cave : LocalPlayer.CurrentView == PlayerInventory.PlayerViews.World ? MateState.Up : MateState.Busy;
        var most = vitals.GetMaxHealth();
        return new Mate(MyName, MyNet, down || most <= 0f ? 0 : Percent(vitals.GetHealth() / most), Percent(vitals.GetFullnessFactor()), Percent(vitals.GetHydrationFactor()), state,
            down ? KinderDeaths.SecondsLeft : 0, Mathf.RoundToInt(place.x), Mathf.RoundToInt(place.y), Mathf.RoundToInt(place.z));
    }

    internal static bool IsDown => LocalPlayer.GameObject != null && Virginia.IsDying(LocalPlayer.GameObject);

    private static int Percent(float part) => Mathf.Clamp(Mathf.RoundToInt(part * 100f), 0, 100);

    /// <summary>On the host: whoever left is not shown any more.</summary>
    private static void Forget()
    {
        var here = Session.Welcome.Select(w => w.Who).ToHashSet();
        foreach (var who in Others.Keys.Where(w => w != Session.Myself && w != Pretended && !here.Contains(w)).ToList())
        {
            Session.State.Remove(SharedName + who);
            Limits.Remove(who);
        }
    }

    // ---- hearing ----

    private static void Heard(string who, Mate mate)
    {
        // The host's list has this player in it too.
        if (mate == null || (who == Session.Myself && !BoltNetwork.isClient) || (mate.Net != "" && mate.Net == MyNet))
        {
            Others.Remove(who);
            return;
        }

        var isNew = !Others.TryGetValue(who, out var friend);
        if (isNew)
            Others[who] = friend = new Friend { Who = who };
        var wasDown = friend.Mate?.State == MateState.Down;
        if (friend.Mate?.Net != mate.Net)
            (friend.Body, friend.NextFind) = (null, 0f);
        (friend.Mate, friend.ToldAt) = (mate, Time.realtimeSinceStartup);
        if (mate.State == MateState.Down && !wasDown && Settings.TeamPanel.Value != nameof(PanelShown.Off) && PlayerView.IsThere && !Server.IsDedicated)
            SonsTools.ShowMessage($"{mate.Name} is down, {WordsTo(friend.Place)}", 6f);
    }

    public static string WordsTo(Vector3 place)
    {
        var me = LocalPlayer.Transform.position;
        return Bearing.Words(me.x, me.z, place.x, place.z);
    }

    /// <summary>Looks for the body of a player now and then, as long as there is none.</summary>
    internal static void FindBody(Friend friend, float now)
    {
        if (friend.Body != null || now < friend.NextFind || friend.Mate.Net == "")
            return;
        friend.NextFind = now + FindEvery;
        foreach (var entity in MultiplayerUtilities._playerEntities)
        {
            if (entity == null || !entity.isAttached || entity.networkId.PackedValue.ToString("x") != friend.Mate.Net)
                continue;
            friend.Body = entity.transform;
            return;
        }
    }

    // ---- tests ----

    public static string Test(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        switch (words.FirstOrDefault())
        {
            case "status":
                foreach (var friend in Others.Values)
                    CoreLog.Info($"team: {friend.Who}: {friend.Mate with { Name = "x" }}, body {(friend.Body != null ? "found" : "not found")}");
                return $"INFO this player {(_told == null ? "has told nothing" : $"told {_told with { Name = "x" }}")}, {Others.Count} other(s), panel {TeamPanel.Describe()}";
            case "others" when words.Length == 2 && int.TryParse(words[1], out var count):
                return $"{(Others.Count == count && (count == 0 || Others.Values.All(f => f.Mate != null)) ? "PASS" : "FAIL")} {Others.Count} other player(s), {Others.Values.Count(f => f.Body != null)} with a body";
            case "told":
                return $"{(_told != null && _told.Net != "" ? "PASS" : "FAIL")} {_told?.State} health {_told?.Health} food {_told?.Food} water {_told?.Water}";
            case "is" when words.Length == 2:
                return $"{(Others.Values.Any(f => f.Mate.State.ToString().Equals(words[1], StringComparison.OrdinalIgnoreCase)) ? "PASS" : "FAIL")} {string.Join(", ", Others.Values.Select(f => $"{f.Mate.State} {f.Mate.Health} %"))}";
            case "panel" when words.Length == 2 && int.TryParse(words[1], out var rows):
                return $"{(TeamPanel.Rows == rows ? "PASS" : "FAIL")} {TeamPanel.Describe()}";
            case "show" when words.Length == 2 && Enum.TryParse<PanelShown>(words[1], true, out var shown):
                Settings.TeamPanel.Value = shown.ToString();
                return $"PASS the panel: {shown}";
            case "pretend" when BoltNetwork.isRunning && !BoltNetwork.isClient:
                return Pretend(words.Skip(1).ToArray());
            default:
                return "FAIL core team status, told, others N, is down, panel ROWS, show Always/WhenNeeded/Off, pretend Up 80, pretend Down 0, pretend off";
        }
    }

    /// <summary>A friend who is not there, 120 m to the north-east.</summary>
    private static string Pretend(string[] words)
    {
        if (words.FirstOrDefault() == "off")
        {
            Session.State.Remove(SharedName + Pretended);
            return "PASS nobody pretended";
        }

        if (words.Length < 2 || !Enum.TryParse<MateState>(words[0], true, out var state) || !int.TryParse(words[1], out var health))
            return "FAIL core team pretend Down 0";
        var me = LocalPlayer.Transform.position;
        var low = words.Length > 2 ? 5 : 70;
        Session.State.Set(SharedName + Pretended, new Mate("Test friend", "", health, low, low, state, state == MateState.Down ? 90 : 0,
            Mathf.RoundToInt(me.x) + 85, Mathf.RoundToInt(me.y), Mathf.RoundToInt(me.z) + 85).ToString());
        return $"PASS a pretended friend: {state} {health}";
    }
}
