using SonsSdk;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>The game's own "E" at the crates a player looks at.</summary>
internal static class CartPrompt
{
    private const float Reach = 3.2f; // From the eyes to the middle of the crates.
    private const float Around = 5f;
    private const float Looking = 0.8f;
    private const float Straight = 0.93f; // Where the game offers something too, one has to look at the crates themselves.
    private const float InFront = 0.45f; // Outside the wood, not inside it.
    private const float NearEvery = 0.25f;
    private const float BestEvery = 0.1f;

    private static readonly List<CartObject> Close = new();
    private static GameObject _prompt;
    private static CartObject _quiet;
    private static float _nextNear, _nextBest;

    /// <summary>Only then every frame counts: the button moves with the view, and its key must be heard.</summary>
    public static bool IsShown => At != null;

    /// <summary>The cart the player could open right now.</summary>
    public static CartObject At { get; private set; }

    public static void Update(float now)
    {
        if (now >= _nextNear)
        {
            _nextNear = now + NearEvery;
            Close.Clear();
            var me = LocalPlayer.Transform.position;
            if (Settings.CartsOn && !CartScreen.IsBusy && !MapScreen.IsBusy)
                Close.AddRange(Carts.Around.Where(o => o.Id != 0 && o.Alive && o.Layout != null && Vector3.Distance(o.PromptAt, me) < Around));
        }

        if (CartScreen.IsBusy || Close.Count == 0 || At is { Alive: false })
        {
            At = null;
            _nextBest = 0f;
        }
        else if (now >= _nextBest)
        {
            _nextBest = now + BestEvery;
            At = Sons.Input.InputSystem.InputMapping.@default.enabled ? Best() : null;
            // Again and again: the game switches seats on when somebody gets up.
            At?.Quiet(true);
        }

        Show(At);
        if (At != null && Sons.Input.InputSystem.InputMapping.@default.Use.WasPressedThisFrame())
            Use(At);
    }

    private static CartObject Best()
    {
        var camera = LocalPlayer.MainCamTr;
        if (camera == null)
            return null;
        CartObject best = null;
        var most = Looking;
        foreach (var cart in Close)
        {
            if (!cart.Alive || cart.Layout == null)
                continue;
            var way = cart.PromptAt - camera.position;
            var straight = Vector3.Dot(way.normalized, camera.forward);
            if (way.magnitude > Reach || straight < most || cart.HasMe || (straight < Straight && cart.GameOffers))
                continue;
            (best, most) = (cart, straight);
        }

        return best;
    }

    /// <summary>With a log in the arms it goes in, otherwise the crates open.</summary>
    public static string Use(CartObject cart)
    {
        var (held, _) = CartItems.Carried();
        if (held == 0 || Carts.All.GetValueOrDefault(cart.Id)?.Kind == CartKind.Pile)
            return CartScreen.Open(cart);
        return Carts.Put(cart.Id, held, 1) > 0 ? "PASS put one in" : "FAIL it did not go in";
    }

    /// <summary>For the tests: why there is no button.</summary>
    public static string Describe()
    {
        var (camera, me) = (LocalPlayer.MainCamTr, LocalPlayer.Transform.position);
        var controls = Sons.Input.InputSystem.InputMapping.@default.enabled ? "" : ", the player's controls rest";
        if (Carts.Here.Where(o => o.Id != 0 && o.Alive).MinBy(o => Vector3.Distance(o.PromptAt, me)) is not { } cart)
            return $"no cart here{controls}";
        var way = cart.PromptAt - camera.position;
        return FormattableString.Invariant($"{cart.Kind} {cart.Id}: {way.magnitude:0.0} m from the eyes, looks {Vector3.Dot(way.normalized, camera.forward):0.00} at it, the game offers {cart.GameOffers}, drives {cart.HasMe}, crates {cart.Layout != null}{controls}");
    }

    private static void Show(CartObject cart)
    {
        if (_quiet != cart)
        {
            LetGameSpeak();
            _quiet = cart;
        }

        if (cart == null)
        {
            if (_prompt != null && _prompt.activeSelf)
                _prompt.SetActive(false);
            return;
        }

        Build();
        var way = LocalPlayer.MainCamTr.position - cart.PromptAt;
        _prompt.transform.position = cart.PromptAt + way.normalized * Mathf.Min(InFront, way.magnitude * 0.4f);
        if (!_prompt.activeSelf)
            _prompt.SetActive(true);
    }

    private static void Build()
    {
        if (_prompt != null)
            return;
        _prompt = new GameObject("Expanded prompt");
        SonsUiTools.CreateLinkUi(_prompt.transform, "screen.use", Reach + 1f);
    }

    /// <summary>The first button took up to 16 ms of compiling: done once with a thing of ours, while the world loads.</summary>
    public static void Warm(CartObject cart)
    {
        Close.Add(cart);
        try
        {
            _ = Best();
            _ = cart.GameOffers;
            cart.Quiet(true);
            Show(cart);
            Show(null);
        }
        finally
        {
            Close.Clear();
        }
    }

    private static void LetGameSpeak()
    {
        if (_quiet is { Alive: true })
            _quiet.Quiet(false);
    }

    public static void Reset()
    {
        Close.Clear();
        At = null;
        _nextNear = _nextBest = 0f;
        LetGameSpeak();
        _quiet = null;
        if (_prompt != null)
            UnityEngine.Object.Destroy(_prompt);
        _prompt = null;
    }
}
