using HarmonyLib;
using Sons.Crafting;
using Sons.Crafting.Structures;
using Sons.Inventory;
using Sons.Multiplayer;
using TheForest.Items.Inventory;
using TheForest.Player.Actions;
using TheForest.Utils;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ExpandedCore;

/// <summary>
/// Crafting and blueprints use what lies on shelves and in holders near by. The bag comes first. Things come out of storage only on the host,
/// one player after the other, so nobody gets the same thing twice. Then they go into the bag, and the game goes on by itself.
/// The rules: <see cref="StorageRules"/>, the shelves: <see cref="Stores"/>, what the player sees: <see cref="StoragePrompt"/>.
/// </summary>
internal sealed class StorageCraft : IFeature
{
    private const string TalkName = "storage";
    private const float LookEvery = 0.5f, ScanEvery = 2f;

    /// <summary>The build key counts as held this long after the game's last try.</summary>
    private const float HeldFor = 0.5f;
    private const float BuildEvery = 0.35f, NothingThere = 1.5f;
    private const float LongestAnswer = 8f;
    private const float SweepEvery = 1f;

    /// <summary>What this player has asked for, until it is in the bag.</summary>
    private sealed record Waiting(int Number, float Since, StorageRules.Offer Offer, IntPtr Recipe);

    private static readonly Lent<Stores.Store> Out = new();
    private static readonly List<(StorageRules.Offer Offer, CraftingRecipe Recipe)> Offers = new();
    private static Waiting _waiting;
    private static int _number;
    private static int _chosen;
    private static string _mat = "";
    private static float _nextLook, _nextScan, _nextBuild, _nextSweep;
    private static List<Stores.Store> _near = new();
    private static float _heldAt = float.MinValue;
    private static StructureCraftingNode _node;
    private static (int Fetched, int Crafts, int Refused, int Back) _count;
    private static string _said = "";

    public string Name => "craft from storage";
    public string Doing { get; private set; } = "";

    /// <summary>Things are on their way from a shelf to this player.</summary>
    internal static bool IsWaiting => _waiting != null;

    internal static void Init()
    {
        Session.OnRequest(TalkName, OnHost);
        Session.OnAnswer(TalkName, Given);
    }

    public bool Prepare()
    {
        if (!Session.Ready || !LocalPlayer.IsInWorld || !MapArt.Ready())
            return false;
        StoragePrompt.Build();
        // Sorting and grouping of our own values is compiled at its first use.
        _ = StorageRules.Offers(new[] { new[] { new Things(1, 2), new Things(2, 1) } }, _ => 0, _ => 1, _ => 5, _ => true);
        _ = Stores.Near(LocalPlayer.Transform.position, StorageRules.Reach);
        return true;
    }

    public void Reset()
    {
        Out.Clear();
        Offers.Clear();
        Stores.Reset();
        StoragePrompt.Hide();
        _near = new List<Stores.Store>();
        _waiting = null;
        _node = null;
        _mat = "";
        _heldAt = float.MinValue;
        _nextLook = _nextScan = _nextBuild = _nextSweep = 0f;
        _count = default;
    }

    public void Update(float now)
    {
        if (!Session.Ready || !LocalPlayer.IsInWorld)
            return;
        if (!BoltNetwork.isClient && Out.Count > 0 && now >= _nextSweep)
        {
            _nextSweep = now + SweepEvery;
            Doing = "takes back";
            TakeBack();
        }

        if (_waiting != null && now - _waiting.Since > LongestAnswer)
        {
            CoreLog.Fail("storage: no answer from the host");
            _waiting = null;
        }

        if (!Settings.StorageCraftOn)
        {
            StoragePrompt.Hide();
            return;
        }

        if (LocalPlayer.IsInInventory)
        {
            Doing = "crafting mat";
            AtMat(now);
            return;
        }

        if (StoragePrompt.Visible)
            StoragePrompt.Hide();
        _mat = "";
        if (now - _heldAt < HeldFor && now >= _nextBuild)
        {
            Doing = "blueprint";
            AtBlueprint(now);
        }
    }

    // ---- crafting ----

    private static CraftingSystem Mat => CraftingSystem.Instance is { } system && system != null && system.isActiveAndEnabled ? system : null;

    private static void AtMat(float now)
    {
        var system = Mat;
        if (system == null || TradeScreen.IsBusy || CartScreen.IsBusy)
        {
            StoragePrompt.Hide();
            return;
        }

        if (now >= _nextLook && _waiting == null)
        {
            _nextLook = now + LookEvery;
            LookAtMat(system, now);
        }

        if (Offers.Count == 0 || _waiting != null)
        {
            StoragePrompt.Hide();
            return;
        }

        _chosen = Math.Clamp(_chosen, 0, Offers.Count - 1);
        StoragePrompt.Show(Describe(Offers[_chosen]), _chosen, Offers.Count);
        if (StoragePrompt.NextPressed())
            _chosen = (_chosen + 1) % Offers.Count;
        else if (StoragePrompt.TakePressed() && !LocalPlayer.IsInMidAction)
            FetchForMat(_chosen);
    }

