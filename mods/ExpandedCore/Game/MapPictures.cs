using System.Diagnostics;
using UnityEngine;
using UnityEngine.UI;

namespace ExpandedCore;

/// <summary>
/// Draws what <see cref="MapLayer"/> holds onto one map: the GPS in the hand or the zoomed one. It adds a few pictures per
/// frame, so that a full map does not make a long frame.
/// </summary>
internal sealed class MapPictures
{
    private const double BudgetMs = 0.4;
    private const float SymbolSize = 46f;
    private const int TextSize = 26;
    private const float LineWidth = 6f;

    private sealed class Picture
    {
        public Mark Mark;
        public RectTransform Root;
        public readonly List<RectTransform> Pieces = new();
    }

    private readonly Dictionary<string, Picture> _pictures = new();
    private readonly Func<float, float, Vector2> _place;
    private readonly Material _material;
    private readonly List<string> _todo = new();
    private int _version = -1;
    private float _unit = 1f;
    private Quaternion _upright = Quaternion.identity;
    private bool _allUpright = true;

    /// <param name="parent">Everything is put into it, around its middle.</param>
    /// <param name="place">From a place in the world to one in the parent.</param>
    /// <param name="material">Null: the usual one.</param>
    public MapPictures(RectTransform parent, Func<float, float, Vector2> place, Material material)
    {
        (Parent, _place, _material) = (parent, place, material);
    }

    public RectTransform Parent { get; }
    public int Count => _pictures.Count;
    public bool Complete => _version == MapLayer.Version && _todo.Count == 0;

    /// <summary>Call it every frame while the map is seen.</summary>
    public void Update()
    {
        if (_version != MapLayer.Version)
        {
            _version = MapLayer.Version;
            foreach (var gone in _pictures.Where(p => MapLayer.Shown.GetValueOrDefault(p.Key) != p.Value.Mark).Select(p => p.Key).ToList())
                Remove(gone);
            _todo.Clear();
            _todo.AddRange(MapLayer.Shown.Keys.Where(k => !_pictures.ContainsKey(k)));
        }

        if (_todo.Count == 0)
            return;
        var clock = Stopwatch.StartNew();
        while (_todo.Count > 0 && clock.Elapsed.TotalMilliseconds < BudgetMs)
        {
            var key = _todo[^1];
            _todo.RemoveAt(_todo.Count - 1);
            Add(key, MapLayer.Shown[key]);
        }
    }

    /// <summary>How big one pixel of a picture is in the parent: pictures keep their size when the map is zoomed.</summary>
    public void SetUnit(float unit)
    {
        if (Mathf.Abs(unit - _unit) < _unit * 0.001f)
            return;
        _unit = unit;
        foreach (var picture in _pictures.Values)
            Fit(picture);
    }

    /// <summary>The GPS turns its map with the player, texts and symbols have to stay readable.</summary>
    public void SetUpright(Quaternion turn)
    {
        if (_allUpright && Quaternion.Angle(turn, _upright) < 0.5f)
            return;
        _upright = turn;
        _allUpright = true;
        foreach (var picture in _pictures.Values.Where(p => p.Mark.Kind != MarkKind.Line))
        {
            if (picture.Root.gameObject.activeSelf)
                picture.Root.localRotation = turn;
        }
    }

    /// <summary>Hides what is too far away to be on the screen of the GPS. Lines count from their nearest point.</summary>
    public void ShowNear(float x, float z, float meters)
    {
        foreach (var picture in _pictures.Values)
        {
            var near = MarkFinder.Distance(picture.Mark, x, z) <= meters;
            if (picture.Root.gameObject.activeSelf == near)
                continue;
            picture.Root.gameObject.SetActive(near);
            _allUpright = false;
        }
    }

    public int CountActive() => _pictures.Values.Count(p => p.Root != null && p.Root.gameObject.activeInHierarchy);

    /// <summary>Moves a picture before the host has answered, while it is dragged.</summary>
    public void Preview(string key, float x, float z)
    {
        if (_pictures.TryGetValue(key, out var picture))
            picture.Root.anchoredPosition = _place(x, z);
    }

    public void EndPreview(string key)
    {
        if (_pictures.TryGetValue(key, out var picture))
            picture.Root.anchoredPosition = _place(picture.Mark.X, picture.Mark.Z);
    }

    private void Remove(string key)
    {
        if (_pictures.Remove(key, out var picture) && picture.Root != null)
            UnityEngine.Object.Destroy(picture.Root.gameObject);
    }

    private void Add(string key, Mark mark)
    {
        var place = _place(mark.X, mark.Z);
        var picture = new Picture { Mark = mark, Root = MapArt.Box(Parent, key, place.x, place.y) };
        var color = MapArt.Colors[mark.Color];
        switch (mark.Kind)
        {
            case MarkKind.Symbol:
                // The tip of a pin points to the place.
                var up = mark.Shape == 0 ? SymbolSize * 0.42f : 0f;
                Dress(MapArt.Symbol(picture.Root, "symbol", mark.Shape, color, 0f, up, SymbolSize));
                if (mark.Text != "")
                    Dress(MapArt.Words(picture.Root, "label", mark.Text, TextSize - 4, Color.white, 0f, up - SymbolSize * 0.5f - 12f, 0f, 0f, TextAnchor.MiddleCenter, true));
                break;
            case MarkKind.Text:
                Dress(MapArt.Words(picture.Root, "text", mark.Text, TextSize, color, 0f, 0f, 0f, 0f, TextAnchor.MiddleCenter, true));
                break;
            case MarkKind.Line:
                var last = Vector2.zero;
                foreach (var (x, z) in mark.Path().Skip(1))
                {
                    var next = _place(x, z) - place;
                    var piece = MapArt.Picture(picture.Root, "piece", MapArt.Plain, color, (last.x + next.x) / 2f, (last.y + next.y) / 2f, (next - last).magnitude, 1f);
                    Dress(piece);
                    piece.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(next.y - last.y, next.x - last.x) * Mathf.Rad2Deg);
                    picture.Pieces.Add(piece.rectTransform);
                    last = next;
                }

                picture.Root.SetAsFirstSibling();
                break;
        }

        Fit(picture);
        if (mark.Kind != MarkKind.Line)
            picture.Root.localRotation = _upright;
        _pictures[key] = picture;
    }

    private void Dress(MaskableGraphic graphic)
    {
        if (_material != null)
            graphic.material = _material;
    }

    private void Fit(Picture picture)
    {
        if (picture.Mark.Kind != MarkKind.Line)
        {
            picture.Root.localScale = new Vector3(_unit, _unit, 1f);
            return;
        }

        foreach (var piece in picture.Pieces)
            piece.sizeDelta = new Vector2(piece.sizeDelta.x, LineWidth * _unit);
    }
}
