using UnityEngine;
using UnityEngine.UI;

namespace ExpandedCore;

/// <summary>The pictures and small building blocks of the map: symbols, texts, panels.</summary>
internal static class MapArt
{
    private static byte[] _pixels;
    private static bool _drawing;
    private static Texture2D _picture;
    private static Sprite _round;

    /// <summary>In the order of the numbers in <see cref="Mark.Color"/>.</summary>
    public static readonly Color[] Colors =
    {
        new(1f, 1f, 1f), new(0.95f, 0.22f, 0.2f), new(1f, 0.56f, 0.13f), new(1f, 0.88f, 0.2f), new(0.3f, 0.85f, 0.35f),
        new(0.25f, 0.85f, 0.95f), new(0.3f, 0.5f, 1f), new(0.8f, 0.42f, 1f), new(0.55f, 0.55f, 0.55f),
    };

    public static readonly string[] ColorNames = { "white", "red", "orange", "yellow", "green", "cyan", "blue", "purple", "grey" };

    public static Font Font { get; private set; }

    /// <summary>Drawing takes some time, so it is done beside the game.</summary>
    public static void DrawAhead()
    {
        if (_drawing)
            return;
        _drawing = true;
        new Thread(() => _pixels = Symbols.Picture()) { IsBackground = true, Name = "Expanded map symbols" }.Start();
    }

    /// <returns>False while the symbols are still being drawn.</returns>
    public static bool Ready()
    {
        // Nobody looks at a dedicated server.
        if (_picture != null || Server.IsDedicated)
            return true;
        if (_pixels == null)
        {
            // The carts and the traders need it too when the map is left out.
            DrawAhead();
            return false;
        }

        _picture = new Texture2D(Symbols.Cell * Symbols.Columns, Symbols.Cell * Symbols.Rows, TextureFormat.RGBA32, false)
        {
            name = "Expanded map symbols",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave,
        };
        _picture.LoadRawTextureData(_pixels);
        _picture.Apply(false, true);
        var (left, bottom) = Symbols.Corner(Symbols.Find("round"));
        var half = Symbols.Cell / 2f - 1f;
        _round = Sprite.Create(_picture, new Rect(left, bottom, Symbols.Cell, Symbols.Cell), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(half, half, half, half));
        _round.hideFlags = HideFlags.HideAndDontSave;
        Font = Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI Semibold", "Segoe UI", "Arial" }, 28);
        Font.hideFlags = HideFlags.HideAndDontSave;
        return true;
    }

    public static RectTransform Box(Transform parent, string name, float x = 0f, float y = 0f, float width = 0f, float height = 0f)
    {
        var made = new GameObject(name) { layer = parent == null ? 5 : parent.gameObject.layer };
        var box = made.AddComponent<RectTransform>();
        box.SetParent(parent, false);
        box.anchoredPosition = new Vector2(x, y);
        box.sizeDelta = new Vector2(width, height);
        return box;
    }

    public static RawImage Symbol(Transform parent, string name, int symbol, Color color, float x, float y, float size) =>
        Picture(parent, name, symbol, color, x, y, size, size);

    public static RawImage Picture(Transform parent, string name, int symbol, Color color, float x, float y, float width, float height)
    {
        var picture = Box(parent, name, x, y, width, height).gameObject.AddComponent<RawImage>();
        picture.raycastTarget = false;
        picture.color = color;
        SetSymbol(picture, symbol);
        return picture;
    }

    public static void SetSymbol(RawImage picture, int symbol)
    {
        var (left, bottom) = Symbols.Corner(symbol);
        const float wide = Symbols.Cell * Symbols.Columns, high = Symbols.Cell * Symbols.Rows;
        // Two pixels in, so that nothing of the neighbour shows.
        var inside = symbol == Plain ? 2f : 0f;
        picture.texture = _picture;
        picture.uvRect = new Rect((left + inside) / wide, (bottom + inside) / high, (Symbols.Cell - 2f * inside) / wide, (Symbols.Cell - 2f * inside) / high);
    }

    public static readonly int Plain = Symbols.Find("plain");

    /// <summary>An area with round corners.</summary>
    /// <param name="corner">Radius of the corners.</param>
    public static Image Panel(Transform parent, string name, Color color, float x, float y, float width, float height, float corner)
    {
        var panel = Box(parent, name, x, y, width, height).gameObject.AddComponent<Image>();
        panel.sprite = _round;
        panel.type = Image.Type.Sliced;
        panel.pixelsPerUnitMultiplier = (Symbols.Cell / 2f - 1f) / corner;
        panel.color = color;
        panel.raycastTarget = false;
        return panel;
    }

    public static Text Words(Transform parent, string name, string text, int size, Color color, float x, float y, float width, float height, TextAnchor anchor, bool rim = false)
    {
        var words = Box(parent, name, x, y, width, height).gameObject.AddComponent<Text>();
        words.font = Font;
        words.fontSize = size;
        words.color = color;
        words.alignment = anchor;
        words.supportRichText = false;
        words.horizontalOverflow = HorizontalWrapMode.Overflow;
        words.verticalOverflow = VerticalWrapMode.Overflow;
        words.raycastTarget = false;
        words.text = text;
        if (rim)
        {
            var outline = words.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
            outline.effectDistance = new Vector2(1.6f, -1.6f);
        }

        return words;
    }
}
