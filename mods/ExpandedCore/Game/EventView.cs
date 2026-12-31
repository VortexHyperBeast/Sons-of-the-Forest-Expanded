using System.Globalization;
using SonsSdk;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>What every player has of an event: one message, one picture on the map, the crate with the game's own "E", and the loot in the bag.</summary>
internal static class EventView
{
    internal const string SayName = "event-say", LootName = "event-loot", BackName = "event-back", HintName = "event-hint";
    private const string MapKey = "event";
    private const float LookEvery = 0.5f, ShownWithin = 250f, PromptWithin = 5f;
    private const float Reach = 3.2f, Looking = 0.8f;
    private static readonly Vector3 Size = new(1f, 0.6f, 0.75f);

    private static readonly Queue<Happening> Loot = new();
    private static readonly Queue<string> Back = new();
    /// <summary>For tests: what came into the bag.</summary>
    internal static readonly Dictionary<int, int> Got = new();
    private static readonly Queue<(string Text, float Seconds)> Says = new();

    private static EventNews _news;
    private static string _read = "", _missing = "";
    private static int _told;
    private static Mark _mark;
    private static bool _hint, _close, _staring;
    private static GameObject _crate, _prompt;
    private static Vector3 _place;
    private static float _nextLook, _nextSay;
    private static string _lastSaid = "";

    /// <summary>The player stands at a crate: its button counts in every frame.</summary>
    public static bool Moves => _close;
    private static bool Offers { get; set; }