    /// <summary>What lies on the mat decides which recipes there are, as in the game. Shelves are looked at when the mat changes and now and then.</summary>
    private static void LookAtMat(CraftingSystem system, float now)
    {
        var mat = new Dictionary<int, int>();
        foreach (var lying in system.CurrentIngredients)
            mat[lying.ItemId] = mat.GetValueOrDefault(lying.ItemId) + lying.Count;
        var text = string.Join(',', mat.OrderBy(m => m.Key).Select(m => $"{m.Key}:{m.Value}"));
        var changed = text != _mat;
        if (!changed && now < _nextScan)
            return;
        var before = !changed && _chosen < Offers.Count ? Offers[_chosen].Recipe.Pointer : IntPtr.Zero;
        _mat = text;
        Offers.Clear();
        if (mat.Count == 0)
            return;
        _nextScan = now + ScanEvery;
        _near = Stores.Near(LocalPlayer.Transform.position, StorageRules.Reach);
        if (_near.Count == 0)
            return;
        var recipes = new List<CraftingRecipe>();
        foreach (var recipe in system._availableRecipes)
        {
            if (recipe != null && recipe.RecipeType is CraftingRecipe.Type.CraftNewItem or CraftingRecipe.Type.ApplyWeaponMod)
                recipes.Add(recipe);
        }

        var needs = recipes.Select(Needs).ToList();
        foreach (var offer in StorageRules.Offers(needs, i => mat.GetValueOrDefault(i), CartItems.PlainInBag, i => _near.Sum(s => s.Plain(i)), MayFetch))
            Offers.Add((offer, recipes[offer.Recipe]));
        _chosen = Math.Max(0, Offers.FindIndex(o => o.Recipe.Pointer == before));
    }

    private static IReadOnlyList<Things> Needs(CraftingRecipe recipe)
    {
        var needs = new List<Things>();
        foreach (var ingredient in recipe.Ingredients)
            needs.Add(new Things(ingredient.ItemId, ingredient.Count));
        return needs;
    }

    /// <summary>Weapons are laid on the mat by the player, who knows which one is meant.</summary>
    private static bool MayFetch(int item) => CartItems.Find(item) != null && !CartItems.InArms(item) && !CartItems.IsTool(item);

    private static string Describe((StorageRules.Offer Offer, CraftingRecipe Recipe) offer) =>
        $"{NameOf(offer.Recipe)}: take {Text(offer.Offer.FromStorage)} from storage";

    private static string Text(IEnumerable<Things> things) => string.Join(", ", things.Select(t => $"{t.Count} {CartItems.NameOf(t.Item)}"));

    private static string NameOf(CraftingRecipe recipe)
    {
        foreach (var result in recipe._resultingItems)
        {
            if (result != null && CartItems.Find(result.Id) != null)
                return CartItems.NameOf(result.Id);
        }

        return recipe.name;
    }

    private static bool FetchForMat(int which)
    {
        var (offer, recipe) = Offers[which];
        if (offer.FromStorage.Any(t => CartItems.Room(t.Item) < t.Count))
        {
            Say("Your backpack is too full for this.");
            return false;
        }

        return Ask(offer.FromStorage, offer, recipe.Pointer);
    }

    /// <summary>From the bag onto the mat, as when the player clicks on it there.</summary>
    private static void LayOnMat(StorageRules.Offer offer)
    {
        var system = Mat;
        if (system == null || !LocalPlayer.IsInInventory)
            return;
        foreach (var (item, count) in offer.ToMat)
        {
            for (var i = 0; i < count; i++)
            {
                var had = CartItems.PlainInBag(item);
                if (had <= 0 || !system.CanHoldMoreOfIngredient(item))
                    break;
                LocalPlayer.Inventory.RemoveItem(item, 1, false, false, false, null, false);
                // Only what has really left the bag may lie on the mat.
                if (CartItems.PlainInBag(item) >= had)
                    break;
                system.AddIngredient(new ItemInstance(item));
            }
        }

        _count.Crafts++;
    }

    // ---- blueprints ----

