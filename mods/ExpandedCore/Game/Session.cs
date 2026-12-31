using System.Security.Cryptography;
using System.Text;
using SotfExpanded.Shared;
using Bolt;
using Sons.Gui;
using Sons.Multiplayer;
using SonsSdk;
using SonsSdk.Networking;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// Everybody in a multiplayer game needs the same version of the mod. The guest says hello as soon as it is connected,
/// the host welcomes it and sends the shared state, or refuses it. Also the host's list of allowed players.
/// </summary>
internal sealed class Session : IFeature
{
    private const float SweepEvery = 0.5f;
    private const float ListEvery = 5f; // Asking the disk for the time of a file takes about half a millisecond.
    private const float SettingsEvery = 1f;
    private const float WarnWithoutMod = 120f;
    private const float KickWithoutMod = 150f;
    private const float KickAfterRefusal = 8f;
    private const float HostSilent = 60f;
    private const float GameBoxWithin = 8f;
    private const float ShowRefusalAfter = 0.5f;
    private const int LongestRequest = 2000;
    private const float WaitForHello = 3f; // Without it the host cannot tell a guest why it is refused.

    private static class Topic
    {
        public const byte Hello = 1;
        public const byte Refused = 2;
        public const byte Welcome = 3;
        public const byte State = 4;
        public const byte Request = 5;
        public const byte Dropped = 6;
        public const byte Answer = 7;
    }

    private sealed class Guest
    {
        public BoltConnection Connection;
        public ulong SteamId;
        public Link Link;
        public float Since;
        public bool Accepted;
        public bool Kicked;
        public bool Warned;
        public float KickAt;
        public string Name => Redact.Id(SteamId);
    }

    private static readonly Wire Wire = new();
    private static readonly Dictionary<uint, Guest> Guests = new();
    private static Allowlist _allowlist;
    private static float _nextSweep;
    private static float _nextList;
    private static float _nextSettings;
    private static bool _wasOnlyAllowed;

    private static Link _toHost;
    private static float _helloAt;
    private static bool _welcome;
    private static bool _warnedSilent;
    private static string _refusal;
    private static float _showRefusalAt;

    /// <summary>What guests may ask the host for, by name. It gets a name for the guest, good for this visit, and the text.</summary>
    private static readonly Dictionary<string, Action<string, string>> Requests = new();

    /// <summary>What the host may tell one player, by name.</summary>
    private static readonly Dictionary<string, Action<string>> Answers = new();

    /// <summary>The name of the host, or of somebody alone, in <see cref="Tell(string,string,string)"/>.</summary>
    public const string Myself = "host";

    public string Name => "connection";

    public static SharedState State { get; } = new();

    /// <summary>What this PC says it has. Only tests change it.</summary>
    public static string Version { get; set; }

    /// <summary>True when the mod's features may work: alone, as the host, or as a guest the host has welcomed.</summary>
    public static bool Ready => !BoltNetwork.isClient || _welcome;

    public static void Init(string folder, string version)
    {
        Version = version;
        _allowlist = new Allowlist(Path.Combine(folder, "allow.txt"));
        State.Published += (name, value) =>
        {
            foreach (var guest in Guests.Values.Where(g => g.Accepted && !g.Kicked))
                guest.Link.Send(Topic.State, SharedState.Pack(name, value));
        };
        State.Dropped += name =>
        {
            foreach (var guest in Guests.Values.Where(g => g.Accepted && !g.Kicked))
                guest.Link.Send(Topic.Dropped, SharedState.Pack(name));
        };
        Packets.Register(Wire);
    }

    /// <summary>Called on the host for every request of a guest. Do not trust the text.</summary>
    public static void OnRequest(string name, Action<string, string> answer) => Requests[name] = answer;

    /// <summary>On a guest: asks the host for something. False if there is no host that would listen.</summary>
    public static bool Ask(string name, string text)
    {
        if (!BoltNetwork.isClient || !_welcome || _toHost == null)
            return false;
        _toHost.Send(Topic.Request, SharedState.Pack(name, text));
        return true;
    }

    /// <summary>Called on a player's PC when the host tells only this player something.</summary>
    public static void OnAnswer(string name, Action<string> hear) => Answers[name] = hear;

