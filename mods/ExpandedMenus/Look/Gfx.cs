using UnityEngine;
using SonsSdk;
using TMPro;
using UnityEngine.UI;

namespace ExpandedMenus;

// Pieces of the menus, drawn once in code: rounded panels and dots.
public static class Gfx
{
    static readonly Dictionary<string, Sprite> _cache = new();

    static Sprite Make(string key, int w, int h, Func<float, float, Color> px, Vector4 border = default)
    {
        if (_cache.TryGetValue(key, out var s) && s) return s;
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "Modern" + key, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
        var cols = new Color[w * h];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                cols[y * w + x] = px(x + 0.5f, y + 0.5f);
        t.SetPixels(cols);
        t.Apply(false, true);
        s = Sprite.Create(t, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, border);
        s.hideFlags = HideFlags.HideAndDontSave;
        return _cache[key] = s;
    }

    static float Box(float x, float y, float w, float h, float r)
    {
        var dx = Mathf.Max(Mathf.Abs(x - w / 2) - (w / 2 - r), 0);
        var dy = Mathf.Max(Mathf.Abs(y - h / 2) - (h / 2 - r), 0);
        return Mathf.Sqrt(dx * dx + dy * dy) - r;
    }

    // A rounded rectangle (9-sliced), filled; or only its outline of thickness `line`.
    public static Sprite Rounded(int r, float line = 0)
    {
        var n = r * 2 + 4;
        return Make($"round{r}_{line}", n, n, (x, y) =>
        {
            var d = Box(x, y, n, n, r);
            var a = Mathf.Clamp01(0.5f - d);
            if (line > 0) a *= Mathf.Clamp01(d + line + 0.5f);
            return new Color(1, 1, 1, a);
        }, new Vector4(r + 1, r + 1, r + 1, r + 1));
    }

    public static Sprite Circle => Make("circle", 64, 64, (x, y) =>
    {
        var d = Vector2.Distance(new Vector2(x, y), new Vector2(32, 32));
        return new Color(1, 1, 1, Mathf.Clamp01(30.5f - d));
    });

    static TMP_FontAsset _font;
    static TMP_FontAsset Font => _font ??= GameResources.GetFont("RobotoCondensed-Bold SDF") ?? GameResources.GetFont("RobotoCondensed-Regular SDF") ?? GameResources.GetFont("Roboto-Regular SDF") ?? TMP_Settings.defaultFontAsset;

    public static TextMeshProUGUI Text(string name, Transform parent, float size, TextAlignmentOptions align)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<TextMeshProUGUI>();
        t.font = Font;
        t.fontSize = size;
        t.alignment = align;
        t.color = Color.white;
        t.enableWordWrapping = false;
        t.raycastTarget = false;
        return t;
    }
}
