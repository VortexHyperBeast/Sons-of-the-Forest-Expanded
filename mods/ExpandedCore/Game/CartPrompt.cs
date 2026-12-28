using SonsSdk;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>The game's own "E" at the crates a player looks at.</summary>
internal static class CartPrompt
{
    private const float Reach = 2.6f;
    private const float Around = 5f;
    private const float Looking = 0.8f;
    private const float NearEvery = 0.25f;

    private static readonly List<CartObject> Close = new();
    private static GameObject _prompt;
    private static float _nextNear;

    public static bool IsNear => Close.Count > 0;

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
                Close.AddRange(Carts.Here.Where(o => o.Id != 0 && o.Alive && o.Layout != null && Vector3.Distance(o.PromptAt, me) < Around));
        }

        At = Close.Count == 0 || CartScreen.IsBusy || !Sons.Input.InputSystem.InputMapping.@default.enabled ? null : Best();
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
            if (way.magnitude > Reach || straight < most || cart.HasMe || cart.GameOffers)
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

    private static void Show(CartObject cart)
    {
        if (cart == null)
        {
            if (_prompt != null && _prompt.activeSelf)
                _prompt.SetActive(false);
            return;
        }

        if (_prompt == null)
        {
            _prompt = new GameObject("Expanded prompt");
            SonsUiTools.CreateLinkUi(_prompt.transform, "screen.use", Reach + 1f);
        }

        _prompt.transform.position = cart.PromptAt;
        if (!_prompt.activeSelf)
            _prompt.SetActive(true);
    }

    public static void Reset()
    {
        Close.Clear();
        At = null;
        if (_prompt != null)
            UnityEngine.Object.Destroy(_prompt);
        _prompt = null;
    }
}
