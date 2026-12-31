using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Sons.Ai.Vail;
using SonsSdk;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>What every player sees of a trader: the sack on his back, the bag on the map, and the game's own "E" in front of him.</summary>
internal static class TraderLook
{
    private const float LookEvery = 0.5f, MapEvery = 1f;
    private const float Sees = 90f;
    private const float Reach = 3.5f, Looking = 0.75f;
    private const int Orange = 2; // Of MapArt.Colors.

    private sealed class Seen
    {
        public VailActor Actor;
        public int UniqueId;
        public GameObject Sack;
        public DealerNews News;
        public Vector3 Chest => Actor.transform.position + Vector3.up * 1.25f;
        public bool Alive => Actor != null && Actor.isActiveAndEnabled && Actor.UniqueId == UniqueId && !Actor.IsDead();
    }

    /// <summary>By the number of the trader.</summary>
    private static readonly Dictionary<int, Seen> All = new();

    /// <summary>A trader is near.</summary>
    public static bool Any => All.Count > 0;
    private static readonly Dictionary<int, Mark> Shown = new();
    private static List<DealerNews> _news = new();
    private static string _readNews;
    private static Mesh _mesh;
    private static Material _cloth, _rope;
    private static GameObject _prompt;
    private static float _nextLook, _nextMap;

    /// <summary>The trader the player could talk to right now.</summary>
    public static DealerNews At { get; private set; }

    public static int Sacks => All.Values.Count(s => s.Alive && s.Sack != null);
    public static int Icons => Shown.Count;
    public static IReadOnlyList<DealerNews> News => _news;

    /// <summary>His chest, null when his body is not here.</summary>
    public static Vector3? PlaceOf(int id) => All.TryGetValue(id, out var seen) && seen.Alive ? seen.Chest : null;

    public static void Prepare()
    {
        if (_mesh == null)
            _mesh = Cloth.Build("ExpandedSack", BagShape.Make());
        if (_cloth == null)
            _cloth = Cloth.Plain("ExpandedSackCloth", new Color(0.2f, 0.13f, 0.07f));
        if (_rope == null)
            _rope = Cloth.Plain("ExpandedSackRope", new Color(0.55f, 0.43f, 0.25f));
    }

    public static void Reset()
    {
        foreach (var seen in All.Values)
            TakeOff(seen);
        All.Clear();
        foreach (var id in Shown.Keys)
            MapLayer.Hide(KeyOf(id));
        Shown.Clear();
        _news = new List<DealerNews>();
        _readNews = null;
        _nextLook = _nextMap = 0f;
        At = null;
        if (_prompt != null)
            UnityEngine.Object.Destroy(_prompt);
        _prompt = null;
    }

    /// <param name="news">From the host.</param>
    public static void Update(float now, string news)
    {
        if (news != _readNews)
            (_readNews, _news) = (news, TradeTalk.Dealers(news));
        if (now >= _nextLook)
        {
            _nextLook = now + LookEvery;
            Look();
        }

        if (now >= _nextMap && (MapDevice.SomeOn || MapScreen.IsOpen))
        {
            _nextMap = now + MapEvery;
            ShowIcons();
        }

        At = All.Count == 0 || !LocalPlayer.IsInWorld || TradeScreen.IsBusy || CartScreen.IsBusy || MapScreen.IsBusy || CartPrompt.At != null || !Sons.Input.InputSystem.InputMapping.@default.enabled ? null : Best();
        ShowPrompt();
        if (At != null && Sons.Input.InputSystem.InputMapping.@default.Use.WasPressedThisFrame())
            TradeScreen.Open(At);
    }

    // ---- who it is ----

    private static void Look()
    {
        foreach (var (id, seen) in All.ToList())
        {
            seen.News = _news.FirstOrDefault(n => n.Id == id);
            if (seen.Alive && seen.News != null)
                continue;
            TakeOff(seen);
            All.Remove(id);
        }

        if (_news.Count == All.Count)
            return;
        var me = LocalPlayer.Transform.position;
        foreach (var news in _news)
        {
            if (All.ContainsKey(news.Id) || Tactics.Distance(news.X, news.Z, me.x, me.z) > Sees || Find(news) is not { } actor)
                continue;
            All[news.Id] = new Seen { Actor = actor, UniqueId = actor.UniqueId, News = news, Sack = PutOn(actor) };
            return; // One in each round is quick enough.
        }
    }

