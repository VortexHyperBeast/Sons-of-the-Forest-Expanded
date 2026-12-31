using System.Text;
using HarmonyLib;
using Sons.Gameplay.GPS;
using Sons.Weapon;
using UnityEngine;
using UnityEngine.UI;

namespace ExpandedCore;

/// <summary>
/// The GPS of the game. It knows which ones are switched on, draws the map's pictures onto their screens the way the game draws its
/// own pins, and hands the picture of the island to the zoomed map. While no GPS is on it does nothing.
/// </summary>
internal static class MapDevice
{
    private const float LookEvery = 0.5f;

    /// <summary>One pixel of our pictures as a part of the height of the GPS's screen.</summary>
    private const float PixelSize = 0.0018f;
    private const float FarAway = 1.8f;
    private const int MostDumpLines = 160;

    private sealed class Device
    {
        public GPSTrackerSystem System;
        public GpsTrackerController Hand;
        public Placing Placing;
        public RectTransform Screen;
        public MapPictures Pictures;
        public float NextLook;
        public bool Broken;
    }

    /// <summary>From meters in the world to a place on the GPS's map, as the game does it for its own pins.</summary>
    public readonly record struct Placing(float ScaleX, float ScaleZ, float MoveX, float MoveZ)
    {
        public Vector2 Of(float x, float z) => new(x * ScaleX + MoveX, z * ScaleZ + MoveZ);
        public Vector2 Back(Vector2 place) => new((place.x - MoveX) / ScaleX, (place.y - MoveZ) / ScaleZ);
    }

    /// <summary>A piece of the picture of the island, and where in the world its corners are.</summary>
    public readonly record struct Piece(Texture Texture, Rect Uv, Color Color, Vector2 Low, Vector2 High);

    /// <summary>One of the game's own pins.</summary>
    public readonly record struct Pin(Texture Icon, Color Color, Vector3 Position);

    private static readonly List<Device> Devices = new();

    /// <summary>The GPS in this player's hand, null when there is none.</summary>
    public static GPSTrackerSystem InHand
    {
        get
        {
            foreach (var device in Devices)
            {
                if (device.Hand != null && device.System != null && device.System.isActiveAndEnabled)
                    return device.System;
            }

            return null;
        }
    }

    /// <summary>Any that is on, for its picture of the island.</summary>
    public static GPSTrackerSystem AnyOn => InHand ?? Devices.FirstOrDefault(d => d.System != null && d.System.isActiveAndEnabled)?.System;

    public static bool SomeOn => Devices.Count > 0;

    [HarmonyPatch(typeof(GPSTrackerSystem), nameof(GPSTrackerSystem.OnEnable))]
    internal static class OnPatch
    {
        private static void Postfix(GPSTrackerSystem __instance)
        {
            if (Devices.All(d => d.System == null || d.System.Pointer != __instance.Pointer))
                Devices.Add(new Device { System = __instance });
        }
    }

    [HarmonyPatch(typeof(GPSTrackerSystem), nameof(GPSTrackerSystem.OnDisable))]
    internal static class OffPatch
    {
        private static void Postfix(GPSTrackerSystem __instance) => Forget(d => d.System == null || d.System.Pointer == __instance.Pointer);
    }

    public static void Reset() => Forget(_ => true);

    private static void Forget(Func<Device, bool> which)
    {
        foreach (var device in Devices.Where(which).ToList())
        {
            // Made anew when it is switched on again; until then it costs nothing.
            if (device.Pictures != null && device.Pictures.Parent != null)
                UnityEngine.Object.Destroy(device.Pictures.Parent.gameObject);
            Devices.Remove(device);
        }
    }

    public static void Update(float now)
    {
        for (var i = Devices.Count - 1; i >= 0; i--)
        {
            var device = Devices[i];
            if (device.System == null)
            {
                Devices.RemoveAt(i);
                continue;
            }

            if (device.Broken)
                continue;
            if (device.Screen == null)
                Start(device);
            else if (device.Pictures != null)
                Refresh(device, now);
        }
    }

