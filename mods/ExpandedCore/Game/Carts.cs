using System.Globalization;
using System.Reflection;
using HarmonyLib;
using Sons.Crafting.Structures;
using Sons.Gameplay;
using Sons.Inventory;
using Sons.Items.Core;
using SonsSdk;
using SotfExpanded.Shared;
using TheForest.Items.Special;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// Golf carts and cargo carts that carry things for everybody. The host keeps the book and writes it into the world; players ask it
/// for every change, so two of them can never take the same thing.
/// </summary>
internal sealed class Carts : IFeature
{
    private const string DataName = "carts";
    private const string SharedName = "cart:";
    private const string TalkName = "carts";
    private const float LookEvery = 0.5f;

    /// <summary>The game needs a moment to put a new object where it belongs.</summary>
    private const float SettleTime = 1f;
    private const float SamePlace = 3f;
    private const float BuiltWithin = 2f, BuiltTime = 15f;
    private const float MissingTime = 60f, WreckedTime = 3f, PullerGoneTime = 5f;
    private const float MovedWithin = 600f;
    private const float HitchWithin = 8f;

    private static readonly CartBook Book = new();
    private static readonly List<CartObject> Objects = new();
    private static readonly SortedDictionary<int, Cart> Shown = new();
    private static readonly Dictionary<int, float> Missing = new();
    private static readonly HashSet<int> WasBound = new();

    /// <summary>Where carts were that are not in the book any more, for things that come back too late.</summary>
    private static readonly Dictionary<int, (float X, float Y, float Z)> Gone = new();
    private static readonly List<(Vector3 Place, float At, bool Moved)> Built = new();
    private static (int Id, float At) _vanished;

    private static WorldData _readFrom;
    private static bool _changed;
    private static bool _patched;
    private static float _nextLook;
    private const float LookEveryFar = 2f, NearWithin = 80f, JumpedOver = 20f, NewFor = 6f;

    /// <summary>Carts close enough to be used or seen well before the next look.</summary>
    public static List<CartObject> Around { get; } = new();
    private static Vector3 _lookedFrom;
    private static string _doing = "";

    public string Name => "carts";
    public float Rest => CartPrompt.IsShown || CartScreen.IsBusy || CartTow.IsDriving || _stare != null ? 0f : 0.1f;
    public string Doing => _doing;
    public long TakeHooked() => CartTow.TakeTime();

    /// <summary>Their first use is slow: the game loads them beside a world.</summary>
    public static readonly Type[] GameTypes =
    {
        typeof(GolfCartController), typeof(GolfCartControllerDefinition), typeof(LogSledController), typeof(GenericInteraction), typeof(ItemInstanceManager), typeof(ItemInstance),
        typeof(ItemInstanceBoltDataToken), typeof(HeldOnlyItemController), typeof(ItemData), typeof(ItemUiData), typeof(ItemDatabaseManager), typeof(StructureCraftingNode),
    };

    /// <summary>Everything the player can see of the book, on every PC.</summary>
    public static IReadOnlyDictionary<int, Cart> All => Shown;

    public static IReadOnlyList<CartObject> Here => Objects;
    public static CartObject ObjectOf(int id) => id == 0 ? null : Objects.FirstOrDefault(o => o.Id == id && o.Alive);

    public static void Init()
    {
        Worlds.Saving += BeforeSaving;
        Book.Changed += (id, cart) =>
        {
            _changed = true;
            if (cart != null)
            {
                Session.State.Set(SharedName + Text(id), cart.ForGuests());
                return;
            }

            Missing.Remove(id);
            Session.State.Remove(SharedName + Text(id));
        };
        Session.State.Changed += (name, value) =>
        {
            if (TryId(name, out var id) && Cart.FromHost(id, value) is { } cart)
                Shown[id] = cart;
        };
        Session.State.Removed += name =>
        {
            if (name == null)
                Shown.Clear();
            else if (TryId(name, out var id))
                Shown.Remove(id);
        };
        Session.OnRequest(TalkName, OnHost);
        Session.OnAnswer(TalkName, Hear);
        CartTow.Init();
    }

