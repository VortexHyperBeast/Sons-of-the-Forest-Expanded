using UnityEngine;
using System.Runtime.CompilerServices;
using ExpandedMenus.Storm;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine.SceneManagement;
using Camera = UnityEngine.Camera;
using Object = UnityEngine.Object;

namespace ExpandedMenus;

/// <summary>
/// Shows the storm behind the main menu and its pages. Another thread works out the next picture while this one is on the screen.
/// The scene of the game stays as it is and is only not drawn meanwhile. After an error it is simply shown again.
/// </summary>
public static class StormView
{
    private const float LookEvery = 0.25f, Shortest = 1 / 61f;
    private static readonly string[] Menus = { "SonsTitleScene", "SonsOptionsMenu", "MultiplayerMenu", "MultiplayerHostMenu" };

    private sealed class Sheet
    {
        public Layer Layer;
        public Mesh Mesh;
        public CanvasRenderer Renderer;
        public Il2CppStructArray<Vector3> At;
        public Il2CppStructArray<Vector2> Uv;
        public Il2CppStructArray<Color32> Tint;
        public Il2CppStructArray<int> Corners;
        public bool Full;
    }

    private static readonly List<Sheet> Sheets = new();
    private static readonly List<(Camera Camera, int Mask)> Hidden = new();
    private static readonly System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();
    private static Task<Picture> _making;
    private static Picture _picture;
    private static Task _drawing;
    private static GameObject _root;
    private static RectTransform _frame;
    private static Texture2D _cloud, _glow;
    private static byte[] _cloudBytes, _glowBytes;
    private static float _nextLook, _lastDraw, _aspect = 16 / 9f;
    private static bool _wanted, _failed;
    private static FMOD_StudioEventEmitter _sound;
    private static float _loud = -1;

    /// <summary>The storm is on the screen, or will be in a moment.</summary>
    public static bool On => _wanted && !_failed;

    /// <summary>Pictures shown so far and what the last one cost this thread, for the check of the test console.</summary>
    internal static int Shown { get; private set; }
    internal static double Cost { get; private set; }

    /// <summary>The pictures need some time to be made: long before the menu is there.</summary>
    internal static void MakeAhead() => _making = Task.Run(() =>
    {
        _cloudBytes = Noise.Cloud();
        _glowBytes = Noise.Glow(128);
        var picture = new Picture();
        picture.Draw(0, _aspect, false);
        return picture;
    });

    internal static void Update()
    {
        if (_failed)
            return;
        try
        {
            var now = Time.unscaledTime;
            if (now >= _nextLook)
            {
                _nextLook = now + LookEvery;
                Look();
            }
            if (_wanted)
                Show(now);
        }
        catch (Exception e)
        {
            Fail(e);
        }
    }

    /// <summary>Looks again at once, when the scene or a setting has changed.</summary>
    internal static void LookNow() => _nextLook = 0;

    private static void Fail(Exception e)
    {
        Core.Err(e);
        _failed = true;
        Core.Safe(Stop);
    }

    private static void Look()
    {
        var want = Config.Storm && !Core.InGame && InMenu();
        if (want)
        {
            Hide();
            Sound();
        }
        if (want == _wanted)
            return;
        _wanted = want;
        if (!want)
            Stop();
    }

    private static bool InMenu()
    {
        var found = false;
        for (var i = 0; i < SceneManager.sceneCount; i++)
        {
            var scene = SceneManager.GetSceneAt(i);
            if (scene.name.StartsWith("SonsMain"))
                return false;
            found |= scene.isLoaded && Array.IndexOf(Menus, scene.name) >= 0;
        }
        return found;
    }

    /// <summary>The storm covers everything, so the camera has nothing to draw. This saves power too.</summary>
    private static void Hide()
    {
        if (Shown == 0)
            return;
        Hidden.RemoveAll(h => h.Camera == null);
        foreach (var camera in Camera.allCameras)
        {
            if (camera.targetTexture != null || camera.cullingMask == 0)
                continue;
            Hidden.Add((camera, camera.cullingMask));
            camera.cullingMask = 0;
        }
    }