    private static void Start(Device device)
    {
        var system = device.System;
        // Broken until it has gone well: one bad GPS is tried once, not every frame.
        device.Broken = true;
        device.Hand = system.GetComponentInParent<GpsTrackerController>(true);
        if (system._rootCanvas == null || system._gpsLocatorMapLocation == null || system._mapRoot == null)
        {
            CoreLog.Info($"map: {system.name} has no map of its own");
            return;
        }

        device.Screen = system._rootCanvas.GetComponent<RectTransform>();
        device.Placing = Measure(system);
        device.Broken = false;
        // The GPS that other players hold runs in a simple mode without a map.
        if (system._useSimpleMode && !system._miniMap)
            return;
        var template = system._gpsLocatorMapLocation;
        var ours = MapArt.Box(template.parent, "Expanded markings");
        ours.anchorMin = template.anchorMin;
        ours.anchorMax = template.anchorMax;
        ours.anchoredPosition = Vector2.zero;
        ours.SetSiblingIndex(template.GetSiblingIndex()); // Under the game's own pins.
        var placing = device.Placing;
        device.Pictures = new MapPictures(ours, (x, z) => placing.Of(x, z), MaterialOf(system), onlyNear: true);
    }

    /// <summary>The screen glows, so its icons may have a material of their own.</summary>
    private static Material MaterialOf(GPSTrackerSystem system)
    {
        var icon = system._gpsLocatorVisual == null ? null : system._gpsLocatorVisual.GetComponentInChildren<RawImage>(true);
        return icon == null || icon.material == null || icon.material == icon.defaultMaterial ? null : icon.material;
    }

    private static Placing Measure(GPSTrackerSystem system)
    {
        const float far = 1000f;
        Vector2 middle = default, corner = default;
        system.World2DToMap2D(new Vector2(0f, 0f), ref middle);
        system.World2DToMap2D(new Vector2(far, far), ref corner);
        var placing = new Placing((corner.x - middle.x) / far, (corner.y - middle.y) / far, middle.x, middle.y);
        if (placing.ScaleX == 0f || placing.ScaleZ == 0f)
            throw new InvalidOperationException("the map of the GPS has no size");
        return placing;
    }

    private static void Refresh(Device device, float now)
    {
        var parent = device.Pictures.Parent;
        if (parent == null)
        {
            device.Pictures = null;
            return;
        }

        if (now >= device.NextLook)
            LookAround(device, parent, now);
        device.Pictures.Update();
        if (device.Pictures.SomeActive)
        {
            // Worked out here: Unity's own operators are calls into the game.
            var (map, screen) = (parent.rotation, device.Screen.rotation);
            device.Pictures.SetUpright(Upright.Between(new(map.x, map.y, map.z, map.w), new(screen.x, screen.y, screen.z, screen.w)));
        }
    }

    private static void LookAround(Device device, RectTransform parent, float now)
    {
        if (MapLayer.Shown.Count == 0 && device.Pictures.Count == 0)
            return;
        var (own, whole) = (parent.lossyScale.y, device.Screen.lossyScale.y);
        if (own <= 0f || whole <= 0f)
            return;
        device.NextLook = now + LookEvery;
        var height = device.Screen.rect.height * whole / own;
        device.Pictures.SetUnit(height * PixelSize);
        var position = device.System.GetTrackerPosition();
        device.Pictures.ShowNear(position.x, position.z, height / 2f / Mathf.Abs(device.Placing.ScaleZ) * FarAway);
    }

    // ---- for the zoomed map ----

