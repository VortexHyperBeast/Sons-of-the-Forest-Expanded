using ExpandedCore;
using Sons.Ai.Vail;
using Sons.Weapon;
using Sons.Wearable.Armour;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedTestConsole;

/// <summary>
/// Fires real bullets of the real gun in the player's hand, but the script aims: the bullet starts close to the wanted body part,
/// on a side where nothing is in the way. From there on everything is the game's own work, on the host and on a guest.
/// </summary>
internal static class Shooting
{
    private const float Muzzle = 2f;
    private const float FindTime = 20f;
    private const float ShotTime = 12f;
    private const float WatchAfter = 6f;
    private const float ClimbTime = 45f; // He sits on a tree or a rock for 12 s and more.
    private const float Near = 60f;
    private const int MostMisses = 6;

    /// <summary>Ids from public item lists. The gun's own data must know the ammo.</summary>
    private static readonly Dictionary<string, (int Gun, int Ammo)> Guns = new()
    {
        ["pistol"] = (355, 362), ["revolver"] = (386, 362), ["rifle"] = (361, 387), ["shotgun"] = (358, 364), ["slug"] = (358, 363), ["ak"] = (8395, 387),
    };

    private const string Usage = "shoot pistol|revolver|rifle|shotgun|slug|ak head|body|arm|leg|helmet|plate 1|1-2|lives|any [type], such as: shoot pistol body 3-4 heavy";

    public static IEnumerable<Step> Shoot(string[] words)
    {
        World.RequireWorld();
        if (words.Length is < 3 or > 4 || !Guns.TryGetValue(words[0], out var gun) || words[1] is not ("head" or "body" or "arm" or "leg" or "helmet" or "plate"))
            throw new CommandFailed(Usage);
        var (least, most) = ParseShots(words[2]);
        foreach (var step in Hold(gun.Gun, gun.Ammo))
            yield return step;
        var weapon = Held(gun.Gun);
        var ammo = weapon.GetAmmo().GetProperties();
        ConsoleLog.Info($"{words[0]}: {ammo.ProjectileInfo.ImpactType} {ammo.ProjectileInfo.ProjectileType}, damage {ammo.ProjectileInfo.muzzleDamage:0.#}, pellets {(ammo.ScatterShot ? ammo.ScatterShotCount : 1f):0}");

        var type = words.Length > 3 ? words[3] : "";
        yield return Step.Until($"a living enemy \"{type}\"", FindTime, () => Target(type) != null);
        var target = Target(type);
        var name = $"{target.TypeId} {target.UniqueId}";
        // A target that gets away counts as an error, not as a survivor.
        var shots = 0;
        var strays = 0;
        for (var misses = 0; shots < Math.Max(most, 1);)
        {
            Aim aim = null;
            var moved = 0f;
            // A leg shot does nothing special on a tree, so it would test nothing. Only the host knows his state.
            var onFeet = words[1] == "leg" && !BoltNetwork.isClient;
            yield return Step.WaitUpTo(onFeet ? ClimbTime : ShotTime, () =>
            {
                if (Gone(target))
                    return true;
                if (onFeet && !GunRules.CanFall(target.GetState()._name))
                    return false;
                if (Time.realtimeSinceStartup > moved + 3f && Vector3.Distance(target.transform.position, LocalPlayer.Transform.position) > 7f)
                {
                    moved = Time.realtimeSinceStartup;
                    PlayerTeleportUtil.GotoPosition(target.transform.position + Side(shots + misses) * 4f + Vector3.up * 0.5f);
                    return false; // The gun has to come along first.
                }

                aim = FindAim(target, words[1], weapon);
                if (aim == null)
                    return false;
                Fire(weapon, ammo, aim);
                return true;
            });
            if (Gone(target))
                break;
            if (aim == null)
                throw new CommandFailed($"no free line to the {words[1]} of {name}, state {target.GetState()?._name}. {Parts(target)}");
            var before = aim.HitsBefore;
            yield return Step.WaitUpTo(1f, () => OwnHits() > before);
            if (OwnHits() == before)
            {
                if (++misses >= MostMisses)
                    throw new CommandFailed($"{misses} bullets flew past the {words[1]} of {name}, or the core did not see the hits");
                continue;
            }

            // He moves on while the bullet flies, and an arm can come in between.
            if (Strayed(words[1], words[0]) is { } other)
            {
                ConsoleLog.Info($"the bullet hit the {other}, that does not count");
                strays++; // It hurt him all the same, so he may die earlier.
                if (++misses >= MostMisses)
                    throw new CommandFailed($"{misses} bullets did not hit the {words[1]} of {name}");
                yield return Step.WaitUpTo(1.2f, () => Gone(target));
                continue;
            }

            shots++;
            ConsoleLog.Info($"shot {shots} into {aim.Part}");
            if (shots >= Math.Max(least, 1))
                yield return Step.WaitUpTo(shots >= most ? WatchAfter : 2.5f, () => Gone(target));
            else
                yield return Step.Wait(1.2f);
        }

        if (target == null)
            throw new CommandFailed($"{name} disappeared after {shots} shot(s), so nobody knows");
        var dead = target.IsDead();
        var result = $"{name} is {(dead ? "dead" : $"alive, state {target.GetState()._name}, lying {target.IsProne()}")} after {shots} shot(s)" +
                     (BoltNetwork.isClient ? "" : FormattableString.Invariant($", health {target.GetHealth():0.#} of {target.GetMaxHealth():0.#}"));
        ConsoleLog.Info($"{result}. {CoreCommands.Ask("guns last")}");
        if (words[2] == "any")
            yield break;
        var good = words[2] == "lives" ? !dead : dead && shots >= Math.Max(1, least - strays) && shots <= most;
        if (!good)
            throw new CommandFailed($"{result}, expected {words[2]}{(strays > 0 ? $", {strays} more went astray" : "")}");
    }