    private static void Stop()
    {
        foreach (var (camera, mask) in Hidden)
            if (camera != null)
                camera.cullingMask = mask;
        Hidden.Clear();
        if (_sound != null)
            _sound.gameObject.SetActive(false);
        _sound = null;
        Clear();
    }

    private static void Clear()
    {
        if (_frame != null)
            Object.Destroy(_frame.gameObject);
        if (_root != null)
            Object.Destroy(_root);
        foreach (var sheet in Sheets)
            if (sheet.Mesh != null)
                Object.Destroy(sheet.Mesh);
        Sheets.Clear();
        _root = null;
        _frame = null;
    }

    private static void Show(float now)
    {
        if (_picture == null)
        {
            if (_making is not { IsCompleted: true })
                return;
            _picture = _making.Result;
        }
        if (_drawing is { IsCompleted: false })
            return;
        if (_drawing is { IsFaulted: true })
            throw _drawing.Exception!.GetBaseException();
        if (now - _lastDraw < Shortest && _frame != null)
            return;
        _lastDraw = now;
        // It went away together with the page or the scene it was in.
        if (_frame == null)
        {
            Clear();
            Build();
        }
        Place();
        var before = Clock.Elapsed.TotalMilliseconds;
        foreach (var sheet in Sheets)
            Put(sheet);
        Cost = Clock.Elapsed.TotalMilliseconds - before;
        if (Shown++ == 0)
            Core.Log("the storm is on the screen");
        var seconds = Clock.Elapsed.TotalSeconds;
        var (aspect, lightning, picture) = (_aspect, Config.LightningEntry.Value, _picture);
        _drawing = Task.Run(() => picture.Draw(seconds, aspect, lightning));
    }

    // ------------------------------------------------------------ on the screen

    private static void Build()
    {
        _root = new GameObject("ExpandedStorm");
        Object.DontDestroyOnLoad(_root);
        var canvas = _root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        // Behind everything the game shows.
        canvas.sortingOrder = -100;
        canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.None;
        _frame = new GameObject("Storm").AddComponent<RectTransform>();
        _frame.SetParent(_root.transform, false);
        if (!_cloud)
            _cloud = Picture_("Cloud", Noise.Size, _cloudBytes, TextureWrapMode.Repeat);
        if (!_glow)
            _glow = Picture_("Glow", 128, _glowBytes, TextureWrapMode.Clamp);
        var material = Canvas.GetDefaultCanvasMaterial();
        foreach (var layer in _picture.Layers)
        {
            var rect = new GameObject(layer.Name).AddComponent<RectTransform>();
            rect.SetParent(_frame, false);
            rect.sizeDelta = Vector2.zero;
            var renderer = rect.gameObject.AddComponent<CanvasRenderer>();
            renderer.SetMaterial(material, layer.Paint switch { Paint.Cloud => _cloud, Paint.Glow => _glow, _ => Texture2D.whiteTexture });
            var mesh = new Mesh { name = $"Storm{layer.Name}", hideFlags = HideFlags.HideAndDontSave };
            mesh.MarkDynamic();
            Sheets.Add(new Sheet
            {
                Layer = layer,
                Mesh = mesh,
                Renderer = renderer,
                At = new Il2CppStructArray<Vector3>(layer.At.Length),
                Uv = new Il2CppStructArray<Vector2>(layer.Uv.Length),
                Tint = new Il2CppStructArray<Color32>(layer.Tint.Length),
                Corners = new Il2CppStructArray<int>(layer.Corners.Length),
            });
        }
    }