    /// <summary>The number of a character is another one on each PC, the one of the network is the same.</summary>
    private static VailActor Find(DealerNews news)
    {
        if (BoltNetwork.isClient && news.Net == "")
            return null;
        foreach (var actor in VailActorManager.GetActiveActors())
        {
            if (actor != null && actor.ClassId == VailActorClassId.Cannibal && !actor.IsDead() && (BoltNetwork.isClient ? Wild.NetOf(actor) == news.Net : actor.UniqueId == news.Id))
                return actor;
        }

        return null;
    }

    private static GameObject PutOn(VailActor actor)
    {
        var back = Cloth.Bone(actor._animator, HumanBodyBones.UpperChest, "Spine2") ?? Cloth.Bone(actor._animator, HumanBodyBones.Chest, "Spine1") ?? Cloth.Hittable(actor, "BodyCollision");
        if (back == null)
        {
            CoreLog.Fail($"trading: no back found on {actor.TypeId}, he carries no sack");
            return null;
        }

        var sack = new GameObject("ExpandedSack") { layer = back.gameObject.layer };
        sack.AddComponent<MeshFilter>().sharedMesh = _mesh;
        sack.AddComponent<MeshRenderer>().sharedMaterials = new Il2CppReferenceArray<Material>(new[] { _cloth, _rope });
        var body = actor.transform;
        // The part one can hit may have its middle elsewhere, so the height comes from the body.
        var middle = back.position;
        middle.y = Mathf.Clamp(middle.y, body.position.y + 1.1f, body.position.y + 1.5f);
        sack.transform.SetPositionAndRotation(middle - body.forward * 0.27f + Vector3.up * 0.02f, Quaternion.LookRotation(-body.forward, Vector3.up));
        sack.transform.SetParent(back, true);
        return sack;
    }

    private static void TakeOff(Seen seen)
    {
        if (seen.Sack != null)
            UnityEngine.Object.Destroy(seen.Sack);
    }

    // ---- the map ----

    private static string KeyOf(int id) => $"trader:{id}";

    public static void ShowIcons()
    {
        var now = Settings.MapTraders.Value ? _news.ToDictionary(n => n.Id, n => Mark.Symbol(n.X, n.Z, Symbols.Find("bag"), Orange)) : new Dictionary<int, Mark>();
        foreach (var gone in Shown.Keys.Where(k => !now.ContainsKey(k)).ToList())
        {
            Shown.Remove(gone);
            MapLayer.Hide(KeyOf(gone));
        }

        foreach (var (id, mark) in now)
        {
            if (Shown.GetValueOrDefault(id) == mark)
                continue;
            Shown[id] = mark;
            MapLayer.Show(KeyOf(id), mark);
        }
    }

    // ---- the prompt ----

    private static DealerNews Best()
    {
        var camera = LocalPlayer.MainCamTr;
        if (camera == null)
            return null;
        DealerNews best = null;
        var most = Looking;
        foreach (var seen in All.Values)
        {
            if (!seen.Alive || seen.News == null)
                continue;
            var way = seen.Chest - camera.position;
            var straight = Vector3.Dot(way.normalized, camera.forward);
            if (way.magnitude <= Reach && straight >= most)
                (best, most) = (seen.News, straight);
        }

        return best;
    }

    private static void ShowPrompt()
    {
        if (At == null || PlaceOf(At.Id) is not { } place)
        {
            if (_prompt != null && _prompt.activeSelf)
                _prompt.SetActive(false);
            return;
        }

        if (_prompt == null)
        {
            _prompt = new GameObject("Expanded trade prompt");
            SonsUiTools.CreateLinkUi(_prompt.transform, "screen.use", Reach + 1f);
        }

        _prompt.transform.position = place;
        if (!_prompt.activeSelf)
            _prompt.SetActive(true);
    }
}