    /// <summary>The player holds the build key at a blueprint, and the next thing it wants is not in the bag.</summary>
    private static void AtBlueprint(float now)
    {
        _nextBuild = now + BuildEvery;
        if (_waiting != null || _node == null || LocalPlayer.IsInMidAction)
            return;
        var item = _node.GetNextRequiredIngredientId();
        if (item <= 0 || CartItems.Find(item) == null || CartItems.CountOf(item) > 0 || LocalPlayer.Inventory.Owns(item) || !_node.TryGetRemainingAmountOfItem(item, out var remaining))
            return;
        if (CartItems.IsTool(item))
            return;
        _near = Stores.Near(LocalPlayer.Transform.position, StorageRules.Reach);
        var count = StorageRules.ForBuilding(remaining, 0, CartItems.Room(item), _near.Sum(s => s.Plain(item)));
        if (count == 0)
        {
            _nextBuild = now + NothingThere;
            return;
        }

        Ask(new List<Things> { new(item, count) }, null, IntPtr.Zero);
    }

    /// <summary>The game calls it again and again while the key is held.</summary>
    [HarmonyPatch(typeof(PlayerStructureCraftingAction), nameof(PlayerStructureCraftingAction.OnAddIngredientToStructureAction))]
    internal static class BuildPatch
    {
        private static void Postfix(PlayerStructureCraftingAction __instance)
        {
            var system = __instance._structureCraftingSystem;
            _node = system == null ? null : system.ActiveStructureNode;
            _heldAt = Time.realtimeSinceStartup;
        }
    }

    // ---- between player and host ----

    private static bool Ask(List<Things> wants, StorageRules.Offer offer, IntPtr recipe)
    {
        if (_waiting != null)
            return false;
        // Not from 1 again after leaving and coming back: the host may still know the old numbers.
        _number = _number == 0 ? UnityEngine.Random.Range(1, 1_000_000) : _number + 1;
        _waiting = new Waiting(_number, Time.realtimeSinceStartup, offer, recipe);
        var text = StorageTalk.Take(_number, wants);
        if (!BoltNetwork.isClient)
            OnHost(Session.Myself, text);
        else if (!Session.Ask(TalkName, text))
            _waiting = null;
        return true;
    }

    private static Vector3? PlaceOf(string who)
    {
        if (who == Session.Myself)
            return LocalPlayer.Transform.position;
        foreach (var (name, connection) in Session.Welcome)
        {
            if (name != who)
                continue;
            var entity = MultiplayerUtilities.GetEntityFromBoltConnectionForServer(connection);
            return entity == null ? null : entity.transform.position;
        }

        return null;
    }

    private static void OnHost(string who, string text)
    {
        if (StorageTalk.Read(text) is not var (what, number, things))
            return;
        if (what == "got")
        {
            var back = Out.Close(who, number, things);
            foreach (var (store, left) in back)
                PutBack(store, left, PlaceOf(who));
            return;
        }

        if (what == "take")
            Session.Tell(who, TalkName, StorageTalk.Given(number, TakeOut(who, number, things) ? things : new List<Things>()));
    }

    private static bool TakeOut(string who, int number, List<Things> wants)
    {
        if (!Settings.StorageCraft.Value || Out.Has(who, number) || PlaceOf(who) is not { } place || wants.Any(w => CartItems.Find(w.Item) == null))
            return false;
        // Somebody who has a cupboard open sees what is in it: it stays as it is.
        var stores = Stores.Near(place, StorageRules.ReachOnHost).Where(s => !s.Busy).ToList();
        var plan = StorageRules.Plan(wants, stores.Select(s => (Func<int, int>)s.Plain).ToList());
        if (plan == null)
            return false;
        var taken = new List<(Stores.Store, Things)>();
        var complete = true;
        foreach (var (index, part) in plan)
        {
            var got = stores[index].Take(part.Item, part.Count);
            if (got > 0)
                taken.Add((stores[index], part with { Count = got }));
            if (got == part.Count)
                continue;
            complete = false;
            break;
        }

        if (complete)
        {
            Out.Add(who, number, taken);
            CoreLog.Info($"storage: {who} got {string.Join(", ", wants.Select(w => $"{w.Count} of {w.Item}"))} from {taken.Select(t => t.Item1).Distinct().Count()} place(s)");
            return true;
        }

        CoreLog.Fail("storage: a shelf did not give what lay on it, everything goes back");
        foreach (var (store, part) in taken)
            PutBack(store, part, place);
        return false;
    }

    private static void PutBack(Stores.Store store, Things things, Vector3? player)
    {
        _count.Back += things.Count;
        Stores.GiveBack(store, things, player ?? LocalPlayer.Transform.position);
    }

    /// <summary>Who left before the things arrived does not have them.</summary>
    private static void TakeBack()
    {
        var here = Session.Welcome.Select(w => w.Who).Append(Session.Myself).ToHashSet();
        foreach (var (store, things) in Out.TakeBack(here.Contains))
            PutBack(store, things, null);
    }