    /// <summary>The picture of the island: whatever covers most of the GPS's map.</summary>
    public static List<Piece> Island(GPSTrackerSystem system)
    {
        var pieces = new List<Piece>();
        var map = system._surfaceMap;
        var template = system._gpsLocatorMapLocation;
        if (map == null || template == null)
            return pieces;
        var placing = Measure(system);
        var parent = template.parent.Cast<RectTransform>();
        var middle = parent.rect.min + Vector2.Scale(parent.rect.size, template.anchorMin);
        var whole = SizeIn(parent, map);
        foreach (var graphic in map.GetComponentsInChildren<Graphic>(true))
        {
            var texture = graphic.mainTexture;
            if (texture == null || graphic.color.a <= 0f || !graphic.enabled)
                continue;
            var box = graphic.rectTransform;
            var size = SizeIn(parent, box);
            if (size.x < whole.x * 0.5f || size.y < whole.y * 0.5f)
                continue;
            var (uv, picture, image) = (new Rect(0f, 0f, 1f, 1f), graphic.TryCast<RawImage>(), graphic.TryCast<Image>());
            if (picture != null)
                uv = picture.uvRect;
            else if (image != null && image.sprite != null)
            {
                var part = image.sprite.textureRect;
                uv = new Rect(part.x / texture.width, part.y / texture.height, part.width / texture.width, part.height / texture.height);
            }
            else
                continue;
            Vector2 low = parent.InverseTransformPoint(box.TransformPoint(box.rect.min)), high = parent.InverseTransformPoint(box.TransformPoint(box.rect.max));
            pieces.Add(new Piece(texture, uv, graphic.color, placing.Back(low - middle), placing.Back(high - middle)));
        }

        return pieces;
    }

    private static Vector2 SizeIn(Transform parent, RectTransform box)
    {
        Vector2 low = parent.InverseTransformPoint(box.TransformPoint(box.rect.min)), high = parent.InverseTransformPoint(box.TransformPoint(box.rect.max));
        return new Vector2(Mathf.Abs(high.x - low.x), Mathf.Abs(high.y - low.y));
    }

    public static Vector2 WorldSize(GPSTrackerSystem system) => system._worldSize;

    /// <summary>The pins that the GPS itself shows now: nothing that the player has not found yet.</summary>
    public static List<Pin> Pins(GPSTrackerSystem system)
    {
        var pins = new List<Pin>();
        var (locators, visuals) = (system._gpsLocators, system._gpsLocatorVisuals);
        if (locators == null || visuals == null)
            return pins;
        var here = system.GetTrackerPosition();
        for (var i = 0; i < locators.Count && i < visuals.Count; i++)
        {
            var locator = locators[i];
            if (locator == null || !locator.IsActive || (locator.HasMaxVisualRange && !locator.IsInVisualRange(here)))
                continue;
            if (locator.UsePlayerAreaMask && (visuals[i] == null || !visuals[i].gameObject.activeSelf))
                continue;
            var data = locator.IconData;
            if (data == null || data._icon == null)
                continue;
            var color = data._iconColor;
            pins.Add(new Pin(data._icon, new Color(color.r, color.g, color.b, 1f), locator.Position()));
        }

        return pins;
    }

    /// <summary>Where the screen of the GPS is seen, from the middle of the player's screen, in parts of its height. Null when it is not seen.</summary>
    public static (Vector2 Middle, float Height)? SeenAt(GPSTrackerSystem system)
    {
        var (camera, canvas) = (Camera.main, system._rootCanvas);
        if (camera == null || canvas == null)
            return null;
        var screen = canvas.GetComponent<RectTransform>();
        Vector3 low = camera.WorldToScreenPoint(screen.TransformPoint(screen.rect.min)), high = camera.WorldToScreenPoint(screen.TransformPoint(screen.rect.max));
        float tall = Screen.height;
        var height = ((Vector2)(high - low)).magnitude / 1.4f / tall;
        var middle = new Vector2((low.x + high.x - Screen.width) / 2f / tall, (low.y + high.y - tall) / 2f / tall);
        return low.z <= 0f || high.z <= 0f || height is < 0.02f or > 1.5f || Mathf.Abs(middle.x) > 1f || Mathf.Abs(middle.y) > 0.6f ? null : (middle, height);
    }