    /// <summary>
    /// Puts armour on the nearest enemy until it has a helmet. This PC only: on a guest it tests the way of a hit through
    /// armour that only the shooter sees, on the host the normal one.
    /// </summary>
    public static IEnumerable<Step> Armour(string type, int tier)
    {
        World.RequireWorld();
        yield return Step.Until($"a living enemy \"{type}\"", FindTime, () => Target(type) != null);
        var target = Target(type);
        var system = target.GetComponentInChildren<NpcArmourSystem>(true) ?? throw new CommandFailed($"{target.TypeId} can wear no armour");
        for (var seed = 1; seed <= 40; seed++)
        {
            system.SetCurrentTier((NpcArmourSystem.Tier)tier, seed);
            yield return Step.Wait(0.3f); // The pieces start in the next frame.
            var pieces = Pieces(target);
            if (!pieces.Any(p => IsOn(p, Zone.Head)))
                continue;
            ConsoleLog.Info($"{target.TypeId} {target.UniqueId} wears {string.Join(", ", pieces.Select(p => $"{p.gameObject.name} (slot {p._slotId}, {ZoneOf(p.DamageNode)})"))}");
            yield break;
        }

        throw new CommandFailed($"no helmet of tier {tier} for {target.TypeId}. {Parts(target)}");
    }

    private sealed record Aim(Vector3 From, Vector3 Direction, string Part, int HitsBefore);

    private static int OwnHits()
    {
        var answer = CoreCommands.Ask("guns shots");
        return int.TryParse(answer.Split(' ').Last(), out var hits) ? hits : throw new CommandFailed(answer);
    }

    /// <returns>What a single bullet for the head, the body or a leg hit instead, null when it went where it should.</returns>
    private static string Strayed(string part, string gun)
    {
        if (gun == "shotgun" || part is not ("head" or "helmet" or "leg" or "body"))
            return null;
        var hit = CoreCommands.Ask("guns zone").Split(' ').Last();
        return hit.Equals(part switch { "leg" => "Leg", "body" => "Body", _ => "Head" }, StringComparison.OrdinalIgnoreCase) ? null : hit.ToLowerInvariant();
    }

