using Endnight.Environment;
using Endnight.Utilities;
using Sons.Ai.Vail;
using SonsSdk;
using TheForest.Items.Inventory;
using TheForest.Utils;
using UnityEngine;
using UnityEngine.InputSystem;
using InputSystem = Sons.Input.InputSystem;

namespace ExpandedCore;

/// <summary>
/// Players call their allies with a horn, and allies ask the players for help when rivals attack one of their camps. Also leads the allies who
/// are with the players. Called by <see cref="Peace"/>; the host decides. Numbers: <see cref="PeaceRules"/>, <see cref="PleaRules"/>.
/// </summary>
internal static class PeaceCall
{
    /// <summary>The ally's number for all players, empty when there is none.</summary>
    public const string AllyName = "peace-ally";
    private const string CallName = "peace-call", SayName = "peace-say", HornName = "peace-horn", AskName = "peace-asks";
    private const string Sound = "expanded-horn", FileName = "ally-horn.wav";
    private const float AgainWithin = 5f, HoldsStick = 1f;
    private const float HeardFull = 25f, HeardTo = 450f;
    private const float WalksFrom = 18f, RunsFrom = 45f, StopsAt = 8f, GoalEvery = 20f;
    private const float NudgeEvery = 2.5f;

    private static readonly Dictionary<int, float> NextWalk = new();
    private static readonly Dictionary<int, Vector3> Goals = new();
    private static readonly Dictionary<int, IntPtr> Led = new();
    private static readonly Dictionary<string, RateLimit> Limits = new();
    private static string _file;
    private static volatile bool _written;
    private static bool _registered, _pressed, _stickUsed;
    private static float _askedAt, _stickSince;
    private static float _lastUpdate, _nextNudge;

    // ---- starting ----