    private static Texture2D Picture_(string name, int size, byte[] alpha, TextureWrapMode wrap)
    {
        var made = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = $"Storm{name}", wrapMode = wrap, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.HideAndDontSave };
        var pixels = new Il2CppStructArray<Color32>(alpha.Length);
        for (var i = 0; i < alpha.Length; i++)
            pixels[i] = new Color32(255, 255, 255, alpha[i]);
        made.SetPixels32(pixels);
        made.Apply(true, true);
        return made;
    }

    /// <summary>Behind the menu, or in the page that covers the menu.</summary>
    private static void Place()
    {
        var home = Options.Behind;
        if (home == null)
            home = _root.GetComponent<RectTransform>();
        if (_frame.parent != home)
        {
            _frame.SetParent(home, false);
            _frame.SetAsFirstSibling();
            _frame.anchorMin = _frame.anchorMax = _frame.pivot = new Vector2(0.5f, 0.5f);
            _frame.anchoredPosition = Vector2.zero;
            _frame.sizeDelta = Vector2.zero;
        }
        var size = home.rect.size;
        if (size.y < 1)
            return;
        _aspect = size.x / size.y;
        _frame.localScale = new Vector3(size.y, size.y, 1);
    }

    private static void Put(Sheet sheet)
    {
        var layer = sheet.Layer;
        Copy(layer.At, sheet.At);
        Copy(layer.Tint, sheet.Tint);
        sheet.Mesh.vertices = sheet.At;
        sheet.Mesh.colors32 = sheet.Tint;
        if (layer.Paint != Paint.Plain || !sheet.Full)
        {
            Copy(layer.Uv, sheet.Uv);
            sheet.Mesh.uv = sheet.Uv;
        }
        if (!layer.Fixed || !sheet.Full)
        {
            Copy(layer.Corners, sheet.Corners);
            sheet.Mesh.triangles = sheet.Corners;
        }
        sheet.Mesh.RecalculateBounds();
        sheet.Full = true;
        sheet.Renderer.SetMesh(sheet.Mesh);
    }

    /// <summary>All at once: one by one it would cost several milliseconds.</summary>
    private static unsafe void Copy<TFrom, TTo>(TFrom[] from, Il2CppStructArray<TTo> to) where TFrom : unmanaged where TTo : unmanaged
    {
        long bytes = (long)from.Length * sizeof(TFrom), room = (long)to.Length * sizeof(TTo);
        if (bytes != room)
            throw new InvalidOperationException($"{bytes} bytes do not fit into {room}");
        // The things of an array of the game begin after its four numbers.
        var start = (byte*)to.Pointer + 4 * IntPtr.Size;
        fixed (TFrom* source = from)
            Buffer.MemoryCopy(source, start, room, bytes);
    }

    // ------------------------------------------------------------ sound

    /// <summary>The title scene still has the helicopter sound of an older main menu of the game, switched off.</summary>
    private static void Sound()
    {
        var loud = Mathf.Clamp01(Config.SoundEntry.Value / 100);
        if (_sound == null)
        {
            _loud = -1;
            if (loud <= 0)
                return;
            var camera = Camera.main;
            var place = camera == null ? null : camera.transform.Find("HelicopterAudioEmitter");
            _sound = place == null ? null : place.GetComponent<FMOD_StudioEventEmitter>();
            if (_sound == null)
                return;
        }
        if (Mathf.Approximately(loud, _loud))
            return;
        try
        {
            _sound.gameObject.SetActive(loud > 0);
            if (loud > 0)
            {
                if (!Playing(_sound))
                    _sound.Play();
                _sound.SetVolume(loud);
            }
            _loud = loud;
            Core.Log($"helicopter sound {loud:P0}, playing {loud > 0 && Playing(_sound)}");
        }
        catch (Exception e)
        {
            // Without sound it is still a good menu.
            Core.Err(e);
            _loud = loud;
        }
    }

    private static bool Playing(FMOD_StudioEventEmitter sound) => sound.getPlaybackState().ToString() is "PLAYING" or "STARTING" or "SUSTAINING";

    internal static string SoundState => _sound == null ? "no emitter" : _sound.gameObject.activeSelf && Playing(_sound) ? "playing" : "silent";
}