    private static (int Least, int Most) ParseShots(string text)
    {
        if (text is "lives" or "any")
            return (1, 1);
        var parts = text.Split('-');
        if (int.TryParse(parts[0], out var least) && int.TryParse(parts[^1], out var most) && least >= 1 && most >= least && most <= 20)
            return (least, most);
        throw new CommandFailed(Usage);
    }

    // ---- the gun ----

    private static IEnumerable<Step> Hold(int gun, int ammoId)
    {
        var inventory = LocalPlayer.Inventory;
        foreach (var id in new[] { gun, ammoId })
        {
            if (World.Amount(id) < (id == gun ? 1 : 20))
                inventory.AddItem(id, id == gun ? 1 : 20, true, false, null);
        }

        if (Held(gun) == null)
        {
            inventory.TryEquip(gun, false, false, false);
            yield return Step.Until($"{World.FindItem(gun.ToString()).Name} in the hand", 15f, () => Held(gun) != null);
            yield return Step.Wait(1.5f);
        }

        var ammo = Held(gun).GetAmmo();
        ammo.SetItemType(ammoId);
        var wanted = World.FindItem(ammoId.ToString())._ammoProperties;
        if (wanted == null)
            throw new CommandFailed($"item {ammoId} is no ammo");
        ammo.SetAmmoProperties(wanted);
        if (ammo.GetProperties() == null || ammo.GetProperties().ProjectileInfo == null)
            throw new CommandFailed($"the gun has no data for ammo {ammoId}");
    }

    private static RangedWeapon Held(int gun)
    {
        foreach (var weapon in LocalPlayer.Transform.root.GetComponentsInChildren<RangedWeapon>())
        {
            if (weapon._weaponItemId == gun || (weapon.ItemData != null && weapon.ItemData._id == gun))
                return weapon;
        }

        return null;
    }

    private static void Fire(RangedWeapon weapon, AmmoProperties ammo, Aim aim)
    {
        // The bullet starts where these are at this moment; right after it they are back in the hand.
        var starts = new[] { weapon.GetProjectileTransform(), weapon.GetProjectileVisualTransform(), weapon.physicalSpawnPoint, weapon.visualSpawnPoint }
            .Where(t => t != null).GroupBy(t => t.GetInstanceID()).Select(g => g.First()).Select(t => (Transform: t, t.position, t.rotation)).ToList();
        var look = Quaternion.LookRotation(aim.Direction);
        try
        {
            foreach (var start in starts)
                start.Transform.SetPositionAndRotation(aim.From, look);
            var blast = UnityEngine.Random.Range(1, int.MaxValue);
            var pellets = ammo.ScatterShot ? Math.Max(1, (int)ammo.ScatterShotCount) : 1;
            var cone = ammo.ScatterShot ? ammo.ScatterShotConeAngleDegrees / 2f : 0f;
            for (var i = 0; i < pellets; i++)
            {
                var spread = Quaternion.Euler(UnityEngine.Random.Range(-cone, cone), UnityEngine.Random.Range(-cone, cone), 0f);
                weapon.Shoot(look * spread * Vector3.forward, 0f, blast);
            }
        }
        finally
        {
            // A parent may be in the list too, so twice is safer.
            for (var i = 0; i < 2; i++)
            {
                foreach (var start in starts)
                    start.Transform.SetPositionAndRotation(start.position, start.rotation);
            }
        }
    }

    // ---- the target ----

    private static VailActor Target(string type) => VailActorManager.GetActiveActors()
        .Where(a => a != null && a.ClassId is VailActorClassId.Cannibal or VailActorClassId.Creepy && !a.IsDead())
        .Where(a => IsKind(a, type) && Vector3.Distance(a.transform.position, LocalPlayer.Transform.position) < Near)
        .MinBy(a => Vector3.Distance(a.transform.position, LocalPlayer.Transform.position));