    private static bool TryId(string name, out int id)
    {
        id = 0;
        return name.StartsWith(SharedName) && int.TryParse(name.AsSpan(SharedName.Length), NumberStyles.None, CultureInfo.InvariantCulture, out id);
    }

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);

    // ---- inside the game ----

    public static void Patch(HarmonyLib.Harmony harmony)
    {
        try
        {
            Patch(harmony, typeof(GolfCartController), nameof(GolfCartController.OnEnable), null, nameof(AfterGolfCart));
            Patch(harmony, typeof(LogSledController), nameof(LogSledController.OnEnable), null, nameof(AfterSled));
            Patch(harmony, typeof(LogSledController), nameof(LogSledController.ValidateMainStorageItemPlacement), null, nameof(AfterStoring));
            Patch(harmony, typeof(LogSledController), nameof(LogSledController.SetToKinematic), nameof(BeforeKinematic), null);
            Patch(harmony, typeof(LogSledController), nameof(LogSledController.OnInteraction), nameof(BeforeHandles), null);
            Patch(harmony, typeof(StructureCraftingNode), nameof(StructureCraftingNode.StructureCompleted), nameof(BeforeBuilt), null);
            _patched = true;
        }
        catch (Exception e)
        {
            CoreLog.Fail($"carts: stay as in the game: {e}");
        }
    }

    private static void Patch(HarmonyLib.Harmony harmony, Type type, string method, string before, string after)
    {
        HarmonyMethod Mine(string name) => name == null ? null : new HarmonyMethod(typeof(Carts).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static));
        harmony.Patch(AccessTools.Method(type, method) ?? throw new MissingMethodException(type.Name, method), Mine(before), Mine(after));
    }

    private static void AddNew(CartObject thing)
    {
        Objects.Add(thing);
        LookSoon();
    }

    /// <summary>Ends the longer wait of the time when no cart was near.</summary>
    private static void LookSoon() => _nextLook = Math.Min(_nextLook, Time.realtimeSinceStartup + LookEvery);

    private static void AfterGolfCart(GolfCartController __instance)
    {
        if (!Knows(__instance.Pointer))
            AddNew(CartObject.Of(__instance, Time.realtimeSinceStartup));
    }

    private static void AfterSled(LogSledController __instance)
    {
        if (!Knows(__instance.Pointer))
            AddNew(CartObject.Of(__instance, Time.realtimeSinceStartup));
    }

    private static bool Knows(IntPtr pointer) => Objects.Any(o => o.Pointer == pointer && o.Alive);

    private static CartObject CargoOf(LogSledController sled) => Objects.FirstOrDefault(o => o.Pointer == sled.Pointer && o.Id != 0);

    private static void AfterStoring(LogSledController __instance, ref bool __result)
    {
        if (__result && Settings.CartsOn && CargoOf(__instance) != null)
            __result = false;
    }

    /// <summary>A pulled cart goes where it is pulled, not where it falls.</summary>
    private static void BeforeKinematic(LogSledController __instance, ref bool shouldBeKinematic)
    {
        if (!shouldBeKinematic && CargoOf(__instance)?.Pulled != null)
            shouldBeKinematic = true;
    }

    private static void BeforeHandles(LogSledController __instance)
    {
        if (CargoOf(__instance) is { Pulled: not null } cart)
            Ask(CartTalk.Free(cart.Id));
    }

    /// <summary>Only the host gets here. What stands there afterwards is a normal sled, so the place says which one is ours.</summary>
    private static void BeforeBuilt(StructureCraftingNode __instance, bool wasRelocated)
    {
        var recipe = __instance._recipe;
        if (recipe == null || CartBlueprint.Recipe == null)
            return;
        var ours = recipe._id == CartBlueprint.Recipe._id;
        if (ours || (wasRelocated && recipe._id == CartBlueprint.Sled._id && _vanished.Id != 0))
        {
            Built.Add((__instance.transform.position, Time.realtimeSinceStartup, !ours));
            LookSoon();
        }
    }

    // ---- every frame ----

    public bool Prepare()
    {
        if (!Session.Ready || !PlayerView.MayPrepare || !MapArt.Ready())
            return false;
        _doing = "builds the crates";
        // The list of blueprints was not there when the world began to load.
        if (CartBlueprint.Recipe == null)
            CartBlueprint.AddToGame();
        CartScreen.Build();
        _ = CartLooks.Wood;
        _ = CartLooks.CrateMesh(CartLooks.OnGround().Size);
        _ = CartItems.Sorted(CartItems.Bag().Append((CartBlueprint.LogId, 1)).Append((CartBlueprint.PlankId, 1)));
        Warm();
        return true;
    }

    /// <summary>Two piles with a log in front of the eyes, hitched, looked at and gone again before anything is drawn.</summary>
    private static void Warm()
    {
        _doing = "tries it out";
        var things = new List<CartObject>();
        try
        {
            var at = LocalPlayer.MainCamTr.position + LocalPlayer.MainCamTr.forward * 2f;
            for (var i = 0; i < 2; i++)
            {
                var cart = Cart.FromHost(int.MaxValue - i, FormattableString.Invariant($"{(int)CartKind.Pile};;0;{at.x:0.##};{at.y:0.##};{at.z + i * 0.5f:0.##};{CartBlueprint.LogId}:1"));
                var thing = CartObject.PileAt(cart, 0f);
                things.Add(thing);
                thing.Root.gameObject.AddComponent<BoxCollider>();
                thing.Draw(cart);
            }

            if (!Server.IsDedicated)
                CartPrompt.Warm(things[0]);
            CartTow.Warm(things[0], things[1]);
        }
        catch (Exception e)
        {
            CoreLog.Info($"carts: could not be tried out while loading, their first use is slower: {e.Message}");
        }

        foreach (var thing in things)
        {
            thing.Root.gameObject.SetActive(false);
            thing.Forget();
        }

        CartLooks.ForgetShapes();
    }

    public void Update(float now)
    {
        _doing = "";
        if (!_patched || !Session.Ready || !PlayerView.IsThere)
            return;
        var me = PlayerView.Here;
        if (now >= _nextLook || (me - _lookedFrom).sqrMagnitude > JumpedOver * JumpedOver)
        {
            _lookedFrom = me;
            Objects.RemoveAll(o => !o.Alive);
            if (!BoltNetwork.isClient && !BlockedLoad.Active)
                Keep(now);
            else if (BoltNetwork.isClient)
                FindByNet();
            var whole = ShowAll(now);
            CartTow.Look();
            FindAround(me);
            // Far away nobody sees a cart change; reading the places of all of them is what takes the time.
            var calm = Around.Count == 0 && Built.Count == 0 && !CartTow.IsBusy && Objects.All(o => now - o.Since > NewFor);
            _nextLook = whole ? now + (calm ? LookEveryFar : LookEvery) : now;
        }

        // The host keeps the carts for everybody, but only the plain view has a prompt.
        if (!LocalPlayer.IsInWorld)
            return;
        CartTow.KeepDriving();
        Stare();
        _doing = "prompt";
        if (!Server.IsDedicated)
            CartPrompt.Update(now);
        if (!CartScreen.IsBusy)
            return;
        _doing = "window";
        CartScreen.Update();
    }

    public void Reset()
    {
        CartScreen.CloseNow();
        CartPrompt.Reset();
        CartTow.Reset();
        Objects.Clear();
        Around.Clear();
        _nextLook = 0f;
        _readFrom = null;
        Book.RemoveAll();
        Shown.Clear();
        Missing.Clear();
        WasBound.Clear();
        Gone.Clear();
        Built.Clear();
        _vanished = default;
        _changed = false;
    }

    private static void FindAround(Vector3 me)
    {
        Around.Clear();
        foreach (var thing in Objects)
        {
            if (thing.Alive && (thing.Root.position - me).sqrMagnitude < NearWithin * NearWithin)
                Around.Add(thing);
        }
    }

    /// <returns>False when more has to be made: the crates of a new cart take some ms, so there is one in each frame.</returns>
    private static bool ShowAll(float now)
    {
        _doing = "shows the crates";
        var on = Settings.CartsOn;
        foreach (var pile in Shown.Values.Where(c => c.Kind == CartKind.Pile && ObjectOf(c.Id) == null).ToList())
        {
            if (on)
                Objects.Add(CartObject.PileAt(pile, now));
        }

        foreach (var thing in Objects)
        {
            var cart = thing.Id == 0 ? null : Shown.GetValueOrDefault(thing.Id);
            if (thing.Id != 0 && (cart == null || cart.Kind != thing.Kind))
            {
                thing.Forget();
                continue;
            }

            if (cart == null)
                continue;
            var isNew = on && thing.Layout == null;
            thing.Draw(on ? cart : null);
            thing.UseCrates(on);
            // Only when it worked, otherwise the others would never have their turn.
            if (isNew && thing.Layout != null)
                return false;
        }

        return true;
    }

    // ---- the host's book ----

    private static void Keep(float now)
    {
        if (!ReferenceEquals(_readFrom, Worlds.Data))
        {
            _readFrom = Worlds.Data;
            _doing = "reads the carts of the world";
            foreach (var thing in Objects)
                thing.Forget();
            Objects.RemoveAll(o => o.Kind == CartKind.Pile);
            Missing.Clear();
            WasBound.Clear();
            var bad = Book.Load(_readFrom.Parts.GetValueOrDefault(DataName));
            _changed = false;
            if (Book.Carts.Count > 0 || bad > 0)
                CoreLog.Info($"carts: {Book.Carts.Count} cart(s) of this world, {bad} could not be read");
        }

        _doing = "finds the carts";
        FindByPlace(now);
        FindMissing(now);
        if (_changed)
            Write();
    }

    private static void Write()
    {
        _changed = false;
        _doing = "keeps the carts";
        Worlds.Data.Parts[DataName] = Book.Save();
    }

    /// <summary>The place is all there is to find a cart again, so it has to be the newest one.</summary>
    public static void BeforeSaving()
    {
        if (_readFrom == null || !ReferenceEquals(_readFrom, Worlds.Data))
            return;
        RememberPlaces();
        Write();
    }

    private static void RememberPlaces()
    {
        foreach (var thing in Objects)
        {
            if (!thing.Alive || thing.Kind == CartKind.Pile || !Book.Carts.TryGetValue(thing.Id, out var cart))
                continue;
            cart.Place = thing.Place;
            // It can get its network number after it was found, and guests know a cart by nothing else.
            if (thing.Net is { Length: > 0 } net)
                Book.SetNet(cart, net);
        }
    }

    private static void FindByPlace(float now)
    {
        RememberPlaces();
        Built.RemoveAll(b => now - b.At > BuiltTime);
        foreach (var thing in Objects)
        {
            if (thing.Id != 0 || now - thing.Since < SettleTime)
                continue;
            var kind = thing.Kind;
            var known = Book.Carts.Values.Where(c => c.Kind == kind && ObjectOf(c.Id) == null).OrderBy(c => Far(c.Place, thing.Place)).FirstOrDefault();
            if (known != null && Far(known.Place, thing.Place) <= SamePlace)
                Bind(thing, known);
            else if (kind == CartKind.Golf)
                Bind(thing, Book.Add(kind, thing.Net, thing.Place));
            else
                BindBuilt(thing, now);
        }
    }

    private static void BindBuilt(CartObject thing, float now)
    {
        var at = Built.FindIndex(b => Vector3.Distance(b.Place, thing.Root.position) <= BuiltWithin);
        if (at < 0)
            return;
        var moved = Built[at].Moved && now - _vanished.At < MovedWithin ? _vanished.Id : 0;
        Built.RemoveAt(at);
        Bind(thing, moved != 0 ? Book.Moved(moved, thing.Net, thing.Place) : Book.Add(CartKind.Cargo, thing.Net, thing.Place));
        _vanished = default;
        CoreLog.Info($"carts: cargo cart {thing.Id} {(moved != 0 ? "moved" : "built")}");
    }

    private static void Bind(CartObject thing, Cart cart)
    {
        thing.Id = cart.Id;
        WasBound.Add(cart.Id);
        Book.SetNet(cart, thing.Net);
    }

    private static float Far((float X, float Y, float Z) a, (float X, float Y, float Z) b) =>
        MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y) + (a.Z - b.Z) * (a.Z - b.Z));

    /// <summary>Golf carts far away are only asleep. A cargo cart that is not there any more was taken apart or destroyed.</summary>
    private static void FindMissing(float now)
    {
        foreach (var cart in Book.Carts.Values.ToList())
        {
            if (cart.Kind == CartKind.Pile || ObjectOf(cart.Id) != null)
            {
                Missing.Remove(cart.Id);
                continue;
            }

            if (!Missing.TryGetValue(cart.Id, out var since))
                Missing[cart.Id] = since = now;
            if (cart.Kind == CartKind.Golf)
            {
                if (now - since > (WasBound.Contains(cart.Id) ? PullerGoneTime : MissingTime))
                {
                    foreach (var behind in Book.Carts.Values.Where(c => c.PulledBy == cart.Id).ToList())
                        Book.Unhitch(behind.Id);
                }

                continue;
            }

            if (now - since < (WasBound.Contains(cart.Id) ? WreckedTime : MissingTime))
                continue;
            CoreLog.Info($"carts: cargo cart {cart.Id} is gone, {cart.Total} thing(s) stay on the ground");
            _vanished = (cart.Id, now);
            Gone[cart.Id] = cart.Place;
            Book.Wrecked(cart.Id);
        }
    }

    // ---- a guest ----

    private static void FindByNet()
    {
        _doing = "finds the carts";
        foreach (var thing in Objects)
        {
            if (thing.Kind == CartKind.Pile || thing.Net is not { Length: > 0 } net)
                continue;
            // Another one by now, after the host had to give it a new number.
            if (thing.Id != 0 && Shown.TryGetValue(thing.Id, out var known) && known.Net != "" && known.Net != net)
                thing.Id = 0;
            if (thing.Id != 0)
                continue;
            if (Shown.Values.FirstOrDefault(c => c.Net == net && c.Kind == thing.Kind) is not { } cart)
                continue;
            thing.Id = cart.Id;
        }
    }

    // ---- asking and answering ----

    /// <returns>Null when it was asked, otherwise what to tell the player.</returns>
    public static string Ask(string request)
    {
        if (!Session.Ready)
            return "The host does not have this mod.";
        if (BoltNetwork.isClient)
            return Session.Ask(TalkName, request) ? null : "No connection to the host.";
        OnHost(Session.Myself, request);
        return null;
    }

    private static void OnHost(string who, string request)
    {
        // Something of a cart that is gone by now: it gets a pile of its own, so that nothing is lost.
        var parts = request.Split('|');
        if (parts is ["back", _, _, _] && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var id) && !Book.Carts.ContainsKey(id) && Gone.TryGetValue(id, out var place) && Cart.GoodKey(parts[2]))
        {
            parts[1] = Text(Book.Add(CartKind.Pile, "", place).Id);
            request = string.Join('|', parts);
        }

        if (parts[0] == "take" && int.TryParse(parts.ElementAtOrDefault(1), NumberStyles.None, CultureInfo.InvariantCulture, out var from) && Book.Carts.TryGetValue(from, out var cart) && cart.Kind == CartKind.Pile)
            Gone[from] = cart.Place;
        // Nobody can bring back what the game does not have.
        if (parts is ["back", _, _, _] && Cart.GoodKey(parts[2]) && CartItems.Find(Cart.ItemOf(parts[2])) == null)
            return;
        var on = _readFrom != null && Settings.CartsOn;
        var answer = CartTalk.Do(Book, request, (kind, item) => on ? CartItems.MostOf(kind, item) : 0, Near);
        if (answer.Text != null || answer.Key != null)
            Session.Tell(who, TalkName, answer.ToString());
    }

    private static bool Near(int id, int puller) => ObjectOf(id) is { } cart && ObjectOf(puller) is { } front && Vector3.Distance(cart.Root.position, front.Root.position) <= HitchWithin;

    /// <summary>The host's answer: things come into the bag, or go back into it.</summary>
    private static void Hear(string text)
    {
        if (CartTalk.Answer.Read(text) is not { } answer)
            return;
        if (answer.Key != null)
        {
            var left = answer.Count - CartItems.Add(answer.Key, answer.Count);
            if (left > 0)
            {
                CoreLog.Info($"carts: {left} of {answer.Count} {CartItems.NameOf(Cart.ItemOf(answer.Key))} did not fit into the bag and go back");
                Ask(CartTalk.Back(answer.Cart, answer.Key, left));
            }
        }

        if (answer.Text != null)
            Say(answer.Text);
        CartScreen.Refresh();
    }

    public static void Say(string text)
    {
        _said = text;
        if (CartScreen.IsOpen)
            CartScreen.Say(text);
        else
            SonsTools.ShowMessage(text, 3f);
    }

    private static string _said = "";

    /// <summary>Puts things from the bag or the arms into a cart.</summary>
    /// <returns>How many left the bag.</returns>
    public static int Put(int id, int item, int count)
    {
        if (!Shown.TryGetValue(id, out var cart) || !Session.Ready)
            return 0;
        var room = CartItems.MostOf(cart.Kind, item) - cart.CountOf(item);
        count = Math.Min(count, Math.Min(room, CartItems.CountOf(item)));
        if (count <= 0)
        {
            Say(cart.Kind == CartKind.Pile ? "Things can only be taken out of this." : room <= 0 ? $"No more room for {CartItems.NameOf(item)}." : "You have none.");
            return 0;
        }

        var sent = 0;
        foreach (var (key, gone) in CartItems.Remove(item, count))
        {
            sent += gone;
            if (Ask(CartTalk.Put(id, key, gone)) is not { } problem)
                continue;
            CartItems.Add(key, gone);
            Say(problem);
        }

        return sent;
    }

    /// <returns>How many were asked for.</returns>
    public static int Take(int id, int item, int count)
    {
        if (!Shown.TryGetValue(id, out var cart))
            return 0;
        var want = Math.Min(count, CartItems.Room(item));
        if (want <= 0)
        {
            Say($"You cannot carry more {CartItems.NameOf(item)}.");
            return 0;
        }

        var asked = 0;
        foreach (var (key, there) in cart.Things.Where(t => Cart.ItemOf(t.Key) == item).ToList())
        {
            var some = Math.Min(want - asked, there);
            if (some <= 0)
                break;
            if (Ask(CartTalk.Take(id, key, some)) is { } problem)
            {
                Say(problem);
                break;
            }

            asked += some;
        }

        return asked;
    }

    // ---- crafting, building and cooking with what is in them ----

    /// <summary>The host looks into its book, guests at what they were told.</summary>
    internal static Cart Usable(int id)
    {
        var cart = BoltNetwork.isClient ? Shown.GetValueOrDefault(id) : _readFrom != null ? Book.Carts.GetValueOrDefault(id) : null;
        return Settings.CartsOn && cart is { Kind: not CartKind.Pile } ? cart : null;
    }

    /// <summary>Carts with something in them. The host knows the last place also of one that sleeps far away from it, next to a guest.</summary>
    internal static List<(int Id, Vector3 At)> UsableNear(Vector3 place, float reach)
    {
        var found = new List<(int, Vector3)>();
        foreach (var id in (BoltNetwork.isClient ? Shown.Keys : Book.Carts.Keys))
        {
            if (Usable(id) is not { Empty: false } cart)
                continue;
            Vector3 at;
            if (ObjectOf(id) is { } thing)
                at = thing.Root.position;
            else if (!BoltNetwork.isClient)
                at = new Vector3(cart.Place.X, cart.Place.Y, cart.Place.Z);
            else
                continue;
            if (Vector3.Distance(at, place) <= reach)
                found.Add((id, at));
        }

        return found;
    }

    /// <summary>Only on the host.</summary>
    internal static int TakeAny(int id, int item, int count, Func<string, bool> may) =>
        BoltNetwork.isClient || Usable(id) == null ? 0 : Book.TakeAny(id, item, count, may);

    /// <summary>Only on the host.</summary>
    /// <returns>How many fitted.</returns>
    internal static int PutBack(int id, int item, int count) =>
        BoltNetwork.isClient || Usable(id) is not { } cart ? 0 : Book.Put(id, Cart.Key(item), count, CartItems.MostOf(cart.Kind, item));

    /// <summary>What this cart could be hitched to, 0 for nothing.</summary>
    public static int PullerFor(int id)
    {
        if (ObjectOf(id) is not { Kind: CartKind.Cargo } cart)
            return 0;
        var near = Objects.Where(o => o.Id != 0 && o.Id != id && o.Alive && o.Kind != CartKind.Pile && Shown.Values.All(c => c.PulledBy != o.Id) && Shown.GetValueOrDefault(o.Id)?.PulledBy != id && Near(id, o.Id));
        // A golf cart first: that is what pulls.
        return near.OrderBy(o => o.Kind == CartKind.Golf ? 0 : 1).ThenBy(o => Vector3.Distance(o.Root.position, cart.Root.position)).FirstOrDefault()?.Id ?? 0;
    }

    // ---- tests ----

    private const float StareTime = 25f;
    private static CartObject _stare;
    private static float _stareUntil;

    /// <summary>A test looks at a cart: the mouse would turn the view back at once, so it is done again every frame.</summary>
    public static void Stare()
    {
        if (_stare == null)
            return;
        if (_stare.Alive && Time.time < _stareUntil && LocalPlayer.IsInWorld)
            PlayerView.Stare(_stare.PromptAt);
        else
            _stare = null;
    }

    private const string Usage = "carts status, list, bag, give ITEM N, put ID ITEM N, take ID ITEM N, has ID ITEM N, carried ITEM N, empty ID, count N, make, makegolf, drive ID SECONDS, golf, go ID, look ID, use, window, open ID, close, press NAME, all NAME, hitch ID, free ID, pulled N, wreck ID, special, saved, garbage, dump, power";

    public static string Test(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        try
        {
            return Test(words.FirstOrDefault() ?? "", words.Skip(1).ToArray());
        }
        catch (Exception e) when (e is FormatException or IndexOutOfRangeException or OverflowException)
        {
            return $"FAIL {Usage}";
        }
    }

    private static string Test(string what, string[] rest)
    {
        if (!_patched || !LocalPlayer.IsInWorld)
            return "FAIL the carts are off, or no world";
        var here = LocalPlayer.Transform;
        switch (what)
        {
            case "status":
                return $"INFO {Shown.Count} cart(s) in the book, {Objects.Count} object(s) here, {Objects.Count(o => o.Alive && o.Layout != null)} drawn, {CartBlueprint.Describe()}, pulled: {CartTow.Describe()}, power x{CartTow.Factor:0.0}, window {CartScreen.Describe()}, last message \"{_said}\"";
            case "list":
                foreach (var cart in Shown.Values)
                {
                    var thing = ObjectOf(cart.Id);
                    CoreLog.Info(FormattableString.Invariant($"carts: {cart.Id} {cart.Kind}, net {(cart.Net == "" ? "-" : cart.Net)}, pulled by {cart.PulledBy}, {(thing == null ? "not here" : $"{Vector3.Distance(thing.Root.position, here.position):0.0} m away, {thing.LogsShown} long things drawn")}: {string.Join(", ", cart.Things.Keys.Select(Cart.ItemOf).Distinct().Select(i => $"{cart.CountOf(i)} {CartItems.NameOf(i)}"))}"));
                }

                return $"PASS {Shown.Count} cart(s) in core.log";
            case "bag":
                return $"INFO {string.Join(", ", CartItems.Bag().Select(t => $"{t.Count} {CartItems.NameOf(t.Item)} ({t.Item})"))}";
            case "give":
                return Check(CartItems.Add(Cart.Key(ItemOf(rest[0])), CartItems.Number(rest[1])) is var got && got == CartItems.Number(rest[1]), $"{got} came into the bag or the arms");
            case "put":
                return Check(Put(IdOf(rest[0]), ItemOf(rest[1]), CartItems.Number(rest[2])) is var put && put == CartItems.Number(rest[2]), $"{put} left the bag");
            case "take":
                return Check(Take(IdOf(rest[0]), ItemOf(rest[1]), CartItems.Number(rest[2])) is var took && took == CartItems.Number(rest[2]), $"{took} asked for");
            case "has":
                var count = Shown.GetValueOrDefault(IdOf(rest[0]))?.CountOf(ItemOf(rest[1])) ?? -1;
                return Check(count == CartItems.Number(rest[2]), $"{count} in it, {CartItems.CountOf(ItemOf(rest[1]))} carried");
            case "carried":
                var mine = CartItems.CountOf(ItemOf(rest[0]));
                return Check(mine == CartItems.Number(rest[1]), $"{mine} carried");
            case "empty":
                var full = Shown.GetValueOrDefault(IdOf(rest[0]));
                if (full == null || BoltNetwork.isClient)
                    return "FAIL only the host, and only a cart";
                foreach (var (key, there) in full.Things.ToList())
                    Book.Take(full.Id, key, there);
                // What is shown follows a moment later.
                var left = Book.Carts.GetValueOrDefault(full.Id)?.Total ?? 0;
                return Check(left == 0, $"{left} left in it");
            case "count":
                return Check(Shown.Values.Count(c => c.Kind != CartKind.Golf) == CartItems.Number(rest[0]), $"{Shown.Values.Count(c => c.Kind == CartKind.Cargo)} cargo cart(s), {Shown.Values.Count(c => c.Kind == CartKind.Pile)} pile(s)");
            case "make":
                return Make(here.position + here.right * 3.5f, here.rotation);
            case "makegolf":
                return MakeGolf(here.position + here.right * 5f + Vector3.up, here.rotation);
            case "drive":
                return BoltNetwork.isClient ? "FAIL only the host" : CartTow.Drive(ObjectOf(IdOf(rest[0])) ?? throw new FormatException(), CartItems.Number(rest[1]));
            case "golf":
                var golf = Objects.Where(o => o.Golf != null && o.Alive && o.Id != 0).OrderBy(o => Vector3.Distance(o.Root.position, here.position)).FirstOrDefault();
                return Check(golf?.Layout != null, golf == null ? "no golf cart here" : FormattableString.Invariant($"golf cart {golf.Id}, {Vector3.Distance(golf.Root.position, here.position):0} m away, crates {golf.Layout}"));
            case "go":
                var goal = ObjectOf(IdOf(rest[0])) ?? throw new FormatException();
                var beside = goal.Kind == CartKind.Golf && goal.Layout is { } golfAt ? goal.Root.TransformVector(golfAt.Rear) * 1.3f : goal.Root.right * 1.8f;
                PlayerTeleportUtil.GotoPosition(goal.Root.position + new Vector3(beside.x, 0.6f, beside.z));
                return "PASS there";
            case "look":
                var seen = ObjectOf(IdOf(rest[0])) ?? throw new FormatException();
                (_stare, _stareUntil) = (seen, Time.time + StareTime);
                return "PASS looks at it";
            case "use":
                return CartPrompt.At == null ? $"FAIL no prompt right now: {CartPrompt.Describe()}" : CartPrompt.Use(CartPrompt.At);
            case "window":
                return $"{(CartScreen.IsOpen ? "PASS" : "FAIL")} {CartScreen.Describe()}";
            case "open":
                return CartScreen.Open(ObjectOf(IdOf(rest[0])) ?? throw new FormatException());
            case "close":
                CartScreen.Close();
                return "PASS closed";
            case "press":
                return CartScreen.Press(string.Join(' ', rest), false);
            case "all":
                return CartScreen.Press(string.Join(' ', rest), true);
            case "hitch":
                var puller = PullerFor(IdOf(rest[0]));
                return puller == 0 ? "FAIL nothing near to hitch it to" : Done(Ask(CartTalk.Hitch(IdOf(rest[0]), puller)));
            case "free":
                return Done(Ask(CartTalk.Free(IdOf(rest[0]))));
            case "pulled":
                return Check(CartTow.Pulled == CartItems.Number(rest[0]), $"{CartTow.Pulled} pulled: {CartTow.Describe()}");
            case "wreck":
                if (BoltNetwork.isClient || ObjectOf(IdOf(rest[0])) is not { Sled: not null } old)
                    return "FAIL only the host, and only a cargo cart";
                if (BoltNetwork.isRunning)
                    BoltNetwork.Destroy(old.Root.gameObject);
                else
                    UnityEngine.Object.Destroy(old.Root.gameObject);
                return "PASS destroyed";
            case "special":
                var (all, good) = CartItems.TryAll();
                return Check(all == good, $"{good} of {all} special things in the bag can be written down");
            case "saved":
                if (BoltNetwork.isClient)
                    return "FAIL only the host saves them";
                BeforeSaving();
                var again = new CartBook();
                var bad = again.Load(Worlds.Data.Parts.GetValueOrDefault(DataName));
                return Check(bad == 0 && again.Save() == Book.Save(), $"{again.Carts.Count} cart(s) with something in them can be read back");
            case "garbage":
                return Garbage();
            case "dump":
                return Dump();
            case "power":
                return Check(Mathf.Approximately(CartTow.Factor, Settings.GolfCartTorque), $"golf carts pull x{CartTow.Factor:0.0}");
            default:
                return $"FAIL {Usage}";
        }
    }

    /// <summary>A finished cargo cart without collecting sticks, through the same code as a built one.</summary>
    private static string Make(Vector3 at, Quaternion turn)
    {
        if (BoltNetwork.isClient || CartBlueprint.Recipe == null)
            return "FAIL only the host, and only with a blueprint";
        Built.Add((at, Time.realtimeSinceStartup, false));
        LookSoon();
        var prefab = CartBlueprint.Recipe.CompletedStructurePrefab;
        if (BoltNetwork.isRunning)
            BoltNetwork.Instantiate(prefab, at, turn);
        else
            UnityEngine.Object.Instantiate(prefab, at, turn);
        return "PASS made";
    }

    /// <summary>The game's own golf carts are far away from where a new world begins.</summary>
    private static string MakeGolf(Vector3 at, Quaternion turn)
    {
        if (BoltNetwork.isClient)
            return "FAIL only the host";
        foreach (var prefab in Bolt.PrefabDatabase.Instance.Prefabs)
        {
            if (prefab == null || prefab.GetComponent<GolfCartController>() == null)
                continue;
            if (BoltNetwork.isRunning)
                BoltNetwork.Instantiate(prefab, at, turn);
            else
                UnityEngine.Object.Instantiate(prefab, at, turn);
            return "PASS made";
        }

        return "FAIL the game has no golf cart to copy";
    }

    /// <summary>What a broken or dishonest guest might send.</summary>
    private static string Garbage()
    {
        var before = string.Join('\n', Shown.Values.Select(c => c.ForGuests()));
        foreach (var request in new[] { "", "put", "put|1", "put|1|x|1", "put|1|78|-5", "put|1|999999|1", "back|1|999999|1", "put|99999|392|1", "take|1|392|0", "take|99999|392|1", "hitch|1|1", "hitch|1|99999", "free|99999", "back|99999|392|1", new string('x', 1500) })
            Ask(request);
        return Check(string.Join('\n', Shown.Values.Select(c => c.ForGuests())) == before, "nothing changed at once; on a guest look again after a second");
    }

    /// <summary>For finding out why crates are in the wrong place.</summary>
    private static string Dump()
    {
        foreach (var thing in Objects.Where(o => o.Alive).GroupBy(o => o.Kind).Select(g => g.MinBy(o => Vector3.Distance(o.Root.position, LocalPlayer.Transform.position))))
        {
            CoreLog.Info($"carts dump: {thing.Kind} {thing.Id}, space {CartLooks.Measure(thing.Root)}, crates {thing.Layout}");
            foreach (var renderer in thing.Root.GetComponentsInChildren<MeshRenderer>(true).Take(60))
                CoreLog.Info($"carts dump:   {renderer.name} {(renderer.enabled && renderer.gameObject.activeInHierarchy ? "on" : "off")}, middle {thing.Root.InverseTransformPoint(renderer.bounds.center)}, size {renderer.bounds.size}, {renderer.sharedMaterial?.name}");
        }

        return "PASS in core.log";
    }

    private static string Done(string problem) => problem == null ? "PASS asked for" : $"FAIL {problem}";
    private static string Check(bool good, string text) => $"{(good ? "PASS" : "FAIL")} {text}";

    /// <summary>Scripts do not know the numbers: "cargo" is the newest cargo cart, "cargo2" the one before, "golf" the nearest golf cart, "pile" the newest pile.</summary>
    private static int IdOf(string text) => text switch
    {
        "cargo" => Shown.Values.Where(c => c.Kind == CartKind.Cargo).Select(c => c.Id).DefaultIfEmpty(0).Max(),
        "cargo2" => Shown.Values.Where(c => c.Kind == CartKind.Cargo).Select(c => c.Id).OrderByDescending(i => i).Skip(1).FirstOrDefault(),
        "pile" => Shown.Values.Where(c => c.Kind == CartKind.Pile).Select(c => c.Id).DefaultIfEmpty(0).Max(),
        "golf" => Objects.Where(o => o.Golf != null && o.Alive && o.Id != 0).OrderBy(o => Vector3.Distance(o.Root.position, LocalPlayer.Transform.position)).FirstOrDefault()?.Id ?? 0,
        _ => CartItems.Number(text),
    };

    private static int ItemOf(string text) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : ItemDatabaseManager.ItemIdByName(text) is var found and > 0 ? found : throw new FormatException();
}
