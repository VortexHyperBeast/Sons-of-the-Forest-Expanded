using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Endnight.Utilities;
using HarmonyLib;
using Sons.Ai.Vail;
using Sons.Ai.Vail.StimuliTypes;
using Sons.Characters;
using Sons.StatSystem;
using Sons.Weapon;
using Sons.Wearable.Armour;
using SonsSdk;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// Cannibals get scared when they see a kill or strong armour. One of them runs home, and only if he gets there his tribe hears of it:
/// then fewer raids come, or larger ones when they also hate the players. Whoever stops him keeps it secret.
/// The host decides everything, the other PCs only show the news. The numbers are in <see cref="TribeRules"/>, what tribes know in <see cref="TribeBook"/>.
/// It works through the fear the game has itself, so it does not need <see cref="Cannibals"/> to be on.
/// </summary>
internal sealed class Tribes : IFeature
{
    private const string DataName = "tribes";
    private const string SharedName = "tribes";
    internal const string HostKey = "host";
    private const float LookEvery = 1f;
    private const float PlayersEvery = 3f;
    private const float SaveEvery = 5f;
    private const float Near = 70f; // Metres to a player, further away nobody is looked at.
    private const float Away = 55f;
    private const float SeesArmour = 25f;
    private const float Home = 45f;
    private const float FightsHere = 60f;
    private const float InSight = 30f;
    private const float Panic = 97f; // From 90 on the game lets them flee by itself.
    private const float LongestRun = 90f;
    private const float TellsAtHome = 30f;
    private const float NextRunner = 20f;
    private const int RunnersAtOnce = 2;
    private const int MostWatched = 24;
    private const int MostLines = 60;

    public static readonly Type[] GameTypes =
    {
        typeof(CannibalVillage), typeof(VailZoneBase), typeof(VailWorldEvents), typeof(VailWorldEventData.EventBase), typeof(VailWorldEventData.SearchPartyEvent), typeof(VailWorldEvents.RunningEvent),
        typeof(PlayerArmourSystem), typeof(ArmourPiece), typeof(PlayerLocation), typeof(PlayerStimuli), typeof(Stat), typeof(WorldSimActor),
    };

    private enum Way
    {
        Stays,
        Runs,
        /// <summary>Nobody sees him any more, the time until he is home runs down.</summary>
        OnTheWay,
        /// <summary>This is his village: he only has to live a little longer.</summary>
        IsHome,
    }

    private sealed class Player
    {
        public string Key;
        public PlayerLocation Location;
        public PlayerStimuli Stimuli;
        public Vector3 Position;
        public float Armour;
    }

    private sealed class Member
    {
        public int Id;
        public string Name;
        public VailActor Actor; // Null when he has no body now.
        public int Tribe;
        public Vector3 HomeIs;
        public bool Brute;
        public float Nerves;
        public Stat Fear;
        public Stat Anger;
        public Vector3 Position;
        public readonly HashSet<string> Judged = new();
        public float StrongestSeen; // Armour, and how likely he ran at the sight of it.
        public float RanAtMost;
        public readonly Dictionary<string, float> SawAt = new(); // When he last saw a player.
        public readonly Dictionary<string, Story> Stories = new();
        public Way Way;
        public bool Told; // The players were told that he runs.
        public float Since;
        public float SecondsLeft;
        public float PushedAt;
        public float PushedFrom;
        public bool HasStory => Stories.Count > 0;
    }

    private readonly record struct Kill(int Id, Vector3 Place, string Killer, bool Cruel, Habit How);

    private readonly record struct Hit(string Player, bool Fled, float At);

    /// <summary>For tests.</summary>
    internal sealed class Counts
    {
        public int Kills;
        public int Saw;
        public int Runs;
        public int Pushed;
        public int PushTook;
        public int GotAway;
        public int Arrived;
        public int Stopped;
        public int Refused;
        public int Allowed;
        public int Larger;
        /// <summary>Raids that grew because several players are there.</summary>
        public int ForPlayers;
        /// <summary>Both features moved the same one. Must stay 0.</summary>
        public int Quarrels;

        public override string ToString() => $"kills {Kills}, seen by {Saw}, ran {Runs} (pushed {Pushed}, game took {PushTook}), got away {GotAway}, came home {Arrived}, stopped {Stopped}, raids refused {Refused}, let through {Allowed}, made larger {Larger}, for several players {ForPlayers}, quarrels with the fight {Quarrels}";
    }

    private static readonly SafeMode Safe = new();
    private static readonly Dictionary<int, Member> Members = new();
    private static readonly HashSet<int> Runners = new();
    private static readonly List<Player> Players = new();
    private static readonly Queue<Kill> Kills = new();
    private static readonly Dictionary<int, Hit> Hits = new();
    private static readonly List<(int Family, Vector3 Place)> Villages = new();
    private static readonly HashSet<string> RefusedRaids = new();
    private static readonly Queue<string> Lines = new();
    private static readonly Dictionary<int, float> Ratings = new();
    private static TribeBook _book;
    private static WorldData _readFrom;
    private static bool _patched;
    private static bool _raidsPatched;
    private static readonly HookMeter Hooked = new();
    private static float _nextRunner;
    private static float _bestRating;
    private static bool _changed;

    private readonly Queue<Member> _todo = new();
    private float _nextLook;
    private float _nextPlayers;
    private float _nextSave;
    private float _lastLook;
    private PlayerArmourSystem _armour;
    private bool _soughtArmour;
    private readonly NewsReader _heard = new();

    public string Name => "tribes";
    public string Doing { get; private set; } = "";
    private static Counts Count { get; set; } = new();
    private static bool Watching { get; set; }
    /// <summary>For tests: whatever may happen by chance happens, the way home is short, and in a village they run too.</summary>
    private static bool Certain { get; set; }
    private static (int Id, string Player) LastKiller;
    /// <summary>Who raids right now, null when the raid did not ask <see cref="BeforeRaid"/>.</summary>
    private static int? _raiding;
    private static bool Usable => _patched && !Safe.Off && Settings.Tribes.Value && Session.Ready && !BoltNetwork.isClient && PlayerView.IsThere;
    internal static float Hours => VailWorldSimulation.Instance().TimeInHours;

    public HookMeter Hooks => Hooked;