    /// <summary>"heavy" is what the game makes of "spawn heavy", one of two types.</summary>
    private static bool IsKind(VailActor actor, string kind)
    {
        var type = actor.TypeId.ToString();
        return kind switch
        {
            "" or "any" => true,
            "big" => GunRules.IsBig(type),
            "heavy" => type is "HeavyMale" or "FacelessMale",
            _ => type.Contains(kind, StringComparison.OrdinalIgnoreCase),
        };
    }

    private static bool Gone(VailActor target) => target == null || !target.isActiveAndEnabled || target.IsDead();

    private static Vector3 Side(int number) => Quaternion.Euler(0f, number * 75f, 0f) * Vector3.forward;

    /// <summary>A place 2 m from the part from which a bullet hits exactly this part first.</summary>
    private static Aim FindAim(VailActor target, string what, RangedWeapon weapon)
    {
        int mask = weapon.GetHitMask();
        foreach (var node in Nodes(target, what))
        {
            var collider = ColliderOf(node);
            if (collider == null || !collider.enabled || !node.enabled)
                continue;
            var middle = collider.bounds.center;
            // The player's side first, then around and from above.
            var first = LocalPlayer.Transform.position - middle;
            first.y = 0f;
            first = first.sqrMagnitude < 0.01f ? Vector3.forward : first.normalized;
            for (var height = 0; height < 3; height++)
            for (var turn = 0; turn < 8; turn++)
            {
                var side = Quaternion.AngleAxis(turn * 45f, Vector3.up) * first + Vector3.up * (height * 0.6f);
                var from = middle + side.normalized * Muzzle;
                if (Physics.CheckSphere(from, 0.05f, mask) || !Physics.Raycast(from, middle - from, out var hit, Muzzle * 2f, mask) || hit.collider.GetInstanceID() != collider.GetInstanceID())
                    continue;
                return new Aim(from, (middle - from).normalized, $"\"{node.GetName()}\" ({node.gameObject.name}){(node.IsArmour() ? ", armour" : "")}", OwnHits());
            }
        }

        return null;
    }

    private static IEnumerable<DamageNode> Nodes(VailActor target, string what)
    {
        if (what is "helmet" or "plate")
            return Pieces(target).Where(p => what == "helmet" == IsOn(p, Zone.Head)).Select(p => p.DamageNode);
        var zone = Enum.Parse<Zone>(what, true);
        return AllNodes(target).Where(n => !n.IsArmour() && ZoneOf(n) == zone);
    }

    private static List<DamageNode> AllNodes(VailActor target)
    {
        var nodes = new List<DamageNode>();
        foreach (var node in target.GetComponentsInChildren<DamageNode>())
            nodes.Add(node);
        return nodes;
    }

    private static List<NpcArmourPiece> Pieces(VailActor target)
    {
        var pieces = new List<NpcArmourPiece>();
        foreach (var piece in target.GetComponentsInChildren<NpcArmourPiece>())
        {
            if (piece.DamageNode != null)
                pieces.Add(piece);
        }

        return pieces;
    }

    private static bool IsOn(NpcArmourPiece piece, Zone zone) => ZoneOf(piece.DamageNode) == zone;

    private static Zone ZoneOf(DamageNode node)
    {
        var body = node.GetParentNode();
        if (body == null && node.IsArmour() && node.transform.parent != null)
            body = node.transform.parent.GetComponentInParent<DamageNode>();
        return GunRules.ZoneOf(body == null ? null : body.GetName(), node.GetName(), body == null ? null : body.gameObject.name, node.gameObject.name);
    }

    private static Collider ColliderOf(DamageNode node)
    {
        var collider = node.GetCollider;
        return collider != null ? collider : node.GetComponent<Collider>();
    }

    private static string Parts(VailActor target) =>
        $"Its parts: {string.Join(", ", AllNodes(target).Select(n => $"{n.GetName()} ({n.gameObject.name}) = {ZoneOf(n)}{(n.IsArmour() ? " armour" : "")}{(ColliderOf(n) == null ? " no collider" : "")}"))}";
}
