using TheForest.Items.Inventory;
using TheForest.Utils;
using UnityEngine;
using UnityEngine.UI;

namespace ExpandedCore;

/// <summary>When the panel is on the screen.</summary>
public enum PanelShown
{
    Always,
    WhenNeeded,
    Off,
}

/// <summary>
/// At the top left: one row for each of the others, with name, health, what is wrong, how far and in which direction. Also one line at the
/// bottom for an offer to this player (<see cref="Offer"/>). Nothing is above anybody's head.
/// </summary>
internal static class TeamPanel
{
    private const int Most = 7;
    private const float Wide = 280f, High = 52f, Gap = 6f, Left = 24f, Top = 24f, NameWide = 176f, BarWide = 128f;
    private const float WordsEvery = 0.25f, FarFrom = 150f;
    private const int HealthLow = 40;

    private sealed class Row
    {
        public GameObject Root;
        public Text Name, Status, Far;
        public RectTransform Bar;
        public Image BarColor;
        public RawImage Arrow;
        public Team.Friend Friend;
    }

    private static readonly Color Back = new(0.07f, 0.075f, 0.08f, 0.62f), Quiet = new(0.72f, 0.74f, 0.72f), Good = new(0.45f, 0.72f, 0.36f), Middle = new(0.9f, 0.66f, 0.22f), Bad = new(0.86f, 0.25f, 0.2f);
    private static readonly List<Row> All = new();
    private static GameObject _root, _rowsBox, _offerBox;
    private static RectTransform _offerPanel;
    private static Text _offerText;
    private static float _nextWords;

    /// <summary>How many rows are to be seen.</summary>
    public static int Rows { get; private set; }

    public static void Build()
    {
        if (_root != null || Server.IsDedicated)
            return;
        All.Clear();
        _root = new GameObject("Expanded team panel") { layer = LayerMask.NameToLayer("UI") };
        _root.SetActive(false);
        UnityEngine.Object.DontDestroyOnLoad(_root);
        var canvas = _root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 40;
        var scaler = _root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 1f;

        var rows = MapArt.Box(_root.transform, "rows");
        rows.anchorMin = rows.anchorMax = new Vector2(0f, 1f);
        _rowsBox = rows.gameObject;
        for (var i = 0; i < Most; i++)
            All.Add(MakeRow(rows, i));

        var offer = MapArt.Box(_root.transform, "offer");
        offer.anchorMin = offer.anchorMax = new Vector2(0.5f, 0f);
        _offerBox = offer.gameObject;
        _offerPanel = MapArt.Panel(offer, "back", new Color(Back.r, Back.g, Back.b, 0.85f), 0f, 190f, 600f, 46f, 12f).rectTransform;
        _offerText = MapArt.Words(offer, "text", "", 24, ItemWindow.Words, 0f, 190f, 900f, 46f, TextAnchor.MiddleCenter);
        _offerBox.SetActive(false);
    }

    private static Row MakeRow(RectTransform rows, int number)
    {
        var box = MapArt.Box(rows, $"row {number}", Left + Wide / 2f, -(Top + High / 2f + number * (High + Gap)), Wide, High);
        MapArt.Panel(box, "back", Back, 0f, 0f, Wide, High, 9f);
        var edge = -Wide / 2f + 12f;
        var name = MapArt.Words(box, "name", "", 19, ItemWindow.Words, edge + NameWide / 2f, 9f, NameWide, 24f, TextAnchor.MiddleLeft);
        name.horizontalOverflow = HorizontalWrapMode.Wrap;
        name.verticalOverflow = VerticalWrapMode.Truncate;
        MapArt.Panel(box, "bar back", new Color(0f, 0f, 0f, 0.5f), edge + BarWide / 2f, -14f, BarWide, 6f, 3f);
        var bar = MapArt.Panel(box, "bar", Good, edge + BarWide / 2f, -14f, BarWide, 6f, 3f);
        bar.rectTransform.pivot = new Vector2(0f, 0.5f);
        bar.rectTransform.anchoredPosition = new Vector2(edge, -14f);
        var row = new Row
        {
            Root = box.gameObject, Name = name, Bar = bar.rectTransform, BarColor = bar,
            Status = MapArt.Words(box, "status", "", 15, Quiet, Wide / 2f - 14f - 60f, -13f, 120f, 20f, TextAnchor.MiddleRight),
            Far = MapArt.Words(box, "far", "", 16, ItemWindow.Words, Wide / 2f - 38f - 40f, 9f, 80f, 24f, TextAnchor.MiddleRight),
            Arrow = MapArt.Symbol(box, "arrow", Symbols.Find("player"), ItemWindow.Words, Wide / 2f - 20f, 9f, 22f),
        };
        row.Root.SetActive(false);
        return row;
    }

