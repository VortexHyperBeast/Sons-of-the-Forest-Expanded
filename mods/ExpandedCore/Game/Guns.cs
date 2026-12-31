using System.Reflection;
using HarmonyLib;
using Sons.Ai.Vail;
using Sons.Weapon;
using Sons.Wearable.Armour;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// Guns that feel like guns. The PC that shoots sees the hit: there armour breaks and lets the bullet through. The hits of all
/// players meet in <c>VailActor.ServerProcessImpact</c> on the host, and only there the damage is decided, by <see cref="GunRules"/>.
/// </summary>
internal sealed class Guns : IFeature
{
    private const float FinishAfter = 1f;
    private const int MostLines = 60;
    private const float GuestNear = 6f;
    private const float PushOff = 5f;
    private const float LyingHead = 0.6f; // Metres above his feet. Crouching is about 0.8.

    public static readonly Type[] GameTypes =
    {
        typeof(DamageNode), typeof(DamageController), typeof(NpcArmourPiece), typeof(NpcArmourSystem), typeof(ProjectileImpactData), typeof(IImpactData),
        typeof(IImpactSender), typeof(IDamageCallbackSender), typeof(MonoBehaviourStimuli), typeof(ImpactType), typeof(ImpactProjectileType),
    };

    /// <summary>A bullet of this PC while the game works on it.</summary>
    private sealed class Shot
    {
        public DamageNode Node;
        public VailActor Actor;
        public DamageNode Body;
        public NpcArmourPiece Piece;
        public bool Armour;
        public bool Arrived;
        public Vector3 Velocity;
        public int Bullet;
    }

    /// <summary>A hit on the host while the game works on it.</summary>
    private sealed class Hit
    {
        public VailActor Actor;
        public float Share;
        public Zone Zone;
        public bool Armoured;
        public bool Lethal;
        public bool OnlyWatched;
        public bool ByVirginia;
        public DamageNode Pierced; // Armour that this PC still has to take off, or the body part under it.
        public bool Done;
        public float Dealt;
        public float Before;
    }

    private static readonly SafeMode Safe = new();
    private static readonly Blasts Blasts = new();
    private static readonly List<(VailActor Actor, float At)> Headshots = new();
    private static readonly List<(NpcArmourPiece Piece, VailActor Actor, Vector3 Push, string By)> Loose = new();
    private static readonly Queue<string> Lines = new();
    private static bool _patched;
    private static int _lastBullet;
    private static Shot _shot;
    private static Hit _hit;

    public string Name => "guns";
    public float Rest => Headshots.Count > 0 || Loose.Count > 0 || LegShots.IsBusy ? 0f : 0.1f;

    /// <summary>Only tests switch it on: every hit in the log.</summary>
    public static bool Watching { get; private set; }

    /// <summary>Bullets of this PC that hit an enemy since the test began.</summary>
    public static int OwnHits { get; private set; }

    /// <summary>Where the last of them hit.</summary>
    public static Zone OwnZone { get; private set; }

    /// <summary>Enemies the host saw die by a gun since the test began.</summary>
    public static int OwnKills { get; private set; }
    public static int GuestKills { get; private set; }

    /// <summary>Whose hits took armour off here since the test began: "Virginia", "a guest".</summary>
    private static readonly List<string> Stripped = new();

    private static bool On => _patched && !Safe.Off && Settings.GunsOn && Session.Ready;

    /// <summary>By hand and not with the others, so that a changed game only costs this feature.</summary>
    public static void Patch(HarmonyLib.Harmony harmony)
    {
        try
        {
            Patch(harmony, typeof(DamageNode), nameof(DamageNode.OnImpact), nameof(BeforeImpact), nameof(AfterImpact));
            Patch(harmony, typeof(VailActor), nameof(VailActor.OnImpactClient), nameof(BeforeSending), null);
            Patch(harmony, typeof(VailActor), nameof(VailActor.ServerProcessImpact), nameof(BeforeHit), nameof(AfterHit));
            Patch(harmony, typeof(VailActor), nameof(VailActor.DamageActor), nameof(BeforeDamage), null);
            _patched = true;
        }
        catch (Exception e)
        {
            CoreLog.Fail($"guns: stay as in the game: {e}");
        }
    }

