using System.Globalization;
using RedLoader;
using Sons.Multiplayer;
using SonsSdk;
using SonsSdk.Networking;
using SotfExpanded.Shared;
using TheForest.Utils;
using UnityEngine;
using GameInput = Sons.Input.InputSystem;
using Numerics = System.Numerics;

namespace ExpandedCore;

/// <summary>
/// The gyrocopter: found as a blueprint, built from materials, flown by a player with room for a second one. The host keeps
/// all of them (<see cref="GyroBook"/>). Whoever flies moves it on their own PC and tells the others where it is.
/// </summary>
internal sealed partial class Gyros : IFeature
{
    private const string DataName = "gyros";
    private const string SharedName = "gyro:";
    private const string BlueprintName = "gyro-blueprint";
    private const string BackName = "gyro-back:";
    private const string RequestName = "gyro";
    private const string HostName = "host";

    private const float SendEvery = 1f / 15f;
    private const int RestMessages = 5;
    private const float OldMessage = 1.5f;
    private const float BackLasts = 15f;
    private const int MostRequests = 25; // A second.
    private const float CheckRidersEvery = 1f;
    private const float CheckFloorEvery = 3f;
    private const float FloorKnownWithin = 60f;
    private const float WorldLoadedAfter = 25f;
    private const float NotYet = 1e9f;

    private static readonly GyroBook Book = new();
    private static readonly GyroWire Wire = new();
    private static readonly SortedDictionary<int, View> Views = new();
    private static readonly Dictionary<string, (float Since, int Count)> Asked = new();
    private static readonly List<(string Name, float Until)> Returned = new();

    private static WorldData _readFrom;
    private static bool _changed;
    private static float _inWorldSince = NotYet;
    private static float _nextRiders, _nextFloor;
    private static int _backs;
    private static string _doing = "";
    private static bool _lateFailed;

    /// <summary>One gyrocopter as this PC shows it.</summary>
    /// <summary>One is near, moves or has somebody in it.</summary>
    private static bool _awake = true;
    private const float CalmFrom = 80f;

    private sealed class View
    {
        public Gyro Data;
        public GyroModel Model;
        public readonly GyroSound Sound = new();
        public readonly GyroBuffer Buffer = new();
        public readonly GyroSolid Solid = new();
        public GyroFlight Flight;
        public GyroPose Pose;
        public Numerics.Vector3 Velocity;
        public float Health;

        /// <summary>This PC moves it.</summary>
        public bool Mine;

        /// <summary>On the host: nothing is under it any more.</summary>
        public bool Falling;
        public float NextSend;
        public int RestsToSend;

        public bool Moves => Mine ? !Flight.Resting : Data.Moving;
        public Vector3 Position => Pose.Position.ToUnity();
    }

    public string Name => "gyrocopter";
    public float Rest => _awake || GyroRide.Riding || GyroPlacer.Active || GyroBlueprint.IsShown ? 0f : 0.1f;
    public string Doing => _doing;

    /// <summary>Everybody can build it.</summary>
    public static bool Known { get; private set; }

    public static (Vector3 Position, float Yaw)? Spot { get; private set; }

    private static bool Host => !BoltNetwork.isClient;

    private static string MyNet
    {
        get
        {
            var entity = LocalPlayer.Entity;
            return entity != null && entity.isAttached ? NetOf(entity) : "0";
        }
    }

    private static string NetOf(BoltEntity entity) => entity.networkId.PackedValue.ToString("x");