    public static void Init()
    {
        Session.OnAnswer(SayName, text => Says.Enqueue((text, 6f)));
        Session.OnAnswer(LootName, text =>
        {
            if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var what) && Enum.IsDefined((Happening)what))
                Loot.Enqueue((Happening)what);
        });
        Session.OnAnswer(BackName, Back.Enqueue);
        Session.OnAnswer(HintName, _ => _hint = true);
    }

    public static void Prepare()
    {
        // The crate and its button once, while the world loads.
        var place = LocalPlayer.Transform.position + Vector3.down * 40f;
        BuildCrate(place);
        ShowPrompt(true);
        ShowPrompt(false);
        TakeCrate();
        _ = (new EventNews(0, Happening.Wish, 0, 0, true, "", 0, new List<Loot> { new(433, 1) }).Begins(0f, 0f, true, CartItems.NameOf), CartItems.Room(433), CartItems.Remove(433, 0), CartItems.Add(Cart.Key(433), 0));
    }

    public static void Reset()
    {
        Loot.Clear();
        Back.Clear();
        Says.Clear();
        Got.Clear();
        MapLayer.Hide(MapKey);
        TakeCrate();
        if (_prompt != null)
            UnityEngine.Object.Destroy(_prompt);
        _prompt = null;
        (_news, _mark, _read, _missing, _lastSaid) = (null, null, "", "", "");
        _told = 0;
        _hint = _close = _staring = Offers = false;
        (_nextLook, _nextSay) = (0f, 0f);
    }

    public static void Update(float now)
    {
        if (now >= _nextLook)
        {
            _nextLook = now + LookEvery;
            Look(now);
        }

        if (!_close)
        {
            if (Offers)
                ShowPrompt(false);
            return;
        }

        if (_staring && _crate != null && LocalPlayer.MainCamTr != null)
            PlayerView.Stare(Middle);
        ShowPrompt(Sees());
        if (Offers && Sons.Input.InputSystem.InputMapping.@default.Use.WasPressedThisFrame())
            Use();
    }

    private static void Look(float now)
    {
        var text = Session.State.Get(IslandEvents.SharedName) ?? "";
        if (text != _read)
        {
            _read = text;
            Changed(EventNews.Read(text));
        }

        var me = LocalPlayer.Transform.position;
        var far = _news is { HasCrate: true } ? Tactics.Distance(me.x, me.z, _place.x, _place.z) : float.MaxValue;
        if (far > ShownWithin)
            TakeCrate();
        else if (_crate == null)
            BuildCrate(_place);
        _close = far < PromptWithin;
        if (LocalPlayer.IsInWorld)
        {
            if (Back.Count > 0)
            {
                foreach (var loot in EventLoot.Read(Back.Dequeue()))
                    CartItems.Add(Cart.Key(loot.Item), loot.Count);
            }
            else if (Loot.Count > 0)
            {
                Receive(Loot.Dequeue());
            }
            else if (_hint)
            {
                _hint = false;
                if (HiddenPlaces.Reveal() is { } away)
                    Says.Enqueue(($"They tell you of a hidden place, {Bearing.Far(away)} away. It is on your map.", 6f));
            }
        }

        // One after the other, or only the last one can be read.
        if (Says.Count == 0 || now < _nextSay)
            return;
        var (said, seconds) = Says.Dequeue();
        _nextSay = now + seconds;
        _lastSaid = said;
        SonsTools.ShowMessage(said, seconds);
    }

    private static void Changed(EventNews news)
    {
        if (_news != null && (news == null || news.X != _news.X || news.Z != _news.Z))
            TakeCrate();
        _news = news;
        var mark = news == null || !Settings.MapMarksShared ? null : news.Picture();
        if (mark != _mark)
        {
            _mark = mark;
            if (mark == null)
                MapLayer.Hide(MapKey);
            else
                MapLayer.Show(MapKey, mark);
        }

        if (news == null)
            return;
        _place = new Vector3(news.X, 0f, news.Z);
        _place.y = Endnight.Environment.TerrainUtilities.GetTerrainHeight(_place);
        var missing = news.What == Happening.Wish ? EventLoot.Pack(news.Needs) : "";
        if (_told != news.Number)
        {
            _told = news.Number;
            var me = LocalPlayer.Transform.position;
            Says.Enqueue((news.Begins(me.x, me.z, mark != null, CartItems.NameOf), 12f));
        }
        else if (missing != _missing)
        {
            Says.Enqueue((news.Missing(CartItems.NameOf), 6f));
        }

        _missing = missing;
    }

    // ---- the crate ----

    private static void BuildCrate(Vector3 place)
    {
        TakeCrate();
        _crate = new GameObject("Expanded event crate");
        _crate.transform.SetPositionAndRotation(place, Quaternion.Euler(0f, (place.x + place.z) * 7f % 360f, 0f));
        _crate.AddComponent<MeshFilter>().sharedMesh = CartLooks.CrateMesh(Size);
        _crate.AddComponent<MeshRenderer>().sharedMaterial = CartLooks.Wood;
        var solid = _crate.AddComponent<BoxCollider>();
        (solid.center, solid.size) = (new Vector3(0f, Size.y / 2f, 0f), Size);
    }

    private static void TakeCrate()
    {
        if (_crate != null)
            UnityEngine.Object.Destroy(_crate);
        _crate = null;
    }

    private static Vector3 Middle => _place + Vector3.up * (Size.y + 0.1f);

    private static bool Sees()
    {
        if (!LocalPlayer.IsInWorld || TradeScreen.IsBusy || CartScreen.IsBusy || MapScreen.IsBusy || CartPrompt.At != null || TraderLook.At != null || !Sons.Input.InputSystem.InputMapping.@default.enabled || LocalPlayer.MainCamTr is not { } camera)
            return false;
        var way = Middle - camera.position;
        return way.magnitude <= Reach && Vector3.Dot(way.normalized, camera.forward) >= Looking;
    }

    private static void ShowPrompt(bool on)
    {
        Offers = on;
        if (_prompt == null)
        {
            if (!on)
                return;
            _prompt = new GameObject("Expanded event prompt");
            SonsUiTools.CreateLinkUi(_prompt.transform, "screen.use", Reach + 1f);
        }

        if (on)
            _prompt.transform.position = Middle;
        if (_prompt.activeSelf != on)
            _prompt.SetActive(on);
    }

    /// <summary>Opens the supplies, or lays into the crate what the tribe still wants.</summary>
    private static string Use()
    {
        if (_news is not { HasCrate: true } news)
            return "FAIL there is no crate";
        var gives = new List<Loot>();
        if (news.What == Happening.Wish)
        {
            foreach (var (item, count) in news.Needs)
            {
                var given = CartItems.Remove(item, Math.Min(count, CartItems.CountOf(item))).Sum(r => r.Count);
                if (given > 0)
                    gives.Add(new Loot(item, given));
            }

            if (gives.Count == 0)
            {
                if (Says.Count == 0)
                    Says.Enqueue((news.Missing(CartItems.NameOf), 4f));
                return "FAIL nothing of it is in the bag";
            }
        }

        var text = $"{news.Number.ToString(CultureInfo.InvariantCulture)}|{EventLoot.Pack(gives)}";
        if (!BoltNetwork.isClient)
            IslandEvents.Use(Session.Myself, text);
        else if (!Session.Ask(IslandEvents.UseName, text) && gives.Count > 0)
            Back.Enqueue(EventLoot.Pack(gives));
        return $"PASS used, gave {(gives.Count == 0 ? "nothing" : EventLoot.Pack(gives))}";
    }

    // ---- the loot ----

    private static void Receive(Happening what)
    {
        var (got, rest) = (new List<Loot>(), new List<Loot>());
        foreach (var share in EventLoot.Share(what))
        {
            var item = share.Item == EventLoot.Rounds ? EventLoot.AmmoFor(i => LocalPlayer.Inventory.AmountOf(i) > 0) : share.Item;
            if (CartItems.Find(item) == null)
            {
                CoreLog.Fail($"events: the game has no item {item}");
                continue;
            }

            var fits = CartItems.Add(Cart.Key(item), share.Count);
            Got[item] = Got.GetValueOrDefault(item) + fits;
            got.Add(new Loot(item, share.Count));
            if (fits < share.Count)
                rest.Add(new Loot(item, share.Count - fits));
        }

        CoreLog.Info($"events: the share of {what}: {EventLoot.Pack(got)}, did not fit: {EventLoot.Pack(rest)}");
        if (rest.Count > 0)
        {
            if (BoltNetwork.isClient)
                Session.Ask(IslandEvents.RestName, EventLoot.Pack(rest));
            else
                IslandEvents.PutDown(Session.Myself, EventLoot.Pack(rest));
        }

        Says.Enqueue(($"Everybody gets {EventLoot.Words(got, CartItems.NameOf)}.{(rest.Count > 0 ? " What does not fit lies at your feet." : "")} For the group: {EventLoot.Words(EventLoot.Prize(what), CartItems.NameOf)}, on the ground.", 12f));
    }

    // ---- tests ----

    internal const string Words = "icon, noicon, crate, nocrate, look [off], prompt, use, got N, said X";

    /// <returns>Null when it is no word of this class.</returns>
    public static string Test(string[] words)
    {
        string Check(bool good, string what) => $"{(good ? "PASS" : "FAIL")} {what}";
        switch (words.FirstOrDefault())
        {
            case "icon":
                return Check(MapLayer.Shown.ContainsKey(MapKey), _mark?.ToString() ?? "no picture");
            case "noicon":
                return Check(!MapLayer.Shown.ContainsKey(MapKey), _mark?.ToString() ?? "no picture");
            case "crate":
                return Check(_crate != null, _crate == null ? "no crate" : FormattableString.Invariant($"{Vector3.Distance(LocalPlayer.Transform.position, _place):0.0} m away"));
            case "nocrate":
                return Check(_crate == null, "crate");
            case "look":
                _staring = words.ElementAtOrDefault(1) != "off";
                return Check(!_staring || _crate != null, _staring ? "the player looks at the crate" : "looks away");
            case "prompt":
                return Check(Offers, "the button at the crate");
            case "use":
                return Use();
            case "got":
                return Check(Got.Values.Count(c => c > 0) >= (words.Length > 1 && int.TryParse(words[1], out var kinds) ? kinds : 1), string.Join(", ", Got.Select(g => $"{g.Value} {CartItems.NameOf(g.Key)}")));
            case "said":
                return Check(_lastSaid.Contains(string.Join(' ', words.Skip(1)), StringComparison.OrdinalIgnoreCase), $"\"{_lastSaid}\"");
            default:
                return null;
        }
    }
}