    /// <summary>On the host: tells one player something. False if this player is not here any more.</summary>
    /// <param name="who">The name from <see cref="OnRequest"/>, or <see cref="Myself"/>.</param>
    public static bool Tell(string who, string name, string text)
    {
        if (who == Myself)
        {
            // Nobody plays on a dedicated server.
            if (!Server.IsDedicated)
                Hear(name, text);
            return true;
        }

        var guest = Guests.Values.FirstOrDefault(g => g.Accepted && !g.Kicked && NameOf(g) == who);
        guest?.Link.Send(Topic.Answer, SharedState.Pack(name, text));
        return guest != null;
    }

    private static void Hear(string name, string text)
    {
        if (Answers.TryGetValue(name, out var hear))
            hear(text);
    }

    /// <summary>On the host: the guests that have the mod, by the name that requests come with.</summary>
    public static IEnumerable<(string Who, BoltConnection Connection)> Welcome =>
        Guests.Values.Where(g => g.Accepted && !g.Kicked).Select(g => (WhoIs(g.Connection), g.Connection));

    /// <summary>The same player has the same key next time. It is a hash, so that no account is written into a world.</summary>
    public static string KeyOf(ulong steamId) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("expanded" + steamId))).Substring(0, 12);

    /// <summary>On the host, for the name from <see cref="OnRequest"/>. Null if this player is not here any more.</summary>
    public static string KeyOf(string who) => Guests.Values.FirstOrDefault(g => NameOf(g) == who) is { SteamId: not 0 } guest ? KeyOf(guest.SteamId) : null;

    public static string WhoIs(BoltConnection connection) => $"guest {connection.ConnectionId}";

    private static string NameOf(Guest guest) => WhoIs(guest.Connection);

    public void Reset()
    {
        Forget();
        State.Clear();
        _nextSettings = 0f;
    }

    private static void Forget()
    {
        Guests.Clear();
        _toHost = null;
        _welcome = false;
        _warnedSilent = false;
    }

    public void Update(float now)
    {
        if (!BoltNetwork.isRunning)
        {
            if (Guests.Count > 0 || _toHost != null)
                Forget();
            ShowRefusal(now);
        }
        else if (BoltNetwork.isServer)
        {
            UpdateHost(now);
        }
        else if (BoltNetwork.isClient)
        {
            UpdateGuest(now);
        }

        if (now < _nextSettings)
            return;
        _nextSettings = now + SettingsEvery;
        if (BoltNetwork.isClient)
            return;
        Settings.Publish(State);
        Help.Publish(State);
    }

    // ---- host ----

    private static void UpdateHost(float now)
    {
        if (now >= _nextSweep)
        {
            _nextSweep = now + SweepEvery;
            Sweep(now);
        }

        foreach (var guest in Guests.Values)
        {
            if (guest.Kicked)
                continue;
            guest.Link?.Update(now);
            // Give the reason time to arrive.
            if (guest.KickAt > 0 && (now >= guest.KickAt || guest.Link is { Idle: true }))
                Kick(guest);
        }
    }

    private static void Sweep(float now)
    {
        var here = Connections().ToList(); // Refusing somebody changes the game's list.
        // Somebody new is always checked against the newest list.
        if (now >= _nextList || here.Any(c => !Guests.TryGetValue(c.ConnectionId, out var guest) || !guest.Accepted))
        {
            _nextList = now + ListEvery;
            ReadList();
        }

        var seen = new HashSet<uint>();
        foreach (var connection in here)
        {
            seen.Add(connection.ConnectionId);
            Check(Find(connection, now), now);
        }

        foreach (var gone in Guests.Keys.Where(id => !seen.Contains(id)).ToList())
        {
            CoreLog.Info($"host: {Guests[gone].Name} left");
            Guests.Remove(gone);
        }

        if (Settings.OnlyAllowed.Value && !_wasOnlyAllowed)
            AllowEverybodyHere();
        _wasOnlyAllowed = Settings.OnlyAllowed.Value;
    }

    private static void ReadList()
    {
        try
        {
            if (_allowlist.Refresh())
                CoreLog.Info($"host: list of allowed players read, {_allowlist.Count} on it");
        }
        catch (IOException)
        {
            // Being written right now: the old list stays until the next look.
        }
    }

    private static Guest Find(BoltConnection connection, float now)
    {
        if (!Guests.TryGetValue(connection.ConnectionId, out var guest))
            Guests[connection.ConnectionId] = guest = new Guest { Connection = connection, Since = now };
        if (guest.SteamId == 0)
            guest.SteamId = SteamIdOf(connection);
        return guest;
    }

    private static void Check(Guest guest, float now)
    {
        if (guest.Kicked || guest.KickAt > 0)
            return;
        // Switched on just now: everybody who is here gets on the list in this same sweep.
        if (Settings.OnlyAllowed.Value && _wasOnlyAllowed && !_allowlist.Allows(guest.SteamId))
        {
            if (guest.Link == null && now - guest.Since < WaitForHello)
                return;
            CoreLog.Pass($"host: {guest.Name} is not on the list of allowed players and was refused");
            if (guest.Link != null)
                Refuse(guest, "This host only lets listed players join.", now);
            else
                Kick(guest);
            return;
        }

        if (guest.Accepted)
            return;
        var waited = now - guest.Since;
        if (waited > WarnWithoutMod && !guest.Warned)
        {
            guest.Warned = true;
            CoreLog.Info($"host: {guest.Name} does not seem to have the mod");
            Tell(guest, $"This game needs the mod Sons of the Forest Expanded {Version}. You will be disconnected.");
        }

        if (waited > KickWithoutMod)
        {
            CoreLog.Pass($"host: {guest.Name} does not have the mod and was refused");
            Kick(guest);
        }
    }

    private static void Hello(Guest guest, byte[] data)
    {
        var version = SharedState.Unpack(data, 1)[0];
        var now = Time.realtimeSinceStartup;
        if (version != Version)
        {
            CoreLog.Pass($"host: {guest.Name} has version {Short(version)}, this is {Version}: refused");
            Refuse(guest, $"The host has version {Version} of Sons of the Forest Expanded, you have {Short(version)}. Everybody needs the same version.", now);
            SonsTools.ShowMessage($"Expanded: a player with version {Short(version)} was refused", 8f);
            return;
        }

        guest.Accepted = true;
        // The welcome comes last: with it the guest's features begin, and they need the host's settings from their first moment.
        foreach (var (name, value) in State.Values)
            guest.Link.Send(Topic.State, SharedState.Pack(name, value));
        guest.Link.Send(Topic.Welcome, SharedState.Pack(Version));
        CoreLog.Pass($"host: {guest.Name} has the same version {Version}, {State.Values.Count} shared value(s) sent");
    }

    private static void Refuse(Guest guest, string reason, float now)
    {
        guest.Accepted = false;
        guest.Link.Send(Topic.Refused, SharedState.Pack(reason));
        guest.KickAt = now + KickAfterRefusal;
    }

    private static void Kick(Guest guest)
    {
        guest.Kicked = true;
        var token = new CoopKickToken { Banned = false, KickMessage = "Sons of the Forest Expanded" };
        guest.Connection.Disconnect(token.Cast<IProtocolToken>());
    }

    private static void Tell(Guest guest, string text)
    {
        // On a dedicated server nobody can be the one who says it.
        var host = TheForest.Utils.LocalPlayer.Entity;
        if (host != null || Server.IsDedicated)
            NetUtils.SendChatMessage(host != null ? host.networkId : default, text, "orange", guest.Connection);
    }

    /// <summary>Puts everybody who is playing right now on the list.</summary>
    public static string AllowEverybodyHere()
    {
        if (!BoltNetwork.isRunning || !BoltNetwork.isServer)
            return "Only the host can do this, in a running game.";
        var added = Guests.Values.Count(g => !g.Kicked && g.KickAt == 0 && _allowlist.Add(g.SteamId));
        CoreLog.Info($"host: {added} player(s) added to the list of allowed players, {_allowlist.Count} on it");
        return $"{added} player(s) added, {_allowlist.Count} on the list.";
    }

    internal static ulong SteamIdOf(BoltConnection connection)
    {
        var id = connection.RemoteEndPoint.SteamId.Id;
        return id != 0 ? id : MultiplayerUtilities.GetSteamId(connection);
    }

    private static IEnumerable<BoltConnection> Connections()
    {
        var walker = BoltNetwork.clients.GetEnumerator();
        var steps = walker.Cast<Il2CppSystem.Collections.IEnumerator>();
        while (steps.MoveNext())
            yield return walker.Current;
    }

    // ---- guest ----

    private static void UpdateGuest(float now)
    {
        if (BoltNetwork.server == null)
            return;
        if (_toHost == null)
        {
            _refusal = TestCommands.LastRefusal = null;
            _helloAt = now;
            State.Clear(); // From here on only the host's values count.
            _toHost = new Link(new System.Random().Next(), Wire.ToHost, FromHost);
            _toHost.Send(Topic.Hello, SharedState.Pack(Version));
        }

        _toHost.Update(now);
        if (_welcome || _warnedSilent || _refusal != null || now < _helloAt + HostSilent || !TheForest.Utils.LocalPlayer.IsInWorld)
            return;
        _warnedSilent = true;
        CoreLog.Info("guest: the host does not have the mod, its features stay off");
        SonsTools.ShowMessage("Expanded: the host does not have this mod, so it does nothing here", 10f);
    }

    private static void FromHost(byte topic, byte[] data)
    {
        switch (topic)
        {
            case Topic.Welcome:
                _welcome = true;
                CoreLog.Pass($"guest: the host has the same version {SharedState.Unpack(data, 1)[0]}");
                break;
            case Topic.Refused:
                _refusal = TestCommands.LastRefusal = SharedState.Unpack(data, 1)[0];
                _showRefusalAt = 0;
                CoreLog.Pass($"guest: refused: {_refusal}");
                break;
            case Topic.State:
                var parts = SharedState.Unpack(data, 2);
                State.Apply(parts[0], parts[1]);
                break;
            case Topic.Dropped:
                State.Drop(SharedState.Unpack(data, 1)[0]);
                break;
            case Topic.Answer:
                var answer = SharedState.Unpack(data, 2);
                Hear(answer[0], answer[1]);
                break;
        }
    }

    /// <summary>
    /// The game only says "kicked", in a box that lies on top of ours. The reason follows as soon as that box is there and closed.
    /// </summary>
    private static void ShowRefusal(float now)
    {
        if (_refusal == null || !CoreMod.AtTitle)
            return;
        if (_showRefusalAt == 0)
            _showRefusalAt = now + GameBoxWithin;
        if (CloseGameBox())
            _showRefusalAt = now + ShowRefusalAfter;
        if (now < _showRefusalAt)
            return;
        Box.Show("Could not join", _refusal);
        _refusal = null;
    }

    private static bool CloseGameBox()
    {
        var dialogs = ModalDialogManager._instance;
        var box = dialogs == null ? null : dialogs.Current;
        if (box == null || !box.isActiveAndEnabled || (box != dialogs.KickedFromGameDialog && box != dialogs.HostLeftLobbyDialog))
            return false;
        ModalDialogManager.ForceClose();
        CoreLog.Info($"guest: closed the game's box {box.name}, the reason follows");
        return true;
    }

    // ---- both ----

    public static void Received(Frame frame, BoltConnection from)
    {
        if (!BoltNetwork.isServer)
        {
            _toHost?.Receive(frame);
            return;
        }

        if (from == null)
            return;
        var guest = Find(from, Time.realtimeSinceStartup);
        if (guest.Kicked)
            return;
        // A guest says hello once per visit, with a new session number.
        if (guest.Link == null)
        {
            if (frame.IsAck || frame.Number != 0 || frame.Topic != Topic.Hello)
                return;
            guest.Link = new Link(frame.Session, f => Wire.ToGuest(guest.Connection, f), (topic, data) => FromGuest(guest, topic, data));
        }

        guest.Link.Receive(frame);
    }

    /// <summary>Never trust a guest: only what is expected at this moment.</summary>
    private static void FromGuest(Guest guest, byte topic, byte[] data)
    {
        if (topic == Topic.Hello && !guest.Accepted && guest.KickAt == 0)
            Hello(guest, data);
        if (topic != Topic.Request || !guest.Accepted || guest.KickAt > 0 || data.Length > LongestRequest)
            return;
        var parts = SharedState.Unpack(data, 2);
        if (Requests.TryGetValue(parts[0], out var answer))
            answer(NameOf(guest), parts[1]);
    }

    private static string Short(string text) => text.Length <= 20 ? text : text[..20];

    public static string Describe()
    {
        if (!BoltNetwork.isRunning)
            return "alone";
        if (BoltNetwork.isClient)
            return $"guest, {(_welcome ? "welcome" : "no answer from the host yet")}, {_toHost?.Repeats ?? 0} sent again";
        return $"host, guests: {(Guests.Count == 0 ? "none" : string.Join("; ", Guests.Values.Select(g => $"{g.Name} {(g.Kicked ? "refused" : g.Accepted ? "ready" : "waiting")}, {g.Link?.Repeats ?? 0} sent again")))}";
    }
}