    // ---- tests ----

    public static string Describe()
    {
        var text = new StringBuilder($"{Devices.Count} GPS on");
        foreach (var device in Devices)
        {
            text.Append(FormattableString.Invariant($"; {(device.System == null ? "gone" : device.System.name)}: {(device.Hand != null ? "in the hand" : "not in the hand")}"));
            if (device.Broken)
                text.Append(", no map");
            if (device.Pictures != null)
                text.Append($", {device.Pictures.Count} markings drawn, {device.Pictures.CountActive()} of them near");
        }

        return text.ToString();
    }

    /// <returns>How many markings are drawn on the GPS in the hand, and how many of them are near enough to be seen. -1 without a GPS.</returns>
    public static (int All, int Near) Drawn()
    {
        var device = Devices.FirstOrDefault(d => d.Hand != null && d.Pictures != null);
        return device == null ? (-1, -1) : (device.Pictures.Complete ? MapLayer.Shown.Count : -1, device.Pictures.CountActive());
    }

    /// <summary>Writes how the GPS is built into the log, for finding faults.</summary>
    public static int Dump(GPSTrackerSystem system)
    {
        var lines = 0;
        CoreLog.Info(FormattableString.Invariant($"map dump: world size {system._worldSize.x} x {system._worldSize.y}, mini map {system._miniMap}, simple {system._useSimpleMode}, map turns {!system._lockMapRotation}, canvas {system._rootCanvas.renderMode}, {Measure(system)}"));
        CoreLog.Info($"map dump: map root {system._mapRoot?.name}, surface {system._surfaceMap?.name}, below {system._subterraneanMap?.name}, turner {system._mapRotator?.name}, pins in {system._gpsLocatorMapLocation?.parent?.name}, pin pictures in {system._gpsLocatorVisual?.parent?.name}");
        foreach (var piece in Island(system))
            CoreLog.Info(FormattableString.Invariant($"map dump: island {piece.Texture.name} {piece.Texture.width} x {piece.Texture.height}, uv {piece.Uv.x:0.###} {piece.Uv.y:0.###} {piece.Uv.width:0.###} {piece.Uv.height:0.###}, color {piece.Color.r:0.##} {piece.Color.g:0.##} {piece.Color.b:0.##} {piece.Color.a:0.##}, world {piece.Low.x:0} {piece.Low.y:0} to {piece.High.x:0} {piece.High.y:0}"));
        Dump(system._rootCanvas.transform, 0, ref lines);
        return lines;
    }

    private static void Dump(Transform part, int depth, ref int lines)
    {
        if (depth > 8 || lines++ > MostDumpLines)
            return;
        var box = part.TryCast<RectTransform>();
        var graphic = part.GetComponent<Graphic>();
        var text = new StringBuilder($"map dump: {new string(' ', depth * 2)}{part.name}{(part.gameObject.activeSelf ? "" : " (off)")}");
        if (box != null)
            text.Append(FormattableString.Invariant($" {box.rect.width:0.#} x {box.rect.height:0.#} at {box.anchoredPosition.x:0.#} {box.anchoredPosition.y:0.#}"));
        text.Append(FormattableString.Invariant($" scale {part.localScale.x:0.####} layer {part.gameObject.layer}"));
        if (graphic != null)
            text.Append($" {graphic.GetIl2CppType().Name} texture {(graphic.mainTexture == null ? "none" : graphic.mainTexture.name)} material {graphic.material?.name} shader {graphic.material?.shader?.name}");
        if (part.GetComponent<Mask>() != null)
            text.Append(" MASK");
        if (part.GetComponent<RectMask2D>() != null)
            text.Append(" RECT MASK");
        CoreLog.Info(text.ToString());
        for (var i = 0; i < part.childCount; i++)
            Dump(part.GetChild(i), depth + 1, ref lines);
    }
}
