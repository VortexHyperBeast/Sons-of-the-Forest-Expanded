using HarmonyLib;
using Sons.Multiplayer;
using SonsSdk;
using SonsSdk.Networking;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedProof;

/// <summary>Messages in both directions, and the host's allowlist.</summary>
internal static class Network
{
    private const float SweepEvery = 0.5f;

    private sealed class Guest
    {
        public ulong SteamId;
        public bool Refused;
        public bool Greeted;
        public bool Reported;
        public Delivery Out;
    }

    private static readonly ProofMessage Message = new();
    private static readonly Dictionary<uint, Guest> Guests = new();
    private static Allowlist _allowlist;
    private static Delivery _toHost;
    private static bool _toHostReported;
    private static bool _heardHost;
    private static float _nextSweep;

    public static void Init(string folder)
    {
        _allowlist = new Allowlist(Path.Combine(folder, "allow.txt"));
        Packets.Register(Message);
    }

    public static void Reset()
    {
        Guests.Clear();
        _toHost = null;
        _toHostReported = false;
        _heardHost = false;
    }

    public static void Update()
    {
        if (!BoltNetwork.isRunning)
        {
            if (Guests.Count > 0 || _toHost != null)
                Reset();
            return;
        }

        if (BoltNetwork.isServer)
            UpdateHost();
        else if (BoltNetwork.isClient)
            UpdateGuest();
    }

    // ---- host ----

    private static void UpdateHost()
    {
        var now = Time.realtimeSinceStartup;
        if (now >= _nextSweep)
        {
            _nextSweep = now + SweepEvery;
            Sweep();
        }

        foreach (var guest in Guests.Values)
        {
            if (guest.Out == null || guest.Refused)
                continue;
            guest.Out.Update(now);
            if (!guest.Reported)
                guest.Reported = Report(guest.Out, "host to guest");
        }
    }

    /// <summary>Checks everybody who is connected, so nobody slips past the check at connecting.</summary>
    private static void Sweep()
    {
        ReadAllowlist();
        var connected = new List<BoltConnection>();
        BoltNetwork.clients.ForEachConnection(connected.Add);
        foreach (var connection in connected)
            Check(connection);

        var ids = connected.Select(c => c.ConnectionId).ToHashSet();
        foreach (var gone in Guests.Keys.Where(id => !ids.Contains(id)).ToList())
        {
            var guest = Guests[gone];
            ProofLog.Info($"host: {Allowlist.Mask(guest.SteamId)} is gone{(guest.Refused ? " (was refused)" : "")}");
            Guests.Remove(gone);
        }
    }

    private static void ReadAllowlist()
    {
        try
        {
            if (_allowlist.Refresh())
                ProofLog.Info($"host: allowlist read, {_allowlist.Count} account(s) may join");
        }
        catch (IOException)
        {
            // Being written right now: the old list stays until the next look.
        }
    }

    internal static void Check(BoltConnection connection)
    {
        var id = connection.ConnectionId;
        if (!Guests.TryGetValue(id, out var guest))
            Guests[id] = guest = new Guest();
        if (guest.Refused)
            return;

        if (guest.SteamId == 0)
            guest.SteamId = SteamIdOf(connection);
        if (_allowlist.Allows(guest.SteamId))
        {
            if (!guest.Greeted)
            {
                guest.Greeted = true;
                ProofLog.Pass($"host: {Allowlist.Mask(guest.SteamId)} is on the allowlist and may join");
            }

            return;
        }

        guest.Refused = true;
        var token = new CoopKickToken { Banned = false, KickMessage = "This is a private test game." };
        connection.Disconnect(token.Cast<Bolt.IProtocolToken>());
        ProofLog.Pass($"host: {Allowlist.Mask(guest.SteamId)} is not on the allowlist and was refused");
    }

    private static ulong SteamIdOf(BoltConnection connection)
    {
        var id = connection.RemoteEndPoint.SteamId.Id;
        return id != 0 ? id : MultiplayerUtilities.GetSteamId(connection);
    }

    // ---- guest ----

    private static void UpdateGuest()
    {
        if (!LocalPlayer.IsInWorld || BoltNetwork.server == null)
            return;
        _toHost ??= new Delivery(number => Message.ToHost(MessageKind.FromGuest, number));
        _toHost.Update(Time.realtimeSinceStartup);
        if (!_toHostReported)
            _toHostReported = Report(_toHost, "guest to host");
    }

    // ---- both ----

    internal static void Received(MessageKind kind, int number, int version, BoltConnection from)
    {
        if (BoltNetwork.isServer)
        {
            // Only guests that passed the allowlist are heard.
            if (from == null || !Guests.TryGetValue(from.ConnectionId, out var guest) || guest.Refused || !guest.Greeted)
                return;

            if (kind == MessageKind.FromGuest)
            {
                Message.ToGuest(from, MessageKind.ConfirmToGuest, number);
                if (guest.Out == null)
                {
                    ProofLog.Pass($"host: first message from the guest arrived (mod version {version}, mine {ProofMessage.Version})");
                    SonsTools.ShowMessage("Expanded Proof: message from the guest", 6f);
                    guest.Out = new Delivery(n => Message.ToGuest(from, MessageKind.FromHost, n));
                }
            }
            else if (kind == MessageKind.ConfirmToHost)
            {
                guest.Out?.Confirm(number);
            }

            return;
        }

        if (kind == MessageKind.FromHost)
        {
            Message.ToHost(MessageKind.ConfirmToHost, number);
            if (!_heardHost)
            {
                _heardHost = true;
                ProofLog.Pass($"guest: first message from the host arrived (mod version {version}, mine {ProofMessage.Version})");
                SonsTools.ShowMessage("Expanded Proof: message from the host", 6f);
            }
        }
        else if (kind == MessageKind.ConfirmToGuest)
        {
            _toHost?.Confirm(number);
        }
    }

    private static bool Report(Delivery delivery, string way)
    {
        if (delivery.Done)
            ProofLog.Pass($"messages {way}: {delivery.Confirmed} of {Delivery.Total} confirmed, {delivery.Repeats} sent again");
        else if (delivery.Failed)
            ProofLog.Fail($"messages {way}: only {delivery.Confirmed} of {Delivery.Total} confirmed");
        else
            return false;
        return true;
    }

    private static void ForEachConnection(this Il2CppSystem.Collections.Generic.IEnumerable<BoltConnection> connections, Action<BoltConnection> action)
    {
        var walker = connections.GetEnumerator();
        var steps = walker.Cast<Il2CppSystem.Collections.IEnumerator>();
        while (steps.MoveNext())
            action(walker.Current);
    }

    [HarmonyPatch(typeof(CoopServerCallbacks), nameof(CoopServerCallbacks.Connected))]
    internal static class ConnectedPatch
    {
        // After the game's own handling, so its bookkeeping for this connection is complete when it is closed.
        private static void Postfix(BoltConnection connection)
        {
            try
            {
                ReadAllowlist();
                Check(connection);
            }
            catch (Exception e)
            {
                ProofLog.Fail($"host: check of a new connection: {e}");
                connection.Disconnect();
            }
        }
    }
}