    public static void Init(string folder)
    {
        Worlds.Saving += WriteDown;
        Packets.Register(Wire);
        GyroSound.MakeFiles(Path.Combine(folder, "sounds"));
        Session.OnRequest(RequestName, FromGuest);
        GlobalEvents.OnLateUpdate.Subscribe(LateUpdate);
        Book.Changed += (id, gyro) =>
        {
            _changed = true;
            if (gyro == null)
                Session.State.Remove(SharedName + Text(id));
            else
                Session.State.Set(SharedName + Text(id), gyro.Write(withRiders: true));
        };
        Book.BlueprintChanged += () =>
        {
            _changed = true;
            Session.State.Set(BlueprintName, Book.WriteBlueprint());
        };
        Book.Returned += (net, items) =>
        {
            var name = BackName + Text(++_backs);
            Returned.Add((name, Time.realtimeSinceStartup + BackLasts));
            Session.State.Set(name, $"{net};{string.Join(',', items.Select(i => $"{i.Item}:{i.Count}"))}");
        };
        Session.State.Changed += Heard;
        Session.State.Removed += name =>
        {
            if (name == null)
                Forget();
            else if (TryId(name, out var id))
                Remove(id);
        };
    }

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);
    private static bool TryId(string name, out int id)
    {
        id = 0;
        return name.StartsWith(SharedName) && int.TryParse(name.AsSpan(SharedName.Length), NumberStyles.None, CultureInfo.InvariantCulture, out id);
    }

    // ---- what the host says, on every PC ----

    private static void Heard(string name, string value)
    {
        if (name == BlueprintName)
        {
            var knew = Known;
            var good = GyroBook.TryReadBlueprint(value, out var found, out var at, out var yaw);
            (Known, Spot) = (good && found, good ? (at.ToUnity(), yaw) : null);
            if (Known && !knew && IsThere && Time.realtimeSinceStartup > _inWorldSince + 10f)
                SonsTools.ShowMessage("Gyrocopter blueprint found! It is the last page of your building book.", 10f);
        }
        else if (name.StartsWith(BackName))
        {
            TakeBack(value);
        }
        else if (TryId(name, out var id) && Gyro.Read(id, value) is { } gyro)
        {
            if (!Views.TryGetValue(id, out var view))
                Views[id] = view = new View { Pose = RestPose(gyro) };
            view.Data = gyro;
            if (!view.Mine)
                view.Health = gyro.Health;
            else if (!gyro.Moving && view.Flight.Resting && gyro.Health > view.Flight.Health)
                view.Flight.Health = gyro.Health; // A friend repaired it while the pilot sat in it.
        }
    }

    private static void TakeBack(string value)
    {
        var parts = value.Split(';');
        if (parts.Length != 2 || !IsThere || parts[0] != MyNet)
            return;
        foreach (var item in parts[1].Split(','))
        {
            var pair = item.Split(':');
            if (pair.Length == 2 && int.TryParse(pair[0], out var id) && int.TryParse(pair[1], out var count))
                LocalPlayer.Inventory.AddItem(id, count, true, false, null);
        }
    }

    private static GyroPose RestPose(Gyro gyro) => new(gyro.Position, gyro.Yaw, gyro.Nose, gyro.Bank, 0f, 0f);

    private static void Remove(int id)
    {
        if (!Views.Remove(id, out var view))
            return;
        if (GyroRide.Riding && view == _ridden)
            GetOff(view, tell: false);
        view.Sound.Stop();
        view.Model?.Destroy();
    }

    private static void Forget()
    {
        foreach (var id in Views.Keys.ToList())
            Remove(id);
        (Known, Spot) = (false, null);
    }

    // ---- the host ----

    private static bool IsAwake()
    {
        if (Views.Count == 0)
            return false;
        // Its players are anywhere.
        if (Server.IsDedicated)
            return true;
        var me = LocalPlayer.Transform.position;
        foreach (var view in Views.Values)
        {
            if (view.Data.Moving || view.Falling || view.Mine || !view.Data.Empty || (view.Position - me).sqrMagnitude < CalmFrom * CalmFrom)
                return true;
        }

        return false;
    }

    private static void Keep(float now)
    {
        if (!ReferenceEquals(_readFrom, Worlds.Data))
        {
            _readFrom = Worlds.Data;
            _doing = "reads the world";
            var bad = Book.Load(_readFrom.Parts.GetValueOrDefault(DataName));
            _changed = false;
            if (Book.Gyros.Count > 0 || Book.Spot != null || bad > 0)
                CoreLog.Info($"gyrocopter: {Book.Gyros.Count} in this world, blueprint {(Book.BlueprintFound ? "found" : Book.Spot != null ? "not found yet" : "not seen yet")}, {bad} could not be read");
        }

        // One in the air changes all the time, so it is written when the game saves (see Worlds) or when something else changes.
        if (_changed)
        {
            _changed = false;
            WriteDown();
        }

        foreach (var (name, _) in Returned.Where(r => now > r.Until).ToList())
            Session.State.Remove(name);
        Returned.RemoveAll(r => now > r.Until);

        if (now >= _nextRiders)
        {
            _nextRiders = now + CheckRidersEvery;
            if (Book.Gyros.Values.Any(g => !g.Empty))
            {
                var here = Players().Select(NetOf).Append(MyNet).ToHashSet();
                Book.FreeSeats(rider => !here.Contains(rider.Net));
            }
        }

        if (now >= _nextFloor)
        {
            _nextFloor = now + CheckFloorEvery;
            if (now > _inWorldSince + WorldLoadedAfter)
                CheckFloors();
        }
    }

    /// <summary>Also called right before the game saves: whoever flies then finds it where it was.</summary>
    public static void WriteDown()
    {
        if (Host && ReferenceEquals(_readFrom, Worlds.Data))
            Worlds.Data.Parts[DataName] = Book.Save();
    }

    private static IEnumerable<BoltEntity> Players()
    {
        if (!BoltNetwork.isRunning)
            yield break;
        foreach (var entity in MultiplayerUtilities._playerEntities)
        {
            if (entity != null && entity.isAttached)
                yield return entity;
        }
    }

    /// <summary>Somebody took away what one stood on. Only near this player, elsewhere the world is not solid.</summary>
    private static void CheckFloors()
    {
        // A server cannot tell what is solid around it: the next flight finds out.
        if (Server.IsDedicated)
            return;
        foreach (var view in Views.Values)
        {
            if (!view.Data.Built || view.Data.Moving || view.Falling || view.Data.Seats[Gyro.Pilot] != null || (view.Position - LocalPlayer.Transform.position).sqrMagnitude > FloorKnownWithin * FloorKnownWithin)
                continue;
            view.Model?.SetSolidNow(false);
            view.Solid.LookAtWater(view.Position);
            var floor = view.Solid.Floor(view.Pose.Position);
            view.Model?.SetSolidNow(true);
            view.Falling = view.Pose.Position.Y - floor.Height > 0.5f;
        }
    }

    private static void FromGuest(string who, string request)
    {
        var now = Time.realtimeSinceStartup;
        var (since, count) = Asked.GetValueOrDefault(who);
        if (now > since + 1f)
            (since, count) = (now, 0);
        Asked[who] = (since, count + 1);
        // Before the host has read its world nobody can be in it.
        if (_readFrom == null || count >= MostRequests || !Settings.Gyrocopter.Value)
            return;
        var problem = Book.Do(who, request);
        if (problem != null)
            CoreLog.Info($"gyrocopter: {who} was refused: {problem}");
    }

    /// <returns>Null when it was done or sent, otherwise what to tell the player.</returns>
    public static string Ask(string request)
    {
        if (!Session.Ready)
            return "The host does not have this mod.";
        if (!Host)
            return Session.Ask(RequestName, request) ? null : "No connection to the host.";
        return _readFrom == null ? "The world is still loading." : Book.Do(HostName, request);
    }

    /// <summary>A message about one that moves, from the host or from the guest who flies it.</summary>
    public static void Received(GyroPacket packet, BoltConnection from)
    {
        if (!Views.TryGetValue(packet.Id, out var view) || view.Mine)
            return;
        var now = Time.realtimeSinceStartup;
        if (Host)
        {
            var who = from == null ? null : Session.WhoIs(from);
            if (!Book.Gyros.TryGetValue(packet.Id, out var gyro) || gyro.Seats[Gyro.Pilot]?.Who != who || who == null)
                return;
            Take(view, packet, now);
            Book.Moved(gyro, view.Buffer.Last.Pose, view.Buffer.Last.Health, !view.Buffer.Last.Rests);
            ToGuests(packet.Write(), who);
            return;
        }

        Take(view, packet, now);
    }

    private static void Take(View view, GyroPacket packet, float now)
    {
        if (view.Buffer.Any && now > view.Buffer.LastAt + OldMessage)
            view.Buffer.Clear();
        // Whoever rides along feels a crash too.
        if (view.Buffer.Any && view == _ridden && packet.Time > view.Buffer.Last.Time)
            Hurt(GyroFlight.CrashDamage((packet.Velocity - view.Buffer.Last.Velocity).Length()));
        view.Buffer.Add(packet, now);
        view.Health = view.Buffer.Last.Health;
    }

    private static void ToGuests(byte[] data, string except)
    {
        if (!BoltNetwork.isRunning)
            return;
        foreach (var (who, connection) in Session.Welcome)
        {
            if (who != except)
                Wire.ToGuest(connection, data);
        }
    }

    // ---- every frame ----

    public bool Prepare()
    {
        if (!Session.Ready || !PlayerView.MayPrepare || !PlayerView.IsThere || !MapArt.Ready())
            return false;
        _inWorldSince = Time.realtimeSinceStartup;
        _doing = "makes the model";
        GyroModel.Warm();
        GyroSound.Register();
        GyroHud.Build();
        if (!Known)
            GyroBlueprint.Warm();
        // What the first outline, the first seat and the first flight need cost 10 to 40 ms each (measured).
        GyroPlacer.Warm();
        GyroRide.Warm();
        var trial = new GyroFlight(new GyroSolid()) { Position = PlayerView.Here.ToPlain() + Numerics.Vector3.UnitY * 30f, Velocity = Numerics.Vector3.UnitZ * 20f, Power = 1f };
        trial.Update(new GyroInput(1f, 0.1f, 0.1f), 0.1f);
        return true;
    }

    /// <summary>
    /// The world goes on for everybody while this player has the book, the inventory or a food bag open, for which <see cref="LocalPlayer.IsInWorld"/> is
    /// false: the host still answers its guests, and what flies keeps flying.
    /// </summary>
    private static bool IsThere => PlayerView.IsThere;

    public void Update(float now)
    {
        _doing = "";
        if (!IsThere)
            return;
        var walks = LocalPlayer.IsInWorld;
        if (Host && !BlockedLoad.Active)
            Keep(now);
        if (!Settings.GyrocopterOn)
        {
            SwitchedOff();
            _awake = false;
            return;
        }

        GyroSound.Register();
        (_partWorst, _worstPart) = (0, "");
        Part("blueprint");
        if (walks)
            GyroBlueprint.Update(now);
        foreach (var view in Views.Values)
            Move(view, now, Time.deltaTime);
        Part("rides");
        Ride(now);
        if (!walks)
        {
            // The outline waits until the book is put away.
        }
        else if (GyroPlacer.Active)
        {
            Part("shows where to build");
            GyroPlacer.Update(now);
        }
        else if (!GyroRide.Riding)
        {
            Part("looks for the player's hands");
            Hands(now);
        }

        Part("text");
        GyroHud.Update();
        KeepLooking(now);
        _awake = IsAwake();
        Part("");
        _doing = _worstPart;
    }

    private static void SwitchedOff()
    {
        if (GyroRide.Riding && _ridden != null)
            GetOff(_ridden, tell: true);
        if (GyroPlacer.Active)
            GyroPlacer.End();
        GyroBlueprint.Remove();
        GyroHud.Hide();
        foreach (var view in Views.Values)
        {
            view.Model?.Show(false);
            view.Sound.Stop();
        }
    }

    // The part that took longest is named in the list of what costs time.
    private static long _partSince, _partWorst;
    private static string _worstPart = "";

    private static void Part(string name)
    {
        var now = System.Diagnostics.Stopwatch.GetTimestamp();
        if (_doing != "" && now - _partSince > _partWorst)
            (_partWorst, _worstPart) = (now - _partSince, _doing);
        (_partSince, _doing) = (now, name);
    }

    private static void Move(View view, float now, float seconds)
    {
        Part("model");
        var data = view.Data;
        view.Model ??= new GyroModel($"ExpandedGyro{data.Id}");
        view.Model.Show(true);
        view.Model.Build(data.Built ? 1f : Math.Min(data.Progress, 0.99f));
        if (!data.Built)
        {
            view.Pose = RestPose(data);
            view.Model.Place(view.Position, view.Pose.Turn());
            return;
        }

        var mine = data.Seats[Gyro.Pilot] == null ? Host && (data.Moving || view.Falling) : view == _ridden && _seat == Gyro.Pilot && GyroRide.Riding;
        if (mine)
        {
            Fly(view, now, seconds);
        }
        else
        {
            if (view.Mine)
                view.Buffer.Clear();
            view.Mine = false;
            Show(view, now, seconds);
        }

        Part("model");
        view.Model.Solid = !view.Mine && !data.Moving;
        view.Model.Place(view.Position, view.Pose.Turn());
        view.Model.Spin(view.Pose.Rotor, view.Health > 0f ? view.Pose.Power : 0f, seconds);
        Part("sound");
        view.Sound.Update(view.Position, view.Pose.Power, view.Pose.Rotor, view.Velocity.Length(), view.Health > 0f);
    }

    /// <summary>This PC decides where it goes.</summary>
    private static void Fly(View view, float now, float seconds)
    {
        if (!view.Mine)
        {
            view.Flight ??= new GyroFlight(view.Solid);
            var last = view.Buffer.Any && now < view.Buffer.LastAt + OldMessage;
            view.Flight.Take(last ? view.Buffer.Last.Pose : view.Pose, last ? view.Buffer.Last.Velocity : view.Velocity);
            view.Flight.Health = view.Health;
            (view.Mine, view.RestsToSend, view.NextSend) = (true, RestMessages, 0f);
            view.Model.SetSolidNow(false);
        }

        Part("flies");
        var flight = view.Flight;
        var piloted = view == _ridden;
        view.Solid.LookAtWater(view.Position);
        if (!piloted)
            flight.Power = 0f; // Nobody holds the lever: it rolls out, or glides down.
        if (piloted || !flight.Resting)
            flight.Update(piloted ? Controls(now) : default, seconds);
        if (flight.Health < view.Health)
            CoreLog.Info(FormattableString.Invariant($"gyrocopter: condition {view.Health:0} to {flight.Health:0} by a hit of {flight.LastHit:0.0} m/s at a speed of {view.Velocity.Length():0.0}, last touched: {view.Solid.Met}"));
        (view.Pose, view.Velocity, view.Health) = (flight.Pose, flight.Velocity, flight.Health);
        var hurt = flight.TakeRiderDamage();
        if (piloted)
            Hurt(hurt);

        var rests = flight.Resting;
        if (Host && Book.Gyros.TryGetValue(view.Data.Id, out var gyro))
        {
            Book.Moved(gyro, view.Pose, view.Health, !rests);
            if (rests)
                view.Falling = false;
        }

        if (!rests)
            view.RestsToSend = RestMessages;
        if (now < view.NextSend || view.RestsToSend == 0 || !BoltNetwork.isRunning)
            return;
        view.NextSend = now + SendEvery;
        Part("tells the others");
        if (rests)
            view.RestsToSend--;
        SendPose(view, now, rests);
    }

    private static void SendPose(View view, float now, bool rests)
    {
        var data = new GyroPacket(view.Data.Id, now, view.Pose, view.Velocity, view.Health, rests).Write();
        if (Host)
            ToGuests(data, null);
        else
            Wire.ToHost(data);
    }

    /// <summary>Somebody else decides.</summary>
    private static void Show(View view, float now, float seconds)
    {
        if (view.Data.Moving)
        {
            // Between two pilots there may be no messages for a moment: then it stays where it is.
            if (view.Buffer.Any && now < view.Buffer.LastAt + OldMessage)
                (view.Pose, view.Velocity) = (view.Buffer.At(now), view.Buffer.Last.Velocity);
            return;
        }

        var rest = RestPose(view.Data);
        var rotor = Math.Max(0f, view.Pose.Rotor - 0.25f * seconds);
        view.Velocity = default;
        if (Numerics.Vector3.DistanceSquared(rest.Position, view.Pose.Position) is > 0.0001f and < 25f)
        {
            var share = 1f - MathF.Exp(-6f * seconds);
            rest = rest with
            {
                Position = Numerics.Vector3.Lerp(view.Pose.Position, rest.Position, share),
                Yaw = GyroFlight.Wrap(view.Pose.Yaw + GyroFlight.Wrap(rest.Yaw - view.Pose.Yaw) * share),
                Nose = view.Pose.Nose + (rest.Nose - view.Pose.Nose) * share,
                Bank = view.Pose.Bank + (rest.Bank - view.Pose.Bank) * share,
            };
        }

        view.Pose = rest with { Rotor = rotor };
    }

    /// <summary>After the game has put the other players somewhere, they are put on their seats.</summary>
    private static void LateUpdate()
    {
        if (Views.Count == 0 || _lateFailed || !BoltNetwork.isRunning)
            return;
        try
        {
            foreach (var view in Views.Values)
            {
                if (!view.Data.Built || view.Data.Empty)
                    continue;
                foreach (var entity in Players())
                {
                    if (entity.isOwner || view.Data.SeatOf(NetOf(entity)) is not (>= 0 and var seat))
                        continue;
                    var (place, turn) = GyroRide.SeatOf(view.Position, view.Pose.Turn(), seat);
                    entity.transform.SetPositionAndRotation(place, turn);
                }
            }
        }
        catch (Exception e)
        {
            _lateFailed = true;
            CoreLog.Fail($"gyrocopter: seats of the others: {e}");
        }
    }

    public void Reset()
    {
        GyroRide.Forget();
        _ridden = null;
        GyroPlacer.Forget();
        GyroBlueprint.Reset();
        GyroHud.Hide();
        GyroHud.ForgetKeys();
        _readFrom = null;
        Book.Clear();
        Forget();
        Asked.Clear();
        Returned.Clear();
        _changed = _lateFailed = false;
        _inWorldSince = NotYet;
        _test = null;
        ForgetTrial();
    }
}