    public static void Patch(HarmonyLib.Harmony harmony)
    {
        HarmonyMethod Mine(string name) => new(typeof(Tribes).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static));
        MethodBase Of(Type type, string name) => AccessTools.Method(type, name) ?? throw new MissingMethodException(type.Name, name);
        try
        {
            harmony.Patch(Of(typeof(VailActor), nameof(VailActor.ServerProcessImpact)), Mine(nameof(BeforeHit)));
            harmony.Patch(Of(typeof(VailWorldSimulation), nameof(VailWorldSimulation.OnActorDied)), postfix: Mine(nameof(AfterDeath)));
            _patched = true;
            harmony.Patch(Of(typeof(VailWorldEvents), nameof(VailWorldEvents.RunEvent)), Mine(nameof(BeforeRaid)));
            harmony.Patch(Of(typeof(VailWorldEvents), nameof(VailWorldEvents.CreateSearchParty)), Mine(nameof(BeforeParty)), finalizer: Mine(nameof(AfterParty)));
            _raidsPatched = true;
        }
        catch (Exception e)
        {
            CoreLog.Fail($"tribes: {(_patched ? "raids " : "")}stay as in the game: {e}");
        }
    }

    /// <summary>
    /// True from the moment he runs until he is home: only this feature moves him then, nobody sends him back into the fight.
    /// The other way round <see cref="Cannibals.FetchesHelp"/> keeps whoever runs off for help from being chosen here.
    /// </summary>
    internal static bool RunsHome(VailActor actor) => Runners.Count > 0 && Runners.Contains(actor.UniqueId);

    /// <summary>Called whenever the fight moves somebody.</summary>
    internal static void Moved(VailActor actor)
    {
        if (!RunsHome(actor))
            return;
        Count.Quarrels++;
        Note($"{actor.TypeId} {actor.UniqueId} runs home, but the fight moved him too");
    }

    public bool Prepare()
    {
        if (!Session.Ready || !PlayerView.MayPrepare)
            return false;
        if (BoltNetwork.isClient)
            return true;
        Read();
        FindPlayers();
        ReadArmour();
        // Every step once, with whoever is there, so that nothing is new in a fight. Nobody is changed.
        Hits[-1] = new Hit(HostKey, false, 0f); // Searching is only compiled when there is something to search.
        ForgetHits(100f);
        foreach (var actor in VailActorManager.GetActiveActors())
        {
            if (actor == null || actor.IsDead())
                continue;
            var member = Make(actor);
            foreach (var player in Players)
                _ = (LooksFor(member, player, 0f), Notices(member, player, 0f, 0f), GroupOpinion(member.Position), player.Location.transform.position);
            _ = (actor.IsSleeping(), VailWorldSimulation.Instance().FindWorldActor(member.Id));
            break;
        }

        CoreLog.Info($"tribes: {Villages.Count} villages in {_book?.Count ?? 0} tribes, raids patched {_raidsPatched}");
        return true;
    }

    public void Reset()
    {
        Safe.Reset();
        Members.Clear();
        Runners.Clear();
        Players.Clear();
        Kills.Clear();
        Hits.Clear();
        Villages.Clear();
        RefusedRaids.Clear();
        Lines.Clear();
        Ratings.Clear();
        _todo.Clear();
        _book = null;
        _readFrom = null;
        _armour = null;
        _soughtArmour = false;
        _heard.Reset();
        _changed = false;
        _raiding = null;
        RaidAt = 0f;
        _nextRunner = _nextLook = _nextPlayers = _nextSave = _lastLook = _bestRating = 0f;
        Count = new Counts();
        Watching = Certain = false;
    }

    public void Update(float now)
    {
        if (Session.Ready && PlayerView.IsThere)
            ShowNews();
        if (!Usable)
        {
            if (Members.Count > 0)
            {
                Members.Clear();
                Runners.Clear();
                _todo.Clear();
            }

            return;
        }

        if (Time.timeScale == 0f)
        {
            _lastLook = now;
            return;
        }

        if (Worlds.Data != _readFrom || _book == null)
        {
            Doing = "reading";
            Read();
        }
        else if (Kills.Count > 0)
        {
            Doing = "a kill";
            Seen(Kills.Dequeue(), now);
        }
        else if (_todo.Count > 0)
        {
            Doing = "one of them";
            var member = _todo.Dequeue();
            if (HasBody(member) && Members.ContainsKey(member.Id))
                Refresh(member, now);
        }
        else if (now >= _nextLook)
        {
            _nextLook = now + LookEvery;
            Doing = "who is near";
            Look(now);
        }
        else if (now >= _nextPlayers)
        {
            _nextPlayers = now + PlayersEvery;
            Doing = "armour";
            ReadArmour();
        }
        else if (now >= _nextSave && _changed)
        {
            _nextSave = now + SaveEvery;
            Doing = "saving";
            Write();
        }
    }

    // ---- for Peace ----

    /// <summary>Null while the tribes are off or not read yet.</summary>
    internal static TribeBook Book => Usable && _readFrom == Worlds.Data ? _book : null;
    internal static IEnumerable<(VailActor Actor, int Id, int Tribe)> NearPeople => Members.Values.Where(HasBody).Select(m => (m.Actor, m.Id, m.Tribe));
    internal static IEnumerable<(Vector3 Place, int Tribe)> Camps => Villages.Select(v => (v.Place, _book.TribeAt(v.Place.x, v.Place.z)));
    /// <summary>Villages under the open sky in which people of this tribe live, or lived.</summary>
    internal static List<CannibalVillage> HomesOf(int tribe)
    {
        var homes = new List<CannibalVillage>();
        foreach (var zone in VailWorldSimulation.Instance()._vailZoneBases)
        {
            var village = zone == null ? null : zone.TryCast<CannibalVillage>();
            // Creepy ones are caves full of other enemies.
            if (village != null && village.GetFamilyId() != 0 && !village.IsCreepy && TribeHere(village.GetCenterPosition()) == tribe)
                homes.Add(village);
        }

        return homes;
    }

    /// <summary>The tribe of the nearest village, as for everybody who lives here: close to a border the middle of another tribe can be nearer.</summary>
    internal static int TribeHere(float x, float z) => TribeHere(new Vector3(x, 0f, z));
    /// <summary>Seen from above, because a camp is remembered without its height.</summary>
    private static Vector3 HomeNear(Vector3 place) => Villages.Count == 0 ? place : Villages.MinBy(v => Flat(v.Place, place)).Place;
    private static float Flat(Vector3 a, Vector3 b) => Tactics.Distance(a.x, a.z, b.x, b.z);

    internal static int TribeHere(Vector3 place)
    {
        if (_book == null)
            return -1;
        var home = HomeNear(place);
        return _book.TribeAt(home.x, home.z);
    }

    internal static IReadOnlyList<Vector3> PlayerPlaces => Players.Where(p => p.Location != null).Select(p => p.Location.transform.position).ToList();
    /// <summary>What the tribe thinks of all players together, 0 to 100.</summary>
    internal static float HatredOf(int tribe) => GroupOpinion(tribe).Hatred;
    /// <summary>Everybody who plays, by the key that stays the same.</summary>
    internal static IEnumerable<(string Key, PlayerLocation Location, PlayerStimuli Stimuli)> Everybody => Players.Where(p => p.Location != null && p.Stimuli != null).Select(p => (p.Key, p.Location, p.Stimuli));
    internal static bool ByChance(float chance) => Roll(chance);

    /// <summary>The player who hit him last, null when nobody did.</summary>
    internal static string KillerOf(int id) => LastKiller.Id == id ? LastKiller.Player : null;

    internal static void Joins(int id, int tribe)
    {
        if (Members.TryGetValue(id, out var member))
            member.Tribe = tribe;
    }

    /// <summary>-1 when he belongs to nobody known.</summary>
    internal static int TribeOf(int id) => Members.TryGetValue(id, out var member) ? member.Tribe : -1;

    internal static bool IsPlayer(IntPtr stimuli)
    {
        foreach (var player in Players)
        {
            if (player.Stimuli != null && player.Stimuli.Pointer == stimuli)
                return true;
        }

        return false;
    }

    internal static void Hates(int tribe, string player)
    {
        if (player == null || tribe < 0 || _book == null)
            return;
        _book.Set(tribe, player, _book.Of(tribe, player, Hours) with { Hatred = 100f }, Hours);
        _changed = true;
    }

    /// <summary>A siege was beaten: the fear is large, and the hatred no longer enough for the next one.</summary>
    internal static void Fears(int tribe)
    {
        if (tribe < 0 || _book == null)
            return;
        foreach (var player in Players)
        {
            var now = _book.Of(tribe, player.Key, Hours);
            _book.Set(tribe, player.Key, new Opinion(Math.Max(80f, now.Fear), Math.Min(20f, now.Hatred)), Hours);
        }

        _changed = true;
    }

    /// <summary>When the game last sent a raid, 0 for never.</summary>
    internal static float RaidAt { get; private set; }

    // ---- the world ----

    private static void Read()
    {
        _readFrom = Worlds.Data;
        Members.Clear();
        Runners.Clear();
        Villages.Clear();
        foreach (var zone in VailWorldSimulation.Instance()._vailZoneBases)
        {
            var village = zone == null ? null : zone.TryCast<CannibalVillage>();
            if (village != null)
                Villages.Add((village.GetFamilyId(), village.GetCenterPosition()));
        }

        var text = Worlds.Data.Parts.GetValueOrDefault(DataName);
        _book = TribeBook.Load(text, out var onTheWay);
        if (_book == null)
        {
            if (!string.IsNullOrEmpty(text))
                CoreLog.Fail("tribes: what they knew could not be read, they begin anew");
            _book = TribeBook.Make(Villages.Select(v => (v.Place.x, v.Place.z)).ToList());
        }

        foreach (var messenger in onTheWay.Where(m => m.Tribe >= 0 && m.Tribe < _book.Count))
        {
            var member = new Member { Id = messenger.Id, Name = $"messenger {messenger.Id}", Tribe = messenger.Tribe, Way = Way.OnTheWay, SecondsLeft = messenger.SecondsLeft };
            foreach (var (player, story) in messenger.Stories)
                member.Stories[player] = story;
            Members[member.Id] = member;
        }
    }

    private static string Text() => _book.Save(Members.Values.Where(m => m.HasStory && m.Way is Way.OnTheWay or Way.IsHome).Select(m => new Messenger(m.Id, m.Tribe, m.SecondsLeft, m.Stories)));

    private static void Write()
    {
        Worlds.Data.Parts[DataName] = Text();
        // The time of whoever is on the way goes on.
        _changed = Members.Values.Any(m => m.Way is Way.OnTheWay or Way.IsHome);
    }

    private static void FindPlayers()
    {
        foreach (var gone in Players.Where(p => p.Location == null || p.Stimuli == null).ToList())
            Players.Remove(gone);
        foreach (var location in PlayerLocation._players)
        {
            if (location == null || Players.Any(p => p.Location.Pointer == location.Pointer))
                continue;
            var stimuli = location.GetComponentInChildren<PlayerStimuli>(true);
            if (stimuli == null)
                stimuli = location.transform.root.GetComponentInChildren<PlayerStimuli>(true);
            if (stimuli != null && KeyOf(location) is { } key)
                Players.Add(new Player { Key = key, Location = location, Stimuli = stimuli });
        }

        foreach (var player in Players)
            player.Position = player.Location.transform.position;
    }

    /// <summary>The same player has the same key next time. No account is written into the world, only a hash of it.</summary>
    /// <returns>Null while the player is still joining.</returns>
    internal static string KeyOf(PlayerLocation location)
    {
        if (!BoltNetwork.isRunning)
            return HostKey;
        var entity = location.GetComponentInParent<BoltEntity>();
        if (entity == null || !entity.isAttached)
            return null;
        if (entity.isOwner)
            return HostKey;
        var connection = entity.source;
        if (connection == null)
            return null;
        return Session.KeyOf(Session.SteamIdOf(connection));
    }

    // ---- armour ----

    /// <summary>It knows what each piece is worth. On a dedicated server only the original of the player has it, if the server loads that at all.</summary>
    private PlayerArmourSystem FindArmour()
    {
        if (!Server.IsDedicated)
            return LocalPlayer.GameObject.GetComponentInChildren<PlayerArmourSystem>(true);
        if (_soughtArmour || Players.Count == 0)
            return null;
        _soughtArmour = true; // It looks through everything, so once.
        var found = Resources.FindObjectsOfTypeAll<PlayerArmourSystem>().FirstOrDefault(a => a != null && a._armourPieces is { Count: > 0 });
        if (found == null)
            CoreLog.Info("tribes: the server does not know what armour is worth, nobody is afraid of it");
        return found;
    }

    private void ReadArmour()
    {
        if (_armour == null)
            _armour = FindArmour();
        if (_armour == null)
            return;
        if (_bestRating <= 0f)
        {
            foreach (var piece in _armour._armourPieces)
            {
                if (piece == null)
                    continue;
                Ratings[piece.ItemId] = piece.ArmourRating;
                _bestRating = Math.Max(_bestRating, piece.ArmourRating);
            }
        }

        foreach (var player in Players)
        {
            if (player.Location == null)
                continue;
            if (player.Key == HostKey)
            {
                player.Armour = Strength(_armour.GetCurrentArmourIds());
                continue;
            }

            var entity = player.Location.GetComponentInParent<BoltEntity>();
            if (entity == null || !entity.isAttached || !entity.StateIs<IPlayerState>())
                continue;
            var ids = entity.GetState<IPlayerState>().PlayerArmourIds;
            var worn = new int[ids.Length];
            for (var i = 0; i < worn.Length; i++)
                worn[i] = ids[i];
            player.Armour = Strength(worn);
        }
    }

    /// <summary>1 = the best armour the game has, everywhere.</summary>
    private static float Strength(IReadOnlyList<int> worn)
    {
        if (worn == null || worn.Count == 0 || _bestRating <= 0f)
            return 0f;
        var sum = 0f;
        for (var i = 0; i < worn.Count; i++)
            sum += Ratings.GetValueOrDefault(worn[i]);
        return Math.Clamp(sum / (_bestRating * worn.Count), 0f, 1f);
    }

    // ---- who is near ----

    private void Look(float now)
    {
        var passed = _lastLook == 0f ? 0f : Math.Min(now - _lastLook, 5f);
        _lastLook = now;
        FindPlayers();
        ForgetHits(now);
        foreach (var actor in VailActorManager.GetActiveActors())
        {
            if (actor == null || actor.ClassId != VailActorClassId.Cannibal || IsMuddy(actor.TypeId) || actor.IsDead())
                continue;
            if (Members.TryGetValue(actor.UniqueId, out var known))
            {
                if (known.Actor == null || known.Actor.Pointer != actor.Pointer)
                    Embody(known, actor);
                continue;
            }

            if (Members.Values.Count(HasBody) >= MostWatched)
                continue;
            var place = actor.transform.position;
            if (!Players.Any(p => Vector3.Distance(p.Position, place) < Near))
                continue;
            var member = Make(actor);
            Members[member.Id] = member;
            Remember(member);
        }

        foreach (var member in Members.Values.ToList())
        {
            if (HasBody(member))
            {
                _todo.Enqueue(member);
            }
            else if (member.Actor != null || member.Way is Way.Stays or Way.Runs)
            {
                // The game took his body away because nobody is near.
                var sent = member.Actor != null || member.Way == Way.Runs;
                member.Actor = null;
                if (!member.HasStory)
                {
                    Forget(member);
                    continue;
                }

                if (member.Way is Way.Stays or Way.Runs)
                    GetsAway(member);
                if (sent)
                    WalkHome(member);
            }

            if (member.Way is Way.OnTheWay or Way.IsHome)
            {
                member.SecondsLeft -= Certain ? passed * 10f : passed;
                if (member.SecondsLeft <= 0f)
                    Arrives(member);
            }
        }
    }

    private static void ForgetHits(float now)
    {
        foreach (var old in Hits.Where(h => now - h.Value.At > 60f).Select(h => h.Key).ToList())
            Hits.Remove(old);
    }

    private static bool IsMuddy(VailActorTypeId type) => type is VailActorTypeId.MuddyMale or VailActorTypeId.MuddyFemale;

    /// <summary>Bodies are used again for somebody else, so the number must fit too.</summary>
    private static bool HasBody(Member member) => member.Actor != null && member.Actor.isActiveAndEnabled && member.Actor.UniqueId == member.Id;

    private static Member Make(VailActor actor)
    {
        var place = actor.transform.position;
        var home = Villages.Count == 0 ? place : Villages.FirstOrDefault(v => v.Family != 0 && v.Family == actor.FamilyId, Villages.MinBy(v => Flat(v.Place, place))).Place;
        var member = new Member
        {
            Id = actor.UniqueId, Name = $"{actor.TypeId} {actor.UniqueId}", HomeIs = home, Tribe = Peace.TribeOf(actor.UniqueId) ?? _book?.TribeAt(home.x, home.z) ?? -1, Brute = GunRules.IsBig(actor.TypeId.ToString()),
        };
        Embody(member, actor);
        return member;
    }

    private static void Embody(Member member, VailActor actor)
    {
        member.Actor = actor;
        member.Position = actor.transform.position;
        if (member.HomeIs == Vector3.zero)
        {
            // Read from the world.
            member.HomeIs = HomeNear(member.Position);
            member.Brute = GunRules.IsBig(actor.TypeId.ToString());
        }

        var cowardice = 50f;
        var stats = actor.GetStatsManager()?.GetStatsManager()?.Stats;
        if (stats != null)
        {
            foreach (var stat in stats)
            {
                if (stat == null)
                    continue;
                var name = stat._statName;
                if (string.IsNullOrEmpty(name))
                    name = stat.GetName() ?? "";
                if (name == "FearStat")
                    member.Fear = stat;
                else if (name == "AngerStat")
                    member.Anger = stat;
                else if (name.StartsWith("Cowardice"))
                    cowardice = stat._currentValue;
            }
        }

        member.Nerves = TribeRules.Nerves(member.Brute, cowardice);
    }

    private static void Raise(Stat stat, float by)
    {
        if (stat != null && by > 0f)
            stat._currentValue = Math.Clamp(stat._currentValue + by, 0f, 100f);
    }

    /// <summary>He knows what his tribe knows.</summary>
    private static void Remember(Member member)
    {
        if (Peace.IsAtPeace(member.Tribe))
            return;
        var opinion = GroupOpinion(member.Tribe);
        var fear = TribeRules.ScaredByStories(opinion.Fear, opinion.Hatred, member.Nerves);
        var anger = TribeRules.AngryByStories(opinion.Hatred);
        Raise(member.Fear, fear);
        Raise(member.Anger, anger);
        if (fear > 0f || anger > 0f)
            Note(FormattableString.Invariant($"{member.Name} knows the stories of the {_book.NameOf(member.Tribe)}: fear +{fear:0}, anger +{anger:0}"));
    }

    private static Opinion GroupOpinion(int tribe) => _book == null || tribe < 0 ? default : _book.OfAll(tribe, Players.Select(p => p.Key).Distinct().ToList(), Hours);

    private static Opinion GroupOpinion(Vector3 place) => GroupOpinion(_book?.TribeAt(place.x, place.z) ?? -1);

    // ---- one of them ----

    private static bool Sees(Member member, Player player) => player.Stimuli != null && member.Actor.CanSeeCached(player.Stimuli);

    private static bool LooksFor(Member member, Player player, float now)
    {
        if (!Sees(member, player))
            return false;
        member.SawAt[player.Key] = now;
        return true;
    }

    private static bool Notices(Member member, Player killer, float distance, float now) =>
        TribeRules.Notices(distance, Sees(member, killer), member.SawAt.TryGetValue(killer.Key, out var at) ? now - at : float.MaxValue, member.Actor.IsInCombatAwareState());

    private static bool Alone(Member member) => !Members.Values.Any(m => m != member && m.Way != Way.Runs && HasBody(m) && Vector3.Distance(m.Position, member.Position) < InSight);

    /// <summary>A big one close by gives the others courage.</summary>
    private static bool Rallied(Member member) => !member.Brute && Members.Values.Any(m => m != member && m.Brute && HasBody(m) && Vector3.Distance(m.Position, member.Position) < 20f);

    private static float Distance(Member member) => Players.Count == 0 ? float.MaxValue : Players.Min(p => Vector3.Distance(p.Position, member.Position));

    private static bool Roll(float chance) => chance > 0f && (Certain || UnityEngine.Random.value < chance);

    private static void Refresh(Member member, float now)
    {
        if (member.Actor.IsDead())
        {
            Forget(member);
            return;
        }

        member.Position = member.Actor.transform.position;
        var distance = Distance(member);
        switch (member.Way)
        {
            case Way.Runs:
                Run(member, distance, now);
                return;
            case Way.OnTheWay when distance < Away * 0.7f && !Runners.Contains(member.Id):
                // He only was far off for a while, he was not running home.
                member.Way = Way.Stays;
                break;
            case Way.OnTheWay when distance < Away * 0.7f:
                // The players found him again: he can still be stopped.
                Note($"{member.Name} was caught up with");
                StartsRunning(member, now);
                return;
            case Way.Stays:
                if (member.HasStory && distance > Away && !Cannibals.FetchesHelp(member.Actor))
                    GetsAway(member);
                break;
        }

        // Who knows of a player still notices a kill while his back is turned.
        if (distance < TribeRules.Witnesses)
        {
            foreach (var player in Players)
                LooksFor(member, player, now);
        }

        if (member.Way != Way.Stays || distance > SeesArmour || Peace.IsAtPeace(member.Tribe) || Cannibals.FetchesHelp(member.Actor))
            return;
        foreach (var player in Players)
        {
            if (member.Judged.Contains(player.Key) || Vector3.Distance(player.Position, member.Position) > SeesArmour || !Sees(member, player))
                continue;
            member.Judged.Add(player.Key);
            Judge(member, player, now);
            return;
        }
    }

    /// <summary>The first look at a player.</summary>
    private static void Judge(Member member, Player player, float now)
    {
        var opinion = _book.Of(member.Tribe, player.Key, Hours);
        var scared = TribeRules.ScaredByMoreArmour(player.Armour, member.StrongestSeen, member.Nerves, Rallied(member));
        member.StrongestSeen = Math.Max(member.StrongestSeen, player.Armour);
        if (scared > 0f)
        {
            StoryOf(member, player.Key).Armour = Math.Max(StoryOf(member, player.Key).Armour, player.Armour);
            if (member.Brute)
                Raise(member.Anger, 15f); // Big ones take it as a challenge.
            Raise(member.Fear, scared);
        }

        var alone = Alone(member);
        var chance = TribeRules.RunsOnSight(player.Armour, opinion.Fear, opinion.Hatred, alone, member.Brute);
        var runs = Roll(TribeRules.RunsAfterAll(chance, member.RanAtMost));
        member.RanAtMost = Math.Max(member.RanAtMost, chance);
        if (scared > 0f || opinion.Mood != Mood.Calm)
            Note(FormattableString.Invariant($"{member.Name} sees a player: armour {player.Armour * 100f:0} %, fear +{scared:0}, his tribe is {opinion.Mood}, alone {alone}, runs {runs}"));
        if (runs)
            StartsRunning(member, now);
    }

    private static Story StoryOf(Member member, string player)
    {
        if (!member.Stories.TryGetValue(player, out var story))
            member.Stories[player] = story = new Story();
        return story;
    }

    private static void Seen(Kill kill, float now)
    {
        Count.Kills++;
        var killer = Players.FirstOrDefault(p => p.Key == kill.Killer);
        if (killer == null || killer.Stimuli == null)
            return;
        var atHome = Villages.Any(v => Vector3.Distance(v.Place, kill.Place) < Home);
        var saw = new List<Member>();
        var fighting = Players.Count(p => Vector3.Distance(p.Position, kill.Place) < FightsHere);
        foreach (var member in Members.Values)
        {
            if (member.Id == kill.Id || !HasBody(member) || member.Actor.IsDead() || member.Actor.IsSleeping())
                continue;
            if (Peace.IsAtPeace(member.Tribe))
                continue; // The players fight others, which does not scare friends.
            // Where he is now, the last look at him can be a second old.
            var distance = Vector3.Distance(member.Actor.transform.position, kill.Place);
            if (distance > TribeRules.Witnesses)
                continue;
            if (!Notices(member, killer, distance, now))
            {
                Note(FormattableString.Invariant($"{member.Name} did not notice the kill, {distance:0} m away, state {member.Actor.GetState()?._name}"));
                continue;
            }

            var story = StoryOf(member, killer.Key);
            story.Kills++;
            story.Cruel += kill.Cruel ? 1 : 0;
            story.AtHome += atHome ? 1 : 0;
            var scared = TribeRules.ScaredByKill(member.Nerves, Rallied(member), kill.Cruel, fighting);
            Raise(member.Fear, scared);
            Note(FormattableString.Invariant($"{member.Name} saw a kill{(kill.Cruel ? " of somebody who fled" : "")}{(atHome ? " in the village" : "")}: fear +{scared:0} = {member.Fear?._currentValue ?? -1f:0}"));
            saw.Add(member);
        }

        Count.Saw += saw.Count;
        foreach (var tribe in saw.Select(m => m.Tribe).Distinct())
            Hunters.Saw(tribe, kill.How);
        foreach (var member in saw.Where(m => !Certain && m.Way == Way.Stays && Vector3.Distance(m.Position, m.HomeIs) < Home))
        {
            member.Way = Way.IsHome;
            member.SecondsLeft = TellsAtHome;
            _changed = true;
        }

        if (now < _nextRunner || Members.Values.Count(m => m.Way == Way.Runs) >= RunnersAtOnce)
            return;
        var runner = saw.Where(m => m.Way == Way.Stays && !m.Brute && !Cannibals.FetchesHelp(m.Actor)).MaxBy(m => (m.Fear?._currentValue ?? 0f) + 20f * m.Nerves);
        if (runner == null)
            return;
        var seen = runner.Stories[killer.Key];
        if (Roll(TribeRules.RunsAfterKill(seen.Kills, killer.Armour, Alone(runner), runner.Brute)))
            StartsRunning(runner, now);
    }

    // ---- the way home ----

    private static void StartsRunning(Member member, float now)
    {
        member.Way = Way.Runs;
        member.Since = member.PushedAt = now;
        member.PushedFrom = Distance(member);
        Runners.Add(member.Id);
        _nextRunner = now + (Certain ? 0f : NextRunner);
        Count.Runs++;
        Note(FormattableString.Invariant($"{member.Name} runs home to the {_book.NameOf(member.Tribe)}, {Vector3.Distance(member.Position, member.HomeIs):0} m"));
        if (Cannibals.FetchesHelp(member.Actor))
            Count.Quarrels++;
        Cannibals.LetGo(member.Actor);
        Fears(member);
        Push(member, now);
        if (member.Told || !member.Stories.Values.Any(s => s.Kills > 0))
            return;
        member.Told = true;
        Tell("One of them runs home to warn his tribe.");
    }

    /// <summary>With this much fear the game itself lets him flee and not fight.</summary>
    private static void Fears(Member member)
    {
        if (member.Fear is { } fear && fear._currentValue < Panic)
            fear._currentValue = Panic;
        if (member.Anger is { } anger && anger._currentValue > 20f)
            anger._currentValue = 20f;
    }

    private static void Push(Member member, float now)
    {
        member.PushedAt = now;
        member.PushedFrom = Distance(member);
        if (Players.MinBy(p => Vector3.Distance(p.Position, member.Position)) is not { } from)
            return;
        Count.Pushed++;
        var took = Cannibals.RunAway(member.Actor, from.Stimuli);
        Orders.Told(member.Actor, "tribes", took ? "run home" : "run home, refused");
        if (took)
            Count.PushTook++;
    }

    private static void Run(Member member, float distance, float now)
    {
        if (distance > Away)
        {
            GetsAway(member);
            return;
        }

        if (now - member.Since > LongestRun)
        {
            member.Way = Way.Stays;
            Runners.Remove(member.Id);
            Note($"{member.Name} does not get away and stops running");
            return;
        }

        Fears(member);
        if (now - member.PushedAt < 4f)
            return;
        if (distance < member.PushedFrom + 4f)
            Push(member, now);
        else
            (member.PushedAt, member.PushedFrom) = (now, distance);
    }

    private static void GetsAway(Member member)
    {
        member.Way = Way.OnTheWay;
        member.SecondsLeft = TribeRules.SecondsToGetHome(Vector3.Distance(member.Position, member.HomeIs));
        _changed = true;
        Count.GotAway++;
        Note(FormattableString.Invariant($"{member.Name} got away, home in {member.SecondsLeft:0} s"));
    }

    /// <summary>Without a body he is only a point on the map. The game moves it, so whoever looks finds him on his way.</summary>
    private static void WalkHome(Member member)
    {
        var data = VailWorldSimulation.Instance().FindWorldActor(member.Id);
        if (data != null && data.IsLiving() && data.IsOutside())
            data.SetDestination(member.HomeIs, false);
    }

    private static void Arrives(Member member)
    {
        var data = VailWorldSimulation.Instance().FindWorldActor(member.Id);
        if (data != null && data.IsDead())
        {
            Forget(member);
            return;
        }

        Count.Arrived++;
        var before = GroupOpinion(member.Tribe).Mood;
        foreach (var (player, story) in member.Stories)
        {
            var opinion = _book.Tell(member.Tribe, player, story, Hours);
            Peace.Learned(member.Tribe, story);
            Note(FormattableString.Invariant($"{member.Name} told the {_book.NameOf(member.Tribe)}: {story.Kills} kills, {story.Cruel} cruel, {story.AtHome} at home, armour {story.Armour * 100f:0} %: fear {opinion.Fear:0}, hatred {opinion.Hatred:0}, {opinion.Mood}"));
        }

        var kills = member.Stories.Values.Any(s => s.Kills > 0);
        member.Stories.Clear();
        member.Way = Way.Stays;
        Runners.Remove(member.Id);
        member.Told = false;
        if (!HasBody(member))
            Forget(member);
        Write();
        var after = GroupOpinion(member.Tribe).Mood;
        if (kills || after != before)
        {
            Tell($"The tribe in the {_book.NameOf(member.Tribe)} has heard of you. " + after switch
            {
                Mood.Afraid => "They are afraid.",
                Mood.Hateful => "They hate you.",
                Mood.AfraidAndHateful => "They are afraid, and they hate you.",
                _ => "They are not impressed yet.",
            });
        }
    }

    private static void Forget(Member member)
    {
        Members.Remove(member.Id);
        Runners.Remove(member.Id);
    }

    // ---- what the game tells us ----

    /// <summary>Who hurt him last, and did he run away then?</summary>
    private static void BeforeHit(VailActor __instance, MonoBehaviourStimuli sourceStimuli, bool fromPlayer)
    {
        if (!fromPlayer || !Usable || __instance.ClassId != VailActorClassId.Cannibal)
            return;
        var start = HookMeter.Begin();
        try
        {
            var id = __instance.UniqueId;
            Player by = null;
            if (sourceStimuli != null)
                by = Players.FirstOrDefault(p => p.Stimuli != null && p.Stimuli.Pointer == sourceStimuli.Pointer) ?? NearestTo(sourceStimuli.transform.position);
            by ??= NearestTo(__instance.transform.position);
            if (by != null)
            {
                Hits[id] = new Hit(by.Key, Runners.Contains(id), Time.realtimeSinceStartup);
                Peace.Hurt(__instance, by.Key);
            }
        }
        catch (Exception e)
        {
            Failed(e);
        }

        Hooked.End(start);
    }

    private static Player NearestTo(Vector3 place) => Players.MinBy(p => Vector3.Distance(p.Position, place));

    private static void AfterDeath(WorldSimActor deadActor, bool killedByPlayer)
    {
        if (!Usable || deadActor == null || deadActor.ClassId != VailActorClassId.Cannibal || IsMuddy(deadActor.TypeId))
            return;
        var start = HookMeter.Begin();
        try
        {
            var id = deadActor.UniqueId;
            var ran = Runners.Contains(id);
            if (Members.TryGetValue(id, out var member))
            {
                Forget(member);
                if (member.HasStory && (member.Told || member.Way != Way.Stays))
                {
                    Count.Stopped++;
                    _changed = true;
                    Note($"{member.Name} died with his news ({member.Way})");
                    if (member.Told)
                        Tell("He did not get home. His tribe learns nothing from him.");
                }
            }

            if (killedByPlayer)
            {
                var place = deadActor.Position();
                var hit = Hits.Remove(id, out var last) ? last : new Hit(NearestTo(place)?.Key, ran, 0f);
                LastKiller = (id, hit.Player);
                if (hit.Player != null)
                    Kills.Enqueue(new Kill(id, place, hit.Player, ran || hit.Fled, HowKilled(hit, place)));
            }
        }
        catch (Exception e)
        {
            Failed(e);
        }

        Hooked.End(start);
    }

    /// <summary>A shot, a blow, or a trap when no player hit him.</summary>
    private static Habit HowKilled(Hit hit, Vector3 place) => hit.At <= 0f ? Habit.Traps :
        Players.FirstOrDefault(p => p.Key == hit.Player) is { } by && Vector3.Distance(by.Position, place) > HunterRules.FarKill ? Habit.FromAfar : Habit.UpClose;

    private static void Failed(Exception e)
    {
        CoreLog.Fail($"tribes: {e}");
        if (Safe.Error(Time.realtimeSinceStartup))
            CoreLog.Fail("tribes: too many errors, as in the game until the main menu");
    }

    // ---- raids ----

    /// <summary>The tribe that would come. With several near different players the one that dares most.</summary>
    private static (int Tribe, Opinion Opinion) Raiders()
    {
        var best = (Tribe: -1, Opinion: default(Opinion));
        foreach (var player in Players)
        {
            var tribe = TribeHere(player.Position);
            var opinion = GroupOpinion(tribe);
            if (best.Tribe < 0 || TribeRules.StaysAway(opinion.Fear, opinion.Hatred) < TribeRules.StaysAway(best.Opinion.Fear, best.Opinion.Hatred))
                best = (tribe, opinion);
        }

        return best;
    }

    /// <summary>The game wants to send somebody: a tribe that is afraid may stay at home.</summary>
    private static bool BeforeRaid(VailWorldEventData.EventBase ev, float startTimeHours, int day, ref bool __result)
    {
        if (!Usable || _book == null || ev == null || ev.type != VailWorldEventData.TypeOfEvent.Cannibal)
            return true;
        if (IslandEvents.Fights)
        {
            __result = true;
            return false;
        }

        try
        {
            // The game may ask again for the same one: the answer stays.
            var name = FormattableString.Invariant($"{ev.name}/{day}/{startTimeHours:0.00}");
            var refused = RefusedRaids.Contains(name);
            if (!refused)
            {
                var (tribe, opinion) = Raiders();
                // Friends stay at home, but their rivals may come instead.
                var peace = Peace.Raid(ref tribe);
                if (peace == false)
                    opinion = GroupOpinion(tribe);
                var chance = TribeRules.StaysAway(opinion.Fear, opinion.Hatred);
                refused = peace ?? Roll(chance);
                _raiding = tribe;
                if (tribe >= 0)
                    Note(FormattableString.Invariant($"raid \"{ev.name}\" by the {_book.NameOf(tribe)} ({opinion.Mood}): {chance * 100f:0} % to stay at home for fear, peace says {peace}, {(refused ? "stays" : "comes")}"));
            }

            if (!refused)
            {
                Count.Allowed++;
                return true;
            }

            if (RefusedRaids.Count > 200)
                RefusedRaids.Clear();
            RefusedRaids.Add(name);
            Count.Refused++;
            __result = true;
            return false;
        }
        catch (Exception e)
        {
            Failed(e);
            return true;
        }
    }

    /// <summary>For how many players a raid is made. One when cannibals fight as in the game.</summary>
    private static int Together() => Cannibals.Level == Cunning.Off ? 1 : TribeRules.PlayersTogether(Wild.PlayersOutside().Select(p => (p.x, p.z)).ToList());

    /// <summary>The number belongs to all raids of this kind, so it is put back right after.</summary>
    private static void BeforeParty(VailWorldEvents.RunningEvent evt, out (VailWorldEventData.SearchPartyEvent Event, int Least, int Most) __state)
    {
        __state = default;
        RaidAt = Time.realtimeSinceStartup;
        if (!Usable || _book == null)
            return;
        try
        {
            var party = evt?._eventData?.TryCast<VailWorldEventData.SearchPartyEvent>();
            if (party == null || party.type != VailWorldEventData.TypeOfEvent.Cannibal)
                return;
            var (tribe, opinion) = _raiding is { } known ? (known, GroupOpinion(known)) : Raiders();
            _raiding = null;
            var players = Together();
            var least = TribeRules.RaidSize(party.spawnCount, players, opinion.Fear, opinion.Hatred);
            Peace.Comes(tribe);
            if (least == party.spawnCount)
                return;
            __state = (party, party.spawnCount, party.spawnCountMax);
            Note($"raid \"{party.name}\" by {(tribe < 0 ? "an unknown tribe" : "the " + _book.NameOf(tribe))} ({opinion.Mood}) against {players} players: {least} instead of {party.spawnCount}");
            if (TribeRules.MoodOf(opinion.Fear, opinion.Hatred) is Mood.Hateful or Mood.AfraidAndHateful)
                Count.Larger++;
            if (players > 1)
                Count.ForPlayers++;
            party.spawnCount = least;
            party.spawnCountMax = TribeRules.RaidSize(party.spawnCountMax, players, opinion.Fear, opinion.Hatred);
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    private static void AfterParty((VailWorldEventData.SearchPartyEvent Event, int Least, int Most) __state)
    {
        if (__state.Event == null)
            return;
        __state.Event.spawnCount = __state.Least;
        __state.Event.spawnCountMax = __state.Most;
    }

    // ---- news for every player ----

    internal static void Tell(string news)
    {
        CoreLog.Info($"tribes: {news}");
        // The number makes the same news new again.
        var last = Session.State.Get(SharedName)?.Split('|')[0];
        Session.State.Set(SharedName, $"{(int.TryParse(last, out var number) ? number + 1 : 1)}|{news}");
    }

    private void ShowNews()
    {
        var text = _heard.Next(Session.State.Get(SharedName), BoltNetwork.isClient);
        if (text == null || !Settings.TribeNews.Value)
            return;
        Doing = "shows a message";
        SonsTools.ShowMessage(text, 6f);
    }

    // ---- tests ----

    private static void Note(string text)
    {
        if (!Watching)
            return;
        CoreLog.Info($"tribes: {text}");
        Lines.Enqueue(text);
        if (Lines.Count > MostLines)
            Lines.Dequeue();
    }

    private static string Describe()
    {
        var hours = Hours;
        var known = Enumerable.Range(0, _book.Count).SelectMany(t => Players.Select(p => (Tribe: t, Player: p, Opinion: _book.Of(t, p.Key, hours)))).Where(o => o.Opinion.Fear >= 0.5f || o.Opinion.Hatred >= 0.5f)
            .Select(o => FormattableString.Invariant($"{_book.NameOf(o.Tribe)} of {(o.Player.Key == HostKey ? "the host" : "a guest")}: fear {o.Opinion.Fear:0}, hatred {o.Opinion.Hatred:0}, {o.Opinion.Mood}"));
        return $"tribes know: {string.Join("; ", known.DefaultIfEmpty("nothing"))}";
    }

    public static string Test(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        // The guest only knows the news.
        if (words.FirstOrDefault() == "news")
        {
            var news = Session.State.Get(SharedName);
            var part = string.Join(' ', words.Skip(1));
            return $"{(news != null && news.Contains(part, StringComparison.OrdinalIgnoreCase) ? "PASS" : "FAIL")} last news: {news ?? "none"}";
        }

        if (BoltNetwork.isClient)
            return "FAIL only the host knows";
        if (words.FirstOrDefault() is "on" or "off")
        {
            Settings.Tribes.Value = words[0] == "on";
            return $"PASS tribes talk about players: {Settings.Tribes.Value}";
        }

        if (!Usable || _book == null)
            return $"FAIL the tribes are off: setting {Settings.Tribes.Value}, patched {_patched}, too many errors {Safe.Off}, connection {Session.Ready}";
        var number = words.Length > 1 && int.TryParse(words[1], out var n) ? n : 1;
        var here = TribeHere(LocalPlayer.Transform.position);
        string Check(bool good, string what = null) => $"{(good ? "PASS" : "FAIL")} {what ?? Count.ToString()}";
        switch (words.FirstOrDefault())
        {
            case "watch":
                Watching = Certain = true;
                Count = new Counts();
                Lines.Clear();
                return Check(_raidsPatched && _book.Count > 1 && Ratings.Count > 0, $"{Villages.Count} villages, {_book.Count} tribes, here the {(here < 0 ? "none" : _book.NameOf(here))}, raids patched {_raidsPatched}, {Ratings.Count} kinds of armour, players {Players.Count}");
            case "unwatch":
                Watching = Certain = false;
                return "PASS as in a normal game again";
            case "count":
                Count = new Counts();
                return "PASS counted from now on";
            case "last":
                return $"INFO {string.Join(" | ", Lines.TakeLast(6))}";
            case "status":
                return $"INFO {Describe()}; {string.Join(", ", Members.Values.Select(m => FormattableString.Invariant($"{m.Name} {m.Way} {Distance(m):0} m, fear {m.Fear?._currentValue ?? -1f:0}, anger {m.Anger?._currentValue ?? -1f:0}, nerves {m.Nerves:0.00}, stories {m.Stories.Count}, home in {m.SecondsLeft:0} s")))}; {Count}";
            case "armour":
                return Check(Players.Count(p => p.Armour > 0f) >= number, string.Join(", ", Players.Select(p => FormattableString.Invariant($"{(p.Key == HostKey ? "host" : "guest")} {p.Armour * 100f:0} %"))));
            case "saw":
                return Check(Count.Saw >= number);
            case "ran":
                return Check(Count.Runs >= number);
            case "away":
                return Check(Count.GotAway >= number);
            case "home":
                return Check(Count.Arrived >= number);
            case "stopped":
                return Check(Count.Stopped >= number);
            case "refused":
                return Check(Count.Refused >= number);
            case "allowed":
                return Check(Count.Allowed >= number);
            case "apart":
                return Check(Count.Runs > 0 && Count.Quarrels == 0);
            case "larger":
                return Check(Count.Larger >= number);
            case "forplayers":
                return Check(Count.ForPlayers >= number, $"a raid of 5 would be {TribeRules.RaidSize(5, Together(), 0f, 0f)} against {Together()} players now; {Count}");
            case "knows":
                // Of the host or a guest, by whoever brought the news.
                var of = Players.Where(p => p.Key == HostKey == (words.ElementAtOrDefault(1) != "guest")).ToList();
                return Check(of.Any(p => Enumerable.Range(0, _book.Count).Any(t => _book.Of(t, p.Key, Hours).Fear > 5f)), Describe());
            case "stop":
                var runner = Members.Values.FirstOrDefault(m => m.Way == Way.Runs && HasBody(m));
                if (runner == null)
                    return "FAIL nobody runs";
                runner.Actor._damageByPlayer = runner.Actor.GetMaxHealth();
                runner.Actor.DamageActor(runner.Actor.GetHealth() + 1f, false);
                return $"PASS {runner.Name} is killed on the run";
            case "force" when words.Length == 2 && Enum.TryParse<Mood>(words[1], true, out var mood) && Enum.IsDefined(mood):
                var opinion = new Opinion(mood is Mood.Afraid or Mood.AfraidAndHateful ? 100f : 0f, mood is Mood.Hateful or Mood.AfraidAndHateful ? 100f : 0f);
                for (var tribe = 0; tribe < _book.Count; tribe++)
                {
                    foreach (var player in Players)
                        _book.Set(tribe, player.Key, opinion, Hours);
                }

                // Whoever is here already hears of it too.
                foreach (var member in Members.Values)
                {
                    member.Judged.Clear();
                    (member.StrongestSeen, member.RanAtMost) = (0f, 0f);
                }

                Write();
                return $"PASS every tribe is {mood}";
            case "raid":
                return Raid();
            case "saved":
                Write();
                var saved = Worlds.Data.Parts[DataName];
                return Check(TribeBook.Load(saved, out var onTheWay)?.Save(onTheWay) == saved, $"{saved.Length} characters, {onTheWay.Count} on the way");
            default:
                return "FAIL core tribes on, off, watch, unwatch, count, last, status, armour, saw, ran, away, home, stopped, stop, knows host, knows guest, news X, force calm|afraid|hateful|afraidandhateful, raid, refused, allowed, larger, forplayers, apart, saved";
        }
    }

    /// <summary>Asks the game for its smallest raid now, the same way it does by itself.</summary>
    private static string Raid()
    {
        var world = VailWorldSimulation.Instance();
        var events = world._worldEventSystem?.TryCast<VailWorldEvents>();
        if (events == null)
            return "FAIL the game's raids were not found";
        VailWorldEventData.SearchPartyEvent smallest = null;
        foreach (var party in events._worldEventData._searchPartyEvents)
        {
            if (party != null && party.enabled && !party.endgameOnly && !party.forestOnly && party.definition != null && party.type == VailWorldEventData.TypeOfEvent.Cannibal &&
                (smallest == null || party.spawnCount < smallest.spawnCount))
                smallest = party;
        }

        if (smallest == null)
            return "FAIL the game has no raid of cannibals";
        RefusedRaids.Clear();
        var before = smallest.spawnCount;
        var ran = events.RunEvent(smallest, world.TimeInHours, world.DaysPassed, null);
        return $"PASS asked for \"{smallest.name}\" with {before} to {smallest.spawnCountMax}, the game says {ran}; {Count}";
    }
}
