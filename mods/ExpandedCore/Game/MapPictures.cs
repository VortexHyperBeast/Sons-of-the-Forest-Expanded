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
    private const float MostHalfSymbol = 70f; // With the label below it.
    private const float LineWidth = 6f;

    private sealed class Picture
    {
        public Mark Mark;
        public RectTransform Root;
        public bool Active = true;
        public Reach Reach;
        public float Half; // Of its size, in its own pixels.
        public float Fitted; // The unit it was last made for.
        public bool Moved; // Dragged by the player, so it is not where its mark says.
        public readonly List<RectTransform> Pieces = new();
    }

    private readonly Dictionary<string, Picture> _pictures = new();
    private readonly Func<float, float, Vector2> _place;
    private readonly Material _material;
    private readonly List<string> _todo = new();
    private int _version = -1;
    private float _unit = 1f;
    private Quaternion _upright = Quaternion.identity;
    private System.Numerics.Quaternion _uprightNow = System.Numerics.Quaternion.Identity;
    private readonly bool _onlyNear;
    private (float X, float Z, float Meters)? _near;
    private int _active;

    /// <param name="parent">Everything is put into it, around its middle.</param>
    /// <param name="place">From a place in the world to one in the parent.</param>
    /// <param name="material">Null: the usual one.</param>
    /// <param name="onlyNear">Making a picture takes 1 to 2 ms, so one is made when it comes near for the first time (<see cref="ShowNear"/>).</param>
    public MapPictures(RectTransform parent, Func<float, float, Vector2> place, Material material, bool onlyNear = false)
    {
        (Parent, _place, _material, _onlyNear) = (parent, place, material, onlyNear);
    }

    public RectTransform Parent { get; }
    public int Count => _pictures.Count;

    /// <summary>Some may be on the screen.</summary>
    public bool SomeActive => _active > 0;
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
            AddMissing();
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

    private void AddMissing()
    {
        foreach (var (key, mark) in MapLayer.Shown)
        {
            if (!_pictures.ContainsKey(key) && !_todo.Contains(key) && (!_onlyNear || (_near is var (x, z, meters) && MarkFinder.Distance(mark, x, z) <= meters)))
                _todo.Add(key);
        }
    }

    /// <summary>How big one pixel of a picture is in the parent: pictures keep their size when the map is zoomed.</summary>
    public void SetUnit(float unit)
    {
        if (Math.Abs(unit - _unit) < _unit * 0.001f)
            return;
        _unit = unit;
        foreach (var picture in _pictures.Values)
            Fit(picture);
    }

    /// <summary>The same for the zoomed map: only what is in sight now gets its new size, the others when they come into sight.</summary>
    /// <param name="perMeter">Units of the parent per meter.</param>
    public void SetView(MapView view, float perMeter)
    {
        _unit = 1f / view.Zoom;
        foreach (var picture in _pictures.Values)
        {
            if (Math.Abs(picture.Fitted - _unit) < _unit * 0.001f)
                continue;
            // As big as it still is: one from a smaller zoom may reach far into the sight.
            if (picture.Moved || view.Sees(picture.Reach, picture.Half * Math.Max(picture.Fitted, _unit) / perMeter))
                Fit(picture);
        }
    }

    /// <summary>The GPS turns its map with the player, texts and symbols have to stay readable.</summary>
    public void SetUpright(System.Numerics.Quaternion to)
    {
        if (Upright.Angle(to, _uprightNow) < 0.5f)
            return;
        _uprightNow = to;
        var turn = _upright = new Quaternion { x = to.X, y = to.Y, z = to.Z, w = to.W };
        foreach (var picture in _pictures.Values)
        {
            if (picture.Active && picture.Mark.Kind != MarkKind.Line)
                picture.Root.localRotation = turn;
        }
    }

    /// <summary>Hides what is too far away to be on the screen of the GPS. Lines count from their nearest point.</summary>
    public void ShowNear(float x, float z, float meters)
    {
        foreach (var picture in _pictures.Values)
        {
            var near = MarkFinder.Distance(picture.Mark, x, z) <= meters;
            if (picture.Active == near)
                continue;
            picture.Active = near;
            _active += near ? 1 : -1;
            // The hidden ones are not turned along.
            if (near && picture.Mark.Kind != MarkKind.Line)
                picture.Root.localRotation = _upright;
            picture.Root.gameObject.SetActive(near);
        }

        _near = (x, z, meters);
        if (_version == MapLayer.Version)
            AddMissing();
    }

    public int CountActive() => _pictures.Values.Count(p => p.Root != null && p.Root.gameObject.activeInHierarchy);

    /// <summary>Moves a picture before the host has answered, while it is dragged.</summary>
    public void Preview(string key, float x, float z)
    {
        if (!_pictures.TryGetValue(key, out var picture))
            return;
        picture.Moved = true;
        picture.Root.anchoredPosition = _place(x, z);
    }

    public void EndPreview(string key)
    {
        if (_pictures.TryGetValue(key, out var picture))
            picture.Root.anchoredPosition = _place(picture.Mark.X, picture.Mark.Z);
    }

    private void Remove(string key)
    {
        if (!_pictures.Remove(key, out var picture))
            return;
        if (picture.Active)
            _active--;
        if (picture.Root != null)
            UnityEngine.Object.Destroy(picture.Root.gameObject);
    }

    private void Add(string key, Mark mark)
    {
        var place = _place(mark.X, mark.Z);
        var picture = new Picture { Mark = mark, Root = MapArt.Box(Parent, key, place.x, place.y), Reach = Reach.Of(mark) };
        // Rather too big than too small: no letter is wider than it is high.
        picture.Half = Math.Max(MostHalfSymbol, mark.Text.Length * TextSize / 2f + 10f);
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
        _active++;
    }

    private void Dress(MaskableGraphic graphic)
    {
        if (_material != null)
            graphic.material = _material;
    }

    private void Fit(Picture picture)
    {
        picture.Fitted = _unit;
        if (picture.Mark.Kind != MarkKind.Line)
        {
            picture.Root.localScale = new Vector3(_unit, _unit, 1f);
            return;
        }

        foreach (var piece in picture.Pieces)
            piece.sizeDelta = new Vector2(piece.sizeDelta.x, LineWidth * _unit);
    }
}