    public static void Update(float now)
    {
        if (_root == null)
            return;
        var offer = CatchUp.Offer;
        var seen = LocalPlayer.IsInWorld && (Team.Friends.Count > 0 || offer != null) && !MapScreen.IsBusy
                   && (LocalPlayer.CurrentView == PlayerInventory.PlayerViews.World || Team.IsDown);
        ItemWindow.SetActive(_root, seen);
        if (!seen)
        {
            Rows = 0;
            return;
        }

        if (now >= _nextWords)
        {
            _nextWords = now + WordsEvery;
            Fill(now);
            ItemWindow.SetActive(_offerBox, offer != null);
            if (offer != null && _offerText.text != offer)
            {
                _offerText.text = offer;
                _offerPanel.sizeDelta = new Vector2(_offerText.preferredWidth + 50f, 46f);
            }
        }

        // Only the arrows have to be smooth.
        if (Rows == 0 || LocalPlayer.MainCamTr is not { } camera || camera == null)
            return;
        var (me, turned) = (LocalPlayer.Transform.position, camera.eulerAngles.y);
        for (var i = 0; i < Rows; i++)
        {
            var way = All[i].Friend.Place - me;
            All[i].Arrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, turned - Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg);
        }
    }

    private static void Fill(float now)
    {
        var shown = Enum.TryParse<PanelShown>(Settings.TeamPanel.Value, out var choice) ? choice : PanelShown.Always;
        var count = 0;
        var me = LocalPlayer.Transform.position;
        foreach (var friend in Team.Friends)
        {
            if (count == Most || shown == PanelShown.Off)
                break;
            Team.FindBody(friend, now);
            var mate = friend.Mate;
            var far = Tactics.Distance(friend.Place.x, friend.Place.z, me.x, me.z);
            if (shown == PanelShown.WhenNeeded && mate.State != MateState.Down && mate.Health >= HealthLow && !mate.Hungry && !mate.Thirsty && far < FarFrom)
                continue;
            var row = All[count++];
            row.Friend = friend;
            ItemWindow.SetActive(row.Root, true);
            ItemWindow.SetText(row.Name, mate.Name);
            ItemWindow.SetText(row.Far, Bearing.Far(far));
            ItemWindow.SetText(row.Status, mate.Status(now - friend.ToldAt));
            var down = mate.State == MateState.Down;
            row.Status.color = down ? Bad : mate.Hungry || mate.Thirsty ? Middle : Quiet;
            // On the ground the bar would be empty: a full red one is seen from the corner of the eye.
            row.Bar.sizeDelta = new Vector2(BarWide * (down ? 1f : Mathf.Max(0.03f, mate.Health / 100f)), 6f);
            row.BarColor.color = down || mate.Health < 25 ? Bad : mate.Health < 55 ? Middle : Good;
        }

        for (var i = count; i < All.Count; i++)
            ItemWindow.SetActive(All[i].Root, false);
        Rows = count;
    }

    public static void Hide()
    {
        Rows = 0;
        if (_root != null)
            _root.SetActive(false);
    }

    public static string Describe() => $"{Rows} row(s): {string.Join(" / ", All.Take(Rows).Select(r => $"{r.Far.text} {r.Status.text}"))}{(_offerBox != null && _offerBox.activeInHierarchy ? ", an offer at the bottom" : "")}";
}