    public static void Init(string folder)
    {
        Session.OnRequest(CallName, (who, _) =>
        {
            if (!Limits.TryGetValue(who, out var limit))
                Limits[who] = limit = new RateLimit(3f, 0.5f);
            if (limit.Allows(Time.realtimeSinceStartup))
                Call(who);
        });
        Session.OnAnswer(SayName, text => SonsTools.ShowMessage(text, 6f));
        Session.OnAnswer(HornName, HearHorn);
        Session.OnAnswer(AskName, HearPlea);
        _file = Path.Combine(folder, "sounds", FileName);
        new Thread(() =>
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_file));
                File.WriteAllBytes(_file, HornSound.Make());
                _written = true;
            }
            catch (Exception e)
            {
                CoreLog.Fail($"peace: the horn could not be made: {e.Message}");
            }
        }) { IsBackground = true, Name = "Expanded horn" }.Start();
    }

    public static void Prepare()
    {
        if (_registered || !_written)
            return;
        _registered = true;
        SoundTools.RegisterSound(Sound, _file, true);
    }

    public static void Reset()
    {
        NextWalk.Clear();
        Goals.Clear();
        Led.Clear(); // The gates themselves are gone with the world.
        Limits.Clear();
        _pressed = _stickUsed = false;
        (_askedAt, _stickSince, _lastUpdate, _nextNudge) = (0f, 0f, 0f, 0f);
    }

    /// <summary>To every player, now. Whoever comes later does not hear it.</summary>
    private static void Everybody(string name, string text)
    {
        Session.Tell(Session.Myself, name, text);
        foreach (var (who, _) in Session.Welcome.ToList())
            Session.Tell(who, name, text);
    }

    // ---- the key, on every PC ----

    public static void FromKey() => _pressed = true;

    private static bool HasAlly => !string.IsNullOrEmpty(Session.State.Get(AllyName));

    private static bool CanCall => (LocalPlayer.CurrentView == PlayerInventory.PlayerViews.World || Team.IsDown) && Time.timeScale > 0f && !MapScreen.IsBusy && !TradeScreen.IsBusy && !CartScreen.IsBusy
                                   && !InputSystem.GetState(InputState.Chat) && !InputSystem.GetState(InputState.Console) && !InputSystem.GetState(InputState.TextInput);

    /// <summary>What the big map says about the horn when it opens, null when nobody can be called.</summary>
    public static string OnMapHint(bool pad) => pad && HasAlly ? "Hold the left stick down to call your allies" : null;

    public static void Input(float now)
    {
        var pressed = _pressed;
        _pressed = false;
        // On a gamepad only in the big map: outside of it a press of the stick is running. Holding is as clear as pressing a key twice.
        var held = MapScreen.IsOpen && Gamepad.current is { } pad && pad.leftStickButton.isPressed;
        if (!held)
            (_stickSince, _stickUsed) = (now, false);
        if (held && !_stickUsed && now - _stickSince >= HoldsStick)
        {
            _stickUsed = true;
            if (HasAlly)
                Blow();
            return;
        }

        if (!pressed || !HasAlly || !CanCall)
            return;
        if (now - _askedAt > AgainWithin)
        {
            _askedAt = now;
            SonsTools.ShowMessage($"Press {(Settings.CallKey.Value ?? "").Split('/')[^1].ToUpperInvariant()} again to call your allies.", AgainWithin);
            return;
        }

        _askedAt = 0f;
        Blow();
    }

    private static void Blow()
    {
        if (BoltNetwork.isClient)
            Session.Ask(CallName, "");
        else
            Call(Session.Myself);
    }

    /// <summary>Everybody near enough hears a horn from there.</summary>
    internal static void Horn(Vector3 place) => Everybody(HornName, PeaceNews.PackPlace(place.x, place.z));

    private static void HearHorn(string text)
    {
        Prepare();
        if (!_registered || PeaceNews.Place(text) is not { } at)
            return;
        var place = new Vector3(at.X, 0f, at.Z);
        place.y = TerrainUtilities.GetTerrainHeight(place) + 1.5f;
        if (Vector3.Distance(place, LocalPlayer.Transform.position) > HeardTo)
            return;
        var channel = SoundTools.PlaySound(SoundTools.GetSound(Sound), Audio3dAttributes.FromPosition(place), FMODCustom.MODE._3D_WORLDRELATIVE | FMODCustom.MODE._3D_LINEARSQUAREROLLOFF, HeardTo, SoundTools.SfxVolume, 1f);
        channel.set3DMinMaxDistance(HeardFull, HeardTo);
    }

    private static void HearPlea(string text)
    {
        if (PeaceNews.Place(text) is not { } at || !PlayerView.IsThere)
            return;
        var me = LocalPlayer.Transform.position;
        SonsTools.ShowMessage($"Your allies are attacked in their camp, {Bearing.Words(me.x, me.z, at.X, at.Z)}. Help them within {PleaRules.Waits / 60f:0} minutes!"
                              + (Settings.MapMarks.Value && Settings.MapHelp.Value ? " It is the red cross on your map." : ""), 12f);
    }

    // ---- calling, on the host ----

    private static void Call(string who)
    {
        if (Peace.Book is not { Ally: >= 0 } book)
            return;
        var hours = Tribes.Hours;
        if (hours < book.NextCall)
        {
            Session.Tell(who, SayName, $"Your allies have to rest, {Math.Ceiling((book.NextCall - hours) / 24f):0} more day(s).");
            return;
        }

        var key = who == Session.Myself ? Tribes.HostKey : Session.KeyOf(who);
        var caller = Tribes.Everybody.Where(p => p.Key == key).Select(p => p.Location).FirstOrDefault();
        if (caller == null)
            return;
        var place = caller.transform.position;
        // Nobody hears it in a cave, and nobody could come there.
        if (!Wild.PlayersOutside().Any(p => Vector3.Distance(p, place) < 1f))
        {
            Session.Tell(who, SayName, "Your allies cannot hear you here.");
            return;
        }

        var sent = 0;
        while (sent < PeaceRules.Party && Send(place, 70f, 110f, book.Ally, hours + PeaceRules.PartyStays, true, sent) != null)
            sent++;
        if (sent == 0)
        {
            Session.Tell(who, SayName, "Your allies find no way to you here.");
            return;
        }

        book.NextCall = hours + PeaceRules.CallsEvery;
        Peace.Changed();
        Peace.Count.Called += sent;
        Peace.Note($"called by {(who == Session.Myself ? "the host" : "a guest")}, {sent} come");
        Everybody(HornName, PeaceNews.PackPlace(place.x, place.z));
        Everybody(SayName, $"The horn was heard: {sent} of your allies are on their way.");
    }

    /// <summary>Somebody new of a tribe who comes to this place.</summary>
    /// <param name="stays">Hours of the world when he goes away again, or is forgotten.</param>
    /// <returns>His number, null when there is no room.</returns>
    private static int? Send(Vector3 to, float least, float most, int tribe, float stays, bool ally, int kind)
    {
        for (var i = 0; i < 14; i++)
        {
            // Not before somebody's eyes, as long as there is another way.
            if (Wild.OnRing(to, least, most) is not { } place || (i < 9 && PlayerLocation.IsInPlayerView(place, 120f, 35f)))
                continue;
            if (Wild.Spawn(Peace.GuardKinds[kind % Peace.GuardKinds.Length], place) is not { } data)
                return null;
            data.SetDestination(to, false);
            Peace.Book.Sent(data.UniqueId, tribe, stays, ally);
            Peace.Changed();
            return data.UniqueId;
        }

        return null;
    }

    // ---- every few seconds, on the host ----

    public static void Update(float now)
    {
        var passed = _lastUpdate <= 0f ? 0f : Math.Min(now - _lastUpdate, 10f);
        _lastUpdate = now;
        if (Peace.Book is not { Ally: >= 0 } book)
            return;
        Lead(book, now);
        if (book.Plea != null)
            Decide(book, now, passed);
        else
            MayAsk(book);
    }

    /// <summary>Allies who came for the players stay close to them.</summary>
    private static void Lead(PeaceBook book, float now)
    {
        var guards = book.Guards;
        foreach (var id in Led.Keys.Where(id => !guards.Contains(id) || VailWorldSimulation.Instance().FindWorldActor(id) is not { } led || !led.IsLiving() || VailActorManager.FindActiveActor(led) == null).ToList())
            Free(id);
        if (guards.Count == 0)
            return;
        var players = Wild.PlayersOutside();
        if (players.Count == 0)
            return;
        foreach (var id in guards)
        {
            if (NextWalk.TryGetValue(id, out var next) && now < next)
                continue;
            if (VailWorldSimulation.Instance().FindWorldActor(id) is not { } data || !data.IsLiving())
                continue;
            var place = data.Position();
            var player = players.MinBy(p => Vector3.Distance(p, place));
            if (VailActorManager.FindActiveActor(data) is not { } body || body == null)
            {
                NextWalk[id] = now + GoalEvery;
                data.SetDestination(player, false);
                continue;
            }

            NextWalk[id] = now + 1f;
            place = body.transform.position;
            var distance = Vector3.Distance(place, player);
            // Too far away to be looked at by Peace he has no Kept yet, but he must come all the same.
            var kept = Peace.FriendOf(id);
            if (distance < WalksFrom || kept is { Helps: true } or { Hurt: true } || !Peace.IsCalm(body))
            {
                Free(id);
                continue;
            }

            if (Cannibals.Busy(body) || (Creatures.Holds(body) && !Led.ContainsKey(id)))
                continue;
            if (Led.TryAdd(id, body.Pointer))
                Creatures.Hold(body, (actor, group, _) => MayStop(id, actor, group));
            var goal = Wild.WayTo(place, player);
            if (Goals.TryGetValue(id, out var old) && Vector3.Distance(old, goal) < 6f && !Creatures.Stands(body))
                continue;
            Goals[id] = goal;
            NextWalk[id] = now + 3f;
            Peace.Count.Escorted++;
            Creatures.Walk(body, goal, distance > RunsFrom ? 5.5f : 2.5f, StopsAt, "peace");
        }
    }

    /// <summary>On his way he begins nothing of his own, except being hit or a fight with somebody who is no player.</summary>
    private static bool MayStop(int id, VailActor actor, Group group) =>
        actor.UniqueId != id || Creatures.IsUrgent(group) || Peace.FriendOf(id) is { Helps: true }
        || (actor.IsInCombatAwareState() && Creatures.About is { } about && !Tribes.IsPlayer(about.Pointer)) || Creatures.Refuse(actor, group, 1.5f);

    private static void Free(int id)
    {
        Goals.Remove(id);
        if (Led.Remove(id, out var body))
            Creatures.Free(body);
    }

    /// <summary>For tests: where those are who were sent.</summary>
    public static string Describe()
    {
        var players = Tribes.PlayerPlaces;
        if (Peace.Book is not { } book || players.Count == 0)
            return "";
        return string.Join(", ", book.Guards.Select(id =>
        {
            if (VailWorldSimulation.Instance().FindWorldActor(id) is not { } data || !data.IsLiving())
                return $"{id} dead";
            var body = VailActorManager.FindActiveActor(data);
            var place = body != null ? body.transform.position : data.Position();
            return FormattableString.Invariant($"{id} {players.Min(p => Vector3.Distance(p, place)):0} m, {(body == null ? "no body" : Creatures.WhyNot(body))}");
        }));
    }

    // ---- a camp asks for help ----

    private static List<Vector3> CampsOf(PeaceBook book) => book.Camps.Where(c => Tribes.TribeHere(c.X, c.Z) == book.Ally).Select(c => Wild.Ground(new Vector3(c.X, 0f, c.Z), 25f)).Where(p => p != null).Select(p => p.Value).ToList();

    private static void MayAsk(PeaceBook book)
    {
        var hours = Tribes.Hours;
        if (!Settings.AllyPleas.Value || hours < book.NextPlea || IslandEvents.Fights)
            return;
        // A world from before this was built.
        if (book.NextPlea <= 0f)
        {
            Later(book, PleaRules.FirstAfter);
            return;
        }

        var players = Wild.PlayersOutside();
        var enemy = book.EnemyOfAlly(hours);
        if (players.Count == 0 || enemy < 0)
            return;
        var camps = CampsOf(book);
        var chosen = PleaRules.Camp(camps.Select(c => players.Min(p => Vector3.Distance(p, c))).ToList());
        if (chosen < 0)
        {
            Later(book, 2f);
            return;
        }

        Ask(book, camps[chosen], enemy);
    }

    private static void Later(PeaceBook book, float hours)
    {
        book.NextPlea = Tribes.Hours + hours;
        Peace.Changed();
    }

    private static void Ask(PeaceBook book, Vector3 camp, int enemy)
    {
        book.Plea = new Plea(camp.x, camp.z, enemy, PleaRules.Waits, Array.Empty<int>());
        Peace.Changed();
        Peace.Count.Asked++;
        Peace.Note(FormattableString.Invariant($"the camp at {camp.x:0} {camp.z:0} asks for help against tribe {enemy}"));
        Peace.Publish();
        Everybody(AskName, PeaceNews.PackPlace(camp.x, camp.z));
    }

    private static void Decide(PeaceBook book, float now, float passed)
    {
        var plea = book.Plea with { Left = Math.Max(0f, book.Plea.Left - passed) };
        var camp = new Vector3(plea.X, 0f, plea.Z);
        camp.y = TerrainUtilities.GetTerrainHeight(camp);
        var players = Tribes.PlayerPlaces;
        var nearest = players.Count == 0 ? float.MaxValue : players.Min(p => Vector3.Distance(p, camp));
        if (!plea.Fights && nearest < PleaRules.BeginsWithin)
            plea = Begin(book, plea, camp, players.Count(p => Vector3.Distance(p, camp) < PleaRules.CameWithin));
        else if (plea.Fights)
            plea = plea with { Attackers = plea.Attackers.Where(id => Stands(id, camp, players)).ToList() };
        // Nobody left is not the same as nobody there yet.
        var fights = plea.Fights || book.Plea.Fights;
        book.Plea = plea;
        Peace.Changed();
        var end = PleaRules.Judge(fights, plea.Attackers.Count, plea.Left, nearest);
        if (end == PleaEnd.GoesOn)
        {
            if (fights && now >= _nextNudge)
            {
                _nextNudge = now + NudgeEvery;
                foreach (var id in plea.Attackers)
                    Drive(id);
            }

            return;
        }

        End(book, plea, camp, end, players);
    }

    private static Plea Begin(PeaceBook book, Plea plea, Vector3 camp, int players)
    {
        var hours = Tribes.Hours;
        var attackers = new List<int>();
        for (var i = 0; i < PleaRules.Attackers(players); i++)
        {
            if (Send(camp, 14f, 32f, plea.Enemy, hours + 48f, false, i) is { } id)
                attackers.Add(id);
        }

        if (attackers.Count == 0)
            return plea; // Tried again a moment later, until the time is over.
        for (var i = 0; i < PleaRules.Defenders; i++)
            Send(camp, 3f, 12f, book.Ally, hours + 3f, true, i);
        Peace.Note($"{attackers.Count} attack the camp");
        return plea with { Attackers = attackers, Left = PleaRules.FightLasts };
    }

    /// <summary>He lives and has not run away from the camp.</summary>
    private static bool Stands(int id, Vector3 camp, IReadOnlyList<Vector3> players)
    {
        if (VailWorldSimulation.Instance().FindWorldActor(id) is not { } data || !data.IsLiving())
            return false;
        var body = VailActorManager.FindActiveActor(data);
        var place = body != null ? body.transform.position : data.Position();
        return Vector3.Distance(place, camp) < PleaRules.GaveUp || players.Any(p => Vector3.Distance(p, place) < 40f);
    }

    /// <summary>He goes for whoever is nearest, an ally of the players or a player. Once he fights he decides himself.</summary>
    internal static void Drive(int id)
    {
        var data = VailWorldSimulation.Instance().FindWorldActor(id);
        var body = data == null ? null : VailActorManager.FindActiveActor(data);
        if (body == null || Cannibals.Busy(body) || Tribes.RunsHome(body))
            return;
        if (body.IsInCombatAwareState() && body._activeStimuli?.MonoStimuli is { } goal && goal != null)
            return;
        var place = body.transform.position;
        var targets = Peace.Allies.Where(a => Wild.HasBody(a.Actor, a.Id) && !a.Actor.IsDead() && a.Actor.ActorStimuli != null)
            .Select(a => (Stimuli: (MonoBehaviourStimuli)a.Actor.ActorStimuli, Distance: Vector3.Distance(a.Actor.transform.position, place)))
            .Concat(Tribes.Everybody.Select(p => (Stimuli: (MonoBehaviourStimuli)p.Stimuli, Distance: Vector3.Distance(p.Location.transform.position, place))))
            .Where(t => t.Distance < 70f).OrderBy(t => t.Distance).Take(1).ToList();
        if (targets.Count == 0)
            return;
        if (Wild.StatOf(body, "AngerStat") is { } anger && anger._currentValue < 80f)
            anger._currentValue = 80f;
        Cannibals.GoFor(body, targets[0].Stimuli, targets[0].Distance);
    }

    private static void End(PeaceBook book, Plea plea, Vector3 camp, PleaEnd end, IReadOnlyList<Vector3> players)
    {
        var (ally, hours) = (book.Ally, Tribes.Hours);
        book.Plea = null;
        Later(book, PleaRules.Every);
        Peace.Note($"the camp that asked for help: {end}");
        switch (end)
        {
            case PleaEnd.Helped:
                Peace.Count.Helped++;
                Peace.Did(ally, Deed.Helped);
                Everybody(SayName, "The camp of your allies is safe. They will not forget your help.");
                if (players.Count > 0)
                    Peace.Give(ally, players.MinBy(p => Vector3.Distance(p, camp)), camp, hours);
                break;
            case PleaEnd.Lost:
                Peace.Count.Lost++;
                Everybody(SayName, "The attackers took what they wanted from the camp of your allies. At least you came.");
                break;
            default:
                Peace.Count.Ignored++;
                Peace.Did(ally, Deed.Ignored);
                Everybody(SayName, "Nobody helped your allies. They trust you less now.");
                break;
        }

        // Those whom nobody sees go home. The others fight on or walk away.
        var world = VailWorldSimulation.Instance();
        foreach (var id in plea.Attackers)
        {
            if (world.FindWorldActor(id) is { } data && data.IsLiving() && VailActorManager.FindActiveActor(data) == null)
                world.RemoveActor(data);
        }

        Peace.Publish();
    }

    // ---- tests ----

    /// <returns>Null when it is no word of this class.</returns>
    public static string Test(string what)
    {
        switch (what)
        {
            // The whole way, as with the key. Works on a guest too.
            case "call":
                if (!HasAlly)
                    return "FAIL no ally";
                Blow();
                return "PASS the horn was blown";
            case "horn":
                return $"{(_registered && SoundTools.GetSound(Sound) != null ? "PASS" : "FAIL")} the horn {(_written ? "was made" : "was not made")}, {(_registered ? "" : "not ")}registered";
        }

        if (what is not ("plea" or "attack" or "beat" or "late") || BoltNetwork.isClient)
            return null;
        if (Peace.Book is not { Ally: >= 0 } book)
            return "FAIL no ally";
        var me = LocalPlayer.Transform.position;
        switch (what)
        {
            case "plea":
                // A camp 110 m away that needs help now, whatever the clock says.
                for (var i = 0; i < 20; i++)
                {
                    if (Wild.OnRing(me, 105f, 120f) is not { } place || book.EnemyOfAlly(Tribes.Hours) is not (>= 0 and var enemy))
                        continue;
                    Ask(book, place, enemy);
                    return FormattableString.Invariant($"PASS a camp at {place.x:0} {place.z:0}, {Vector3.Distance(place, me):0} m away");
                }

                return "FAIL no place, or the ally has no enemies";
            case "attack":
                // This player is suddenly at that camp.
                if (book.Plea is not { } plea || Wild.Ground(new Vector3(plea.X, 0f, plea.Z), 25f) is not { } camp)
                    return "FAIL no camp asks for help";
                LocalPlayer.Transform.position = camp + Vector3.up * 0.7f;
                return "PASS this player is in the camp";
            case "beat":
                var beaten = 0;
                foreach (var id in book.Plea?.Attackers ?? Array.Empty<int>())
                {
                    if (VailWorldSimulation.Instance().FindWorldActor(id) is not { } data || VailActorManager.FindActiveActor(data) is not { } body || body == null)
                        continue;
                    body.DamageActor(9999f, false);
                    beaten++;
                }

                return $"{(beaten > 0 ? "PASS" : "FAIL")} {beaten} attackers beaten";
            default:
                if (book.Plea is not { } waits)
                    return "FAIL no camp asks for help";
                book.Plea = waits with { Left = 1f };
                return "PASS the time is nearly over";
        }
    }
}
