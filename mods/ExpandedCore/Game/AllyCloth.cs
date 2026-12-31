using Endnight.Utilities;
using Sons.Multiplayer;
using Sons.Multiplayer.Client;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// Players wear the cloth of their ally tribe too, if they like. Allies see it from further away, the ally's rivals attack on sight.
/// Every player tells the host, the host tells everybody, and each PC puts the bands on the bodies it has. Called by <see cref="Peace"/>.
/// </summary>
internal static class AllyCloth
{
    public const string SharedName = "peace-players";
    private const string AskName = "peace-cloth", Alone = "alone";
    private const float LookEvery = 1f;
    private const float Thick = 0.068f; // Metres from the middle of the arm, over a jacket.

    private sealed class Worn
    {
        public Transform Body;
        public int Tribe;
        public List<GameObject> Bands;

        public bool Whole => Body != null && Bands.All(b => b != null);
    }

    /// <summary>On the host: what each guest wants, by the key that stays the same.</summary>
    private static readonly Dictionary<string, bool> Guests = new();
    private static readonly Dictionary<string, Worn> All = new();
    private static readonly Dictionary<string, int> WithoutArms = new(); // How often none were found: a body can still be loading.
    private static bool? _told;
    private static float _nextLook;

    public static void Init() => Session.OnRequest(AskName, (who, text) =>
    {
        if (Session.KeyOf(who) is { } key)
            Guests[key] = text == "1";
    });

    public static void Reset()
    {
        foreach (var worn in All.Values)
            TakeOff(worn);
        All.Clear();
        WithoutArms.Clear();
        Guests.Clear();
        _told = null;
        _nextLook = 0f;
    }

    // ---- on the host ----

    private static bool Wants(string key) => key == Tribes.HostKey ? Settings.AllyCloth.Value : Guests.GetValueOrDefault(key);

    private static IEnumerable<PlayerLocation> Wearers => Peace.Book is { Ally: >= 0 } ? Tribes.Everybody.Where(p => Wants(p.Key)).Select(p => p.Location) : Enumerable.Empty<PlayerLocation>();

    /// <summary>Metres to the nearest player who wears one.</summary>
    public static float Nearest(Vector3 place) => Wearers.Select(w => Vector3.Distance(w.transform.position, place)).DefaultIfEmpty(float.MaxValue).Min();

    public static bool IsWornNear(Vector3 place, float within) => Nearest(place) < within;

    /// <summary>Who wears it, for all players.</summary>
    public static string Pack(int ally) => ally < 0 ? "" : PeaceNews.PackCloths(Wearers.Select(w => (NetOf(w), ally)).ToList());

    private static string NetOf(PlayerLocation location)
    {
        if (!BoltNetwork.isRunning)
            return Alone;
        var entity = location.GetComponentInParent<BoltEntity>();
        return entity != null && entity.isAttached ? entity.networkId.PackedValue.ToString("x") : "";
    }

    /// <summary>While loading: what the first alliance needs. Nobody gets a band.</summary>
    public static void Warm()
    {
        foreach (var (_, location, _) in Tribes.Everybody)
            _ = (NetOf(location), Vector3.Distance(location.transform.position, Vector3.zero));
        _ = (Tribes.Everybody.Where(p => Wants(p.Key)).Select(p => p.Location).Select(w => (NetOf(w), 0)).ToList(), IsWornNear(Vector3.zero, 1f));
    }

    // ---- on every PC ----

    public static void Update(float now)
    {
        if (now < _nextLook)
            return;
        _nextLook = now + LookEvery;
        var wish = Settings.AllyCloth.Value;
        if (BoltNetwork.isClient && _told != wish && Session.Ask(AskName, wish ? "1" : "0"))
            _told = wish;

        var wanted = PeaceNews.Cloths(Session.State.Get(SharedName));
        foreach (var (net, worn) in All.ToList())
        {
            if (worn.Whole && wanted.TryGetValue(net, out var same) && same == worn.Tribe)
                continue;
            TakeOff(worn);
            All.Remove(net);
        }

        foreach (var (net, tribe) in wanted)
        {
            if (All.ContainsKey(net) || WithoutArms.GetValueOrDefault(net) >= Cloth.Tries || Find(net) is not (var animator, var body))
                continue;
            // The arm's bones can be on a layer that no camera draws.
            var skin = animator.GetComponentInChildren<SkinnedMeshRenderer>();
            var bands = Cloth.Bands(animator, body, tribe, Thick, skin == null ? null : skin.gameObject.layer).ToList();
            if (bands.Count == 0)
            {
                if ((WithoutArms[net] = WithoutArms.GetValueOrDefault(net) + 1) >= Cloth.Tries)
                    CoreLog.Fail("peace: no arms found on a player, who wears no cloth");
                continue;
            }

            All[net] = new Worn { Body = body, Tribe = tribe, Bands = bands };
            return; // One in each round is quick enough.
        }
    }

    /// <summary>The body that is seen, this player's own one or that of another.</summary>
    private static (Animator Animator, Transform Body)? Find(string net)
    {
        var mine = LocalPlayer.Entity;
        if (net == Alone || (mine != null && mine.isAttached && mine.networkId.PackedValue.ToString("x") == net))
            return LocalPlayer.Animator == null ? null : (LocalPlayer.Animator, LocalPlayer.Transform);
        foreach (var entity in MultiplayerUtilities._playerEntities)
        {
            if (entity == null || !entity.isAttached || entity.isOwner || entity.networkId.PackedValue.ToString("x") != net)
                continue;
            var setup = entity.GetComponentInChildren<CoopPlayerRemoteSetup>();
            return setup == null || setup._playerAnimator == null ? null : (setup._playerAnimator, entity.transform);
        }

        return null;
    }

    private static void TakeOff(Worn worn)
    {
        foreach (var band in worn.Bands.Where(b => b != null))
            UnityEngine.Object.Destroy(band);
    }

    // ---- tests ----

    /// <returns>Null when it is no word of this class.</returns>
    public static string Test(string what, string[] words)
    {
        switch (what)
        {
            case "wear" when words.Length == 2 && words[1] is "on" or "off":
                Settings.AllyCloth.Value = words[1] == "on";
                return $"PASS the cloth of allies: {words[1]}";
            case "worn" when words.Length == 2 && int.TryParse(words[1], out var number):
                return $"{(All.Count == number && All.Values.All(w => w.Bands.Count == 2) ? "PASS" : "FAIL")} {All.Count} player(s) wear it, " +
                       string.Join(", ", All.Values.Select(w => FormattableString.Invariant($"{w.Bands.Count} bands of tribe {w.Tribe}, layer {(w.Whole ? w.Bands[0].layer : -1)}, seen {w.Bands.Count(b => b != null && b.GetComponent<MeshRenderer>().isVisible)}")));
            default:
                return null;
        }
    }
}
