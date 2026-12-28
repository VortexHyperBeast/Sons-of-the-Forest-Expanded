using Bolt;
using Sons.Gameplay;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>A golf cart, a log sled or a pile that is in the world on this PC, and which cart of the book it is.</summary>
internal sealed class CartObject
{
    private CartLooks _looks;
    private readonly List<GenericInteraction> _quiet = new();
    private bool _crates;

    public Transform Root { get; private init; }
    public GolfCartController Golf { get; private init; }
    public LogSledController Sled { get; private init; }
    public IntPtr Pointer { get; private init; }

    /// <summary>When it came into the world.</summary>
    public float Since { get; private init; }

    /// <summary>The cart in the book, 0 for a plain log sled and while it is not known yet.</summary>
    public int Id { get; set; }

    /// <summary>Where it is pulled to right now, null when it stands by itself.</summary>
    public Trailer.Pose? Pulled { get; set; }

    public CartKind Kind => Golf != null ? CartKind.Golf : Sled != null ? CartKind.Cargo : CartKind.Pile;
    public bool Alive => Root != null;
    public CartLooks.Layout? Layout => _looks?.Alive == true ? _looks.Place : null;
    public int LogsShown => _looks?.Logs ?? 0;

    public static CartObject Of(GolfCartController golf, float now) => new() { Golf = golf, Root = golf.transform, Pointer = golf.Pointer, Since = now };
    public static CartObject Of(LogSledController sled, float now) => new() { Sled = sled, Root = sled.transform, Pointer = sled.Pointer, Since = now };

    public static CartObject PileAt(Cart cart, float now)
    {
        var made = new GameObject($"Expanded pile {cart.Id}");
        made.transform.position = new Vector3(cart.Place.X, cart.Place.Y, cart.Place.Z);
        return new CartObject { Root = made.transform, Since = now, Id = cart.Id };
    }

    public (float X, float Y, float Z) Place => Root.position is var at ? (at.x, at.y, at.z) : default;

    /// <summary>The game's number of it in the network, "" when playing alone.</summary>
    public string Net
    {
        get
        {
            var entity = Golf != null ? Golf.entity : Sled != null ? Sled.GetBoltEntity() : null;
            return entity != null && entity.isAttached ? entity.networkId.PackedValue.ToString("x") : "";
        }
    }

    /// <summary>Somebody drives in it or pushes it: then its crates are out of reach.</summary>
    public bool HasMe => Golf != null ? LocalPlayer.Transform.IsChildOf(Root) || SitsIn(Golf) : Sled != null && Sled._isLocalPlayerConnected;

    private static bool SitsIn(GolfCartController golf)
    {
        var seats = golf._isLocalConnectedSlots;
        for (var i = 0; seats != null && i < seats.Length; i++)
        {
            if (seats[i])
                return true;
        }

        return false;
    }

    /// <summary>What the game offers here itself: seats and pushing, or the handles of the sled.</summary>
    private IEnumerable<GenericInteraction> GamePrompts()
    {
        if (Sled != null && Sled._mainInteraction != null)
            yield return Sled._mainInteraction;
        if (Golf == null)
            yield break;
        foreach (var seat in Golf._playerInteractions)
        {
            if (seat != null)
                yield return seat;
        }

        foreach (var shove in Golf._shoveInteractions)
        {
            if (shove != null)
                yield return shove;
        }
    }

    /// <summary>The game shows its own button right now, such as for a seat, or would show it if ours were not there.</summary>
    public bool GameOffers => GamePrompts().Any(p => p.InteractionFocused && (_quiet.Count > 0 || p._interactGui == null || p._interactGui.activeInHierarchy));

    /// <summary>While our button is there the game's rest: both hear the same key, and nobody wants to sit down when they open a crate.</summary>
    public void Quiet(bool on)
    {
        if (on)
        {
            foreach (var prompt in GamePrompts().Where(p => p.enabled))
            {
                prompt.enabled = false;
                if (_quiet.All(q => q.Pointer != prompt.Pointer))
                    _quiet.Add(prompt);
            }

            return;
        }

        foreach (var prompt in _quiet.Where(p => p != null))
            prompt.enabled = true;
        _quiet.Clear();
    }

    /// <summary>The sled gets crates instead of its own places for logs. The game switches them on again whenever somebody lets go of it.</summary>
    public void UseCrates(bool on)
    {
        if (Sled == null || (!on && !_crates) || Sled._isLocalPlayerConnected)
            return;
        _crates = on;
        Sled.SetStorageInteraction(!on);
    }

    public void Draw(Cart cart)
    {
        if (cart == null)
        {
            _looks?.Remove();
            _looks = null;
            return;
        }

        if (_looks is not { Alive: true })
            _looks = new CartLooks(Root, Golf != null ? CartLooks.OnGolfCart(Golf) : Sled != null ? CartLooks.OnSled(Root, Sled) : CartLooks.OnGround());
        _looks.Fill(cart);
    }

    /// <summary>When the cart is not ours any more.</summary>
    public void Forget()
    {
        if (!Alive)
            return;
        if (Kind == CartKind.Pile)
        {
            UnityEngine.Object.Destroy(Root.gameObject);
            return;
        }

        Draw(null);
        Quiet(false);
        UseCrates(false);
        Id = 0;
        Pulled = null;
    }

    public Vector3 PromptAt => Layout is { } place ? Root.TransformPoint(place.Prompt) : Root.position;
}
