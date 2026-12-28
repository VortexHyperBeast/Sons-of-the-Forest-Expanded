using UnityEngine;

namespace ExpandedCore;

/// <summary>Shows friends on the map, on every PC, with what the host told. Nothing is done while no map is seen.</summary>
internal static class PeaceMap
{
    private const float Every = 1f;
    private static readonly Dictionary<string, Mark> Shown = new();
    private static float _next;
    private static bool _bright;

    public static int Count => Shown.Count;

    public static void Update(float now, string camps, string crowds, string guards, string plea)
    {
        if (now < _next || !(MapDevice.SomeOn || MapScreen.IsOpen))
            return;
        _next = now + Every;
        Show(camps, crowds, guards, plea);
    }

    /// <summary>Only what changed is drawn anew.</summary>
    public static void Show(string camps, string crowds, string guards, string plea)
    {
        _bright = !_bright;
        var pictures = PeaceNews.Pictures(camps, crowds, guards, plea, Settings.MapCamps.Value, Settings.MapAllies.Value, Settings.MapHelp.Value, _bright);
        foreach (var gone in Shown.Keys.Where(k => !pictures.ContainsKey(k)).ToList())
        {
            Shown.Remove(gone);
            MapLayer.Hide(gone);
        }

        foreach (var (key, mark) in pictures)
        {
            if (Shown.GetValueOrDefault(key) == mark)
                continue;
            Shown[key] = mark;
            MapLayer.Show(key, mark);
        }
    }

    public static void Reset()
    {
        foreach (var key in Shown.Keys)
            MapLayer.Hide(key);
        Shown.Clear();
        _next = 0f;
    }
}