    private static void Given(string text)
    {
        if (StorageTalk.Read(text) is not ("given", var number, var things))
            return;
        var waiting = _waiting?.Number == number ? _waiting : null;
        if (waiting != null)
            _waiting = null;
        _nextScan = _nextLook = _nextBuild = 0f;
        if (things.Count == 0)
        {
            _count.Refused++;
            // At a blueprint the next look finds out by itself.
            if (waiting?.Offer != null)
                Say("That is not in storage any more.");
            else
                _nextBuild = Time.realtimeSinceStartup + NothingThere;
            return;
        }

        // Also when the answer comes late: the things are out of the shelf.
        var left = new List<Things>();
        foreach (var (item, count) in things)
        {
            var got = CartItems.Add(Cart.Key(item), count);
            _count.Fetched += got;
            if (got < count)
                left.Add(new Things(item, count - got));
        }

        var thanks = StorageTalk.Got(number, left);
        if (!BoltNetwork.isClient)
            OnHost(Session.Myself, thanks);
        else
            Session.Ask(TalkName, thanks);
        if (left.Count == 0 && waiting?.Offer != null)
            LayOnMat(waiting.Offer);
    }

    private static void Say(string text)
    {
        _said = text;
        SonsSdk.SonsTools.ShowMessage(text, 3f);
    }

    // ---- tests ----

    public static string Test(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var number = words.Length > 1 && int.TryParse(words[^1], out var n) ? n : 1;
        var item = words.Length > 1 && int.TryParse(words[1], out var i) ? i : 0;
        string Check(bool good, string about) => $"{(good ? "PASS" : "FAIL")} {about}";
        switch (words.FirstOrDefault())
        {
            case "status":
                var near = Stores.Near(LocalPlayer.Transform.position, StorageRules.Reach);
                return $"INFO {(Settings.StorageCraftOn ? "on" : "off")}, {Stores.Count} place(s) known, {near.Count} near; fetched {_count.Fetched}, crafts {_count.Crafts}, refused {_count.Refused}, back {_count.Back}, " +
                       $"on the way {Out.Count}; offers {Offers.Count}{(Offers.Count == 0 ? "" : $": {string.Join(" / ", Offers.Select(Describe))}")}; prompt {StoragePrompt.Describe()}; last message \"{_said}\"";
            case "count":
                _count = default;
                return "PASS counted from now on";
            case "has" when words.Length == 3:
                var there = Stores.Near(LocalPlayer.Transform.position, StorageRules.Reach).Sum(s => s.Plain(item));
                return Check(there == number, $"{there} {CartItems.NameOf(item)} in storage near");
            case "bag" when words.Length == 3:
                return Check(CartItems.CountOf(item) == number, $"{CartItems.CountOf(item)} {CartItems.NameOf(item)} in the bag");
            case "mat" when words.Length == 3:
                var lies = Mat?.GetIngredientCount(item) ?? 0;
                return Check(lies == number, $"{lies} {CartItems.NameOf(item)} on the mat");
            case "offers":
                return Check(Offers.Count >= number, $"{Offers.Count} offer(s){(Offers.Count == 0 ? "" : $", first {Describe(Offers[0])}")}");
            case "nooffer":
                return Check(Offers.Count == 0, $"{Offers.Count} offer(s)");
            case "prompt":
                return Check(StoragePrompt.Visible, StoragePrompt.Describe());
            case "noprompt":
                return Check(!StoragePrompt.Visible, StoragePrompt.Describe());
            case "take":
                // The offer that makes this item, otherwise the one that is shown.
                var which = item == 0 ? _chosen : Offers.FindIndex(o => Makes(o.Recipe, item));
                return which < 0 || which >= Offers.Count ? "FAIL no such offer" : Check(FetchForMat(which), "asked");
            case "fetched":
                return Check(_count.Fetched >= number, $"{_count.Fetched} fetched");
            case "refused":
                return Check(_count.Refused >= number, $"{_count.Refused} refused");
            case "none":
                return Check(Out.Count == 0 && _waiting == null, $"{Out.Count} on the way");
            case "ask":
                // Past the prompt: what a dishonest or late guest might send.
                var wish = StorageTalk.Read($"take|1|{string.Join(',', words.Skip(1))}");
                if (wish == null)
                    return "PASS the host would not even read it";
                return Check(Ask(wish.Value.Things, null, IntPtr.Zero), "asked");
            case "on" or "off":
                if (BoltNetwork.isClient)
                    return "FAIL the host's setting counts";
                Settings.StorageCraft.Value = words[0] == "on";
                return $"PASS craft from storage: {words[0]}";
            default:
                return "FAIL core storage status, count, on, off, has ITEM N, bag ITEM N, mat ITEM N, offers N, nooffer, prompt, noprompt, take, take ITEM, fetched N, refused N, none, ask ITEM:N";
        }
    }

    private static bool Makes(CraftingRecipe recipe, int item)
    {
        foreach (var result in recipe._resultingItems)
        {
            if (result != null && result.Id == item)
                return true;
        }

        return false;
    }
}