    private static void Patch(HarmonyLib.Harmony harmony, Type type, string method, string before, string after)
    {
        HarmonyMethod Mine(string name) => name == null ? null : new HarmonyMethod(typeof(Guns).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static));
        harmony.Patch(AccessTools.Method(type, method) ?? throw new MissingMethodException(type.Name, method), Mine(before), Mine(after));
    }

    public void Reset()
    {
        Safe.Reset();
        Blasts.Clear();
        Headshots.Clear();
        Loose.Clear();
        _shot = null;
        _hit = null;
        Watching = false;
        LegShots.Reset();
    }

    /// <summary>A headshot is death, not a long dying on the ground.</summary>
    public void Update(float now)
    {
        LegShots.Update(now);
        DropLoose();
        for (var i = Headshots.Count - 1; i >= 0; i--)
        {
            var (actor, at) = Headshots[i];
            if (now < at)
                continue;
            Headshots.RemoveAt(i);
            if (actor == null || !actor.isActiveAndEnabled || actor.IsDead())
                continue;
            Note($"{actor.TypeId} {actor.UniqueId} was still {actor.GetState()._name} after a headshot, now dead");
            actor.SetCurrentState(State.Dead, false);
        }
    }

    // ---- the PC that shoots ----

    private static void BeforeImpact(DamageNode __instance, IImpactSender sender, IImpactData impactData, out bool __state)
    {
        __state = false;
        if (!On && !Watching)
            return;
        try
        {
            var data = impactData?.TryCast<ProjectileImpactData>();
            // Armour hands the same bullet on to the body behind it, inside its own call: still one shot, at the armour.
            if (_shot != null && data != null && data.GetUniqueId() == _shot.Bullet)
                return;
            _shot = null;
            if (data == null || GunRules.GunOf((int)data.ImpactType, (int)data.ProjectileType) == Gun.None || !IsMine(sender))
                return;
            var actor = __instance.GetComponentInParent<VailActor>();
            if (actor == null || VictimOf(actor) == Victim.Other || actor.IsDead())
                return;
            OwnHits++;
            OwnZone = ZoneOf(__instance);
            if (!On)
                return;
            var piece = PieceOf(__instance, actor);
            // The body part is looked up now: when the armour breaks it lets go of him.
            _shot = new Shot { Node = __instance, Body = BodyOf(__instance), Actor = actor, Piece = piece, Armour = piece != null || __instance.IsArmour(), Velocity = data.Velocity, Bullet = data.GetUniqueId() };
            __state = true;
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    private static void AfterImpact(IImpactData impactData, bool __state)
    {
        if (!__state)
            return;
        var shot = _shot;
        _shot = null;
        if (shot == null)
            return;
        try
        {
            var data = impactData.Cast<ProjectileImpactData>();
            var bullet = data.GetUniqueId();
            // Armour can swallow a whole hit, then nobody hears of it. The game also leaves out a bullet that it has counted already.
            var swallowed = !shot.Arrived && shot.Armour && bullet != _lastBullet && shot.Actor != null && !shot.Actor.IsDead();
            _lastBullet = bullet;
            if (Watching)
                Note($"shot at {shot.Actor.TypeId} {shot.Actor.UniqueId}, part {(shot.Node == null ? "gone" : NameOf(shot.Node))}, armour {shot.Armour}, {(shot.Arrived ? "counted by the game" : swallowed ? "swallowed by the armour, sent on" : "not counted by the game")}");
            if (swallowed)
            {
                _shot = shot; // Still this bullet.
                var body = shot.Body;
                if (BoltNetwork.isClient)
                    shot.Actor.OnImpactClient(body.Cast<IDamageCallbackSender>(), impactData);
                else
                    shot.Actor.OnImpactServer(body, impactData);
            }

            // What the game does itself when armour breaks: everybody hears of it.
            // A piece that broke is no longer part of him; the flag of its node alone does not say that it came off.
            if (shot.Piece != null && shot.Actor != null && shot.Piece.transform.IsChildOf(shot.Actor.transform))
            {
                var flag = shot.Node != null && shot.Node.IsBroken;
                shot.Piece.SendArmourBreakEvent(shot.Velocity);
                shot.Piece.BreakArmorPiece(shot.Velocity);
                if (Watching)
                    Note($"armour taken off, broken for the game before: {flag}, off now: {shot.Piece == null || !shot.Piece.transform.IsChildOf(shot.Actor.transform)}");
            }
            else if (Watching && shot.Armour)
            {
                Note($"armour {(shot.Piece == null ? "is gone or has no piece" : "came off by itself")}");
            }
        }
        catch (Exception e)
        {
            Failed(e);
        }
        finally
        {
            _shot = null;
        }
    }

    /// <summary>A guest tells the host about its hit. The host may not know the armour, but always the body part behind it.</summary>
    private static void BeforeSending(ref IDamageCallbackSender damageNode, IImpactData impactData)
    {
        if (_shot == null)
            return;
        _shot.Arrived = true;
        if (!_shot.Armour)
            return;
        try
        {
            var body = _shot.Body;
            if (body != null)
                damageNode = body.Cast<IDamageCallbackSender>();
            impactData.Cast<ProjectileImpactData>().WasBlockedByArmor = true;
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    // ---- the host ----

    private static void BeforeHit(VailActor __instance, DamageNode damageNode, ref float damage, MonoBehaviourStimuli sourceStimuli, ImpactType impactType, int subImpactType,
        ref bool wasBlocked, ref bool blockedByArmor, bool fromPlayer, bool fromPlayerTrap)
    {
        _hit = null;
        if (_shot != null)
            _shot.Arrived = true;
        if (fromPlayer)
            damage = Virginia.FromPlayer(__instance, damage);
        if ((!On && !Watching) || fromPlayerTrap)
            return;
        var byVirginia = !fromPlayer && impactType == ImpactType.Projectile && Virginia.IsHers(sourceStimuli, __instance);
        if (!fromPlayer && !byVirginia)
            return;
        try
        {
            var gun = GunRules.GunOf((int)impactType, subImpactType);
            if (gun == Gun.None || __instance.IsDead())
                return;
            if (gun == Gun.HeavyBullet && fromPlayer && sourceStimuli != null && Ak.IsShotBy(sourceStimuli.transform.root))
                gun = Gun.Assault;
            var victim = VictimOf(__instance);
            var zone = ZoneOf(damageNode);
            var armoured = blockedByArmor || _shot is { Armour: true } || (damageNode != null && damageNode.IsArmour());
            var distance = sourceStimuli == null ? 0f : Vector3.Distance(sourceStimuli.transform.position, __instance.transform.position);
            var share = On ? GunRules.Share(gun, zone, victim, armoured, distance) : 0f;
            if (Watching)
                Note(FormattableString.Invariant($"hit {__instance.TypeId} {__instance.UniqueId} ({victim}) by {(byVirginia ? "Virginia" : IsMe(sourceStimuli) ? "the host" : "a guest")}, {gun}, part {(damageNode == null ? "unknown" : NameOf(damageNode))} = {zone}, armour {armoured}, blocked {wasBlocked}, {distance:0} m, the game's damage {damage:0.#}, health {__instance.GetHealth():0.#} of {__instance.GetMaxHealth():0.#}, {(share > 0f ? $"ours {Math.Min(share, 1f) * 100f:0} %" : "left to the game")}"));
            if (share <= 0f)
            {
                if (Watching)
                    _hit = new Hit { Actor = __instance, OnlyWatched = true, ByVirginia = byVirginia };
                return;
            }

            var lethal = share >= GunRules.Kill;
            if (gun == Gun.Buckshot && !lethal)
                share = Blasts.Add(__instance.UniqueId, sourceStimuli == null ? 0 : sourceStimuli.GetInstanceID(), share, Time.realtimeSinceStartup);
            _hit = new Hit { Actor = __instance, Share = share, Zone = zone, Armoured = armoured, Lethal = lethal, ByVirginia = byVirginia };
            // This player's own shots take armour off in AfterImpact. Nobody does it here for guests: the game tells only guests
            // about broken armour (CoopClientCallbacks). Virginia's bullets come here and never pass BeforeImpact as ours.
            if (armoured && (byVirginia || !IsMe(sourceStimuli)))
                _hit.Pierced = damageNode;
            // Bullets are not stopped by a raised arm or club, and a hit of nothing would be left out by the game.
            wasBlocked = false;
            blockedByArmor = false;
            damage = Math.Max(damage, 0.1f);
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    /// <summary>The last step before the health goes down: after the game's own factors for the kind of hit.</summary>
    private static void BeforeDamage(VailActor __instance, ref float damage, ref bool preventDeath)
    {
        var hit = _hit;
        if (hit == null || hit.Done || hit.Actor.Pointer != __instance.Pointer)
            return;
        hit.Done = true;
        try
        {
            var game = damage;
            hit.Before = __instance.GetHealth();
            if (hit.OnlyWatched)
            {
                hit.Dealt = damage;
                return;
            }

            damage = hit.Lethal ? hit.Before + 1f : GunRules.Damage(hit.Share, hit.Zone, hit.Armoured, game, __instance.GetMaxHealth());
            hit.Dealt = damage;
            if (hit.Lethal)
                preventDeath = false;
            // The game goes by this to know who killed somebody.
            if (!hit.ByVirginia)
                __instance._damageByPlayer += Math.Max(0f, damage - game);
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    private static void AfterHit(VailActor __instance, MonoBehaviourStimuli sourceStimuli)
    {
        var hit = _hit;
        if (hit == null)
            return;
        try
        {
            var skipped = !hit.Done;
            if (skipped && !hit.OnlyWatched)
                __instance.DamageActor(0f, false); // The amount is put in on the way.
            _hit = null;
            var health = __instance.GetHealth();
            if (hit.Lethal)
                Headshots.Add((__instance, Time.realtimeSinceStartup + FinishAfter));
            var killed = health <= 0f && hit.Before > 0f;
            if (hit.ByVirginia)
                VirginiaFight.HitBy(killed);
            else if (killed && IsMe(sourceStimuli))
                OwnKills++;
            else if (killed)
                GuestKills++;
            if (hit.Zone == Zone.Leg && !hit.OnlyWatched)
                LegShots.Hit(__instance);
            if (hit.Pierced != null && PieceOver(hit.Pierced, __instance) is { } piece)
            {
                var push = sourceStimuli == null ? Vector3.zero : (__instance.transform.position - sourceStimuli.transform.position).normalized * PushOff;
                // Not now: with a hit of Virginia the game still works on this very piece.
                Loose.Add((piece, __instance, push, hit.ByVirginia ? "Virginia" : "a guest"));
            }

            if (Watching)
                Note(FormattableString.Invariant($"  -> {hit.Dealt:0.#} damage{(skipped ? " (the game gave none)" : "")}, health {health:0.#}, state {__instance.GetState()._name}, dead {__instance.IsDead()}"));
        }
        catch (Exception e)
        {
            Failed(e);
        }
        finally
        {
            _hit = null;
        }
    }

    /// <summary>Takes armour off that somebody else's bullet went through, and tells every guest.</summary>
    private static void DropLoose()
    {
        foreach (var (piece, actor, push, by) in Loose)
        {
            if (piece == null || actor == null || !piece.transform.IsChildOf(actor.transform))
                continue;
            try
            {
                piece.SendArmourBreakEvent(push);
                piece.BreakArmorPiece(push);
                Stripped.Add(by);
                Note($"armour of {actor.TypeId} {actor.UniqueId} taken off after a hit by {by}, off now: {piece == null || !piece.transform.IsChildOf(actor.transform)}");
            }
            catch (Exception e)
            {
                Failed(e);
            }
        }

        Loose.Clear();
    }

    /// <summary>
    /// The piece that a hit went through. A guest only names the body part, and two parts may share a number: the same one first.
    /// </summary>
    private static NpcArmourPiece PieceOver(DamageNode hit, VailActor actor)
    {
        if (hit.IsArmour())
            return PieceOf(hit, actor);
        NpcArmourPiece alike = null;
        foreach (var piece in actor.GetComponentsInChildren<NpcArmourPiece>())
        {
            var node = piece.DamageNode;
            if (node == null || Loose.Any(l => l.Piece != null && l.Piece.Pointer == piece.Pointer))
                continue;
            var body = BodyOf(node);
            if (body.Pointer == hit.Pointer)
                return piece;
            if (alike == null && body.GetId() == hit.GetId())
                alike = piece;
        }

        return alike;
    }

    // ---- both ----

    private static bool IsMine(IImpactSender sender)
    {
        var source = sender?.GetSourceStimuli();
        return source != null && !Server.IsDedicated && source.transform.root == LocalPlayer.Transform.root;
    }

    private static bool IsMe(MonoBehaviourStimuli source) => source != null && !Server.IsDedicated && source.transform.root == LocalPlayer.Transform.root;

    internal static Victim VictimOf(VailActor actor) => actor.ClassId switch
    {
        VailActorClassId.Cannibal => GunRules.IsBig(actor.TypeId.ToString()) ? Victim.BigCannibal : Victim.Cannibal,
        VailActorClassId.Creepy => actor.TypeId switch
        {
            VailActorTypeId.Baby or VailActorTypeId.MrPuffy or VailActorTypeId.MissPuffy or VailActorTypeId.Demon or VailActorTypeId.CreepyVirginia => Victim.SmallMutant,
            VailActorTypeId.BossMutant or VailActorTypeId.DemonBoss or VailActorTypeId.PuffyBossMale or VailActorTypeId.PuffyBossFemale => Victim.Boss,
            _ => Victim.BigMutant,
        },
        _ => Victim.Other,
    };

    /// <summary>The piece that a hit collider belongs to. Its node does not have to be below the piece.</summary>
    private static NpcArmourPiece PieceOf(DamageNode node, VailActor actor)
    {
        var above = node.GetComponentInParent<NpcArmourPiece>();
        if (above != null || !node.IsArmour())
            return above;
        foreach (var piece in actor.GetComponentsInChildren<NpcArmourPiece>())
        {
            if (piece.DamageNode != null && piece.DamageNode.Pointer == node.Pointer)
                return piece;
        }

        return null;
    }

    /// <summary>The body part under a piece of armour, or the part itself.</summary>
    private static DamageNode BodyOf(DamageNode node)
    {
        var body = node.GetParentNode();
        if (body == null && node.transform.parent != null)
            body = node.transform.parent.GetComponentInParent<DamageNode>();
        return body == null ? node : body;
    }

    private static Zone ZoneOf(DamageNode node)
    {
        if (node == null)
            return Zone.Body;
        var body = BodyOf(node);
        return GunRules.ZoneOf(body.GetName(), node.GetName(), body.gameObject.name, node.gameObject.name);
    }

    private static string NameOf(DamageNode node) => $"\"{node.GetName()}\" ({node.gameObject.name})";

    private static void Failed(Exception e)
    {
        _hit = null;
        CoreLog.Fail($"guns: {e}");
        if (Safe.Error(Time.realtimeSinceStartup))
            CoreLog.Fail("guns: too many errors, as in the game until the main menu");
    }

    internal static void Note(string text)
    {
        if (!Watching)
            return;
        CoreLog.Info($"guns: {text}");
        Lines.Enqueue(text);
        if (Lines.Count > MostLines)
            Lines.Dequeue();
    }

    // ---- tests ----

    /// <summary>"watch", "on", "off", "last", "shots", "kills guest 3", "kills me 3", "parts fat".</summary>
    public static string Test(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        switch (words.FirstOrDefault())
        {
            case "watch":
                Watching = true;
                Count();
                return On ? "PASS every hit is in the log now" : $"FAIL off: patched {_patched}, setting {Settings.GunsOn}, too many errors {Safe.Off}, connection {Session.Ready}";
            case "count":
                Count();
                return "PASS hits and kills are counted from now on";
            case "guest":
                return GuestIsNear();
            case "falls":
                return Nearest(words.Skip(1).FirstOrDefault() ?? "") is { } actor && !BoltNetwork.isClient ? LegShots.StartTrial(actor) : "FAIL no enemy near, or not the host";
            case "fallen":
                return LegShots.TrialResult();
            case "staggered":
                return $"{(LegShots.LastReacted ? "PASS" : "FAIL")} {LegShots.Last}";
            case "zone":
                return $"INFO {OwnZone}";
            case "stripped" when words.Length > 1:
                var pieces = Stripped.Count(by => by.Contains(words[1], StringComparison.OrdinalIgnoreCase));
                return $"{(pieces > 0 ? "PASS" : "FAIL")} {pieces} pieces of armour taken off after hits by {words[1]}";
            case "lying":
                return Lying(Nearest(words.Skip(1).FirstOrDefault() ?? ""));
            case "bare" when words.Length > 1 && Enum.TryParse<Zone>(words[1], true, out var zone):
                return Bare(Nearest(words.Skip(2).FirstOrDefault() ?? ""), zone);
            case "fell":
                return $"{(LegShots.LastFell ? "PASS" : "FAIL")} {LegShots.Last}";
            case "on" or "off":
                if (BoltNetwork.isClient)
                    return "FAIL the host's setting counts";
                Settings.Guns.Value = words[0] == "on";
                return $"PASS stronger guns are {words[0]}";
            case "last":
                return $"INFO {string.Join(" | ", Lines.TakeLast(4))}";
            case "shots":
                return $"INFO {OwnHits}";
            case "kills" when words.Length == 3 && int.TryParse(words[2], out var wanted):
                var kills = words[1] == "guest" ? GuestKills : OwnKills;
                return $"{(kills >= wanted ? "PASS" : "FAIL")} {kills} of {wanted} killed by {(words[1] == "guest" ? "guests" : "this player")} with guns";
            case "parts":
                return Parts(words.Skip(1).FirstOrDefault() ?? "");
            default:
                return "FAIL core guns watch, count, on, off, last, shots, kills guest 3, kills me 3, parts fat, guest, falls, fallen, fell, staggered, zone, lying, bare body, stripped guest, stripped virginia";
        }
    }

    private static void Count()
    {
        OwnHits = OwnKills = GuestKills = 0;
        Lines.Clear();
        Stripped.Clear();
        LegShots.ForgetLast();
    }

    /// <summary>The guest's sign in a test that it is ready: it comes to the host.</summary>
    private static string GuestIsNear()
    {
        if (BoltNetwork.isClient)
            return "FAIL only the host can do this";
        var away = float.MaxValue;
        foreach (var player in Endnight.Utilities.PlayerLocation._players)
        {
            if (player != null && player.transform.root != LocalPlayer.Transform.root)
                away = Math.Min(away, Vector3.Distance(player.transform.position, LocalPlayer.Transform.position));
        }

        return away == float.MaxValue ? "FAIL no guest" : FormattableString.Invariant($"{(away < GuestNear ? "PASS" : "FAIL")} the guest is {away:0} m away");
    }

    private static VailActor Nearest(string type) => VailActorManager.GetActiveActors()
        .Where(a => a != null && VictimOf(a) != Victim.Other && !a.IsDead() && a.TypeId.ToString().Contains(type, StringComparison.OrdinalIgnoreCase))
        .MinBy(a => Vector3.Distance(a.transform.position, LocalPlayer.Transform.position));

    /// <summary>What this PC sees, also a guest: is the nearest enemy on the ground?</summary>
    private static string Lying(VailActor actor)
    {
        if (actor == null)
            return "FAIL no enemy near";
        var height = LegShots.SeenHead(actor);
        return FormattableString.Invariant($"{(height < LyingHead ? "PASS" : "FAIL")} the head of {actor.TypeId} is {height:0.00} m above his feet on this PC");
    }

    /// <summary>What this PC sees, also a guest: does the nearest enemy wear nothing there?</summary>
    private static string Bare(VailActor actor, Zone zone)
    {
        if (actor == null)
            return "FAIL no enemy near";
        var worn = new List<string>();
        foreach (var piece in actor.GetComponentsInChildren<NpcArmourPiece>())
        {
            if (piece.DamageNode != null && ZoneOf(piece.DamageNode) == zone)
                worn.Add($"{piece.gameObject.name} (slot {piece._slotId})");
        }

        return $"{(worn.Count == 0 ? "PASS" : "FAIL")} {actor.TypeId} wears {(worn.Count == 0 ? "nothing" : string.Join(", ", worn))} on the {zone.ToString().ToLowerInvariant()} on this PC";
    }

    private static string Parts(string type)
    {
        var actor = Nearest(type);
        if (actor == null)
            return $"FAIL no enemy \"{type}\" near";
        var parts = new List<string>();
        foreach (var node in actor.GetComponentsInChildren<DamageNode>())
            parts.Add($"{NameOf(node)} id {node.GetId()} = {ZoneOf(node)}{(node.IsArmour() ? " armour" : "")}");
        return $"{(parts.Any(p => p.Contains($"= {Zone.Head}")) ? "PASS" : "FAIL no head:")} {actor.TypeId} is a {VictimOf(actor)}: {string.Join(", ", parts)}";
    }
}
