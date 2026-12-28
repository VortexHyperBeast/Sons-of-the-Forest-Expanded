using Sons.Ai.Vail;
using Sons.Ai.Vail.StimuliQueries;
using Sons.Multiplayer;
using TheForest;
using Sons.Weapon;
using TheForest.Utils;

namespace ExpandedTestConsole;

/// <summary>Gives Virginia guns and brings her or a player to the ground, to test what Expanded Core makes of it.</summary>
internal static class Virginia
{
    private const float NextToHer = 1f;

    /// <summary>The way of the game's own gift. Her weapons only exist on the host.</summary>
    public static IEnumerable<Step> Gun(string name)
    {
        World.RequireHost();
        var id = name switch { "pistol" => 355, "shotgun" => 358, _ => throw new CommandFailed("virginia gun pistol or virginia gun shotgun") };
        var her = Body();
        if (!her.IsEquipped(id))
            her.TryGiveItem(id, out _, null);
        yield return Step.Until($"Virginia to have the {name}", 5f, () => Body().IsEquipped(id));
        ConsoleLog.Info($"Virginia has the {name}, armed {her.IsArmed()}");
    }

    /// <summary>More damage than she can take, by the way every hit goes in the end.</summary>
    public static IEnumerable<Step> Knock()
    {
        World.RequireHost();
        var her = Body();
        ConsoleLog.Info(FormattableString.Invariant($"health {her.GetHealth():0} of {her.GetMaxHealth():0}, state {her.GetState()._name}"));
        her.DamageActor(her.GetHealth() + 50f, false);
        yield return Step.Wait(1f);
        ConsoleLog.Info(FormattableString.Invariant($"health {her.GetHealth():0}, state {her.GetState()._name}, dead {her.IsDead()}"));
        if (her.IsDead())
            throw new CommandFailed("Virginia is dead");
    }

    /// <summary>Hits by this player, by the way every hit takes on the host. The core decides what they do to her.</summary>
    public static IEnumerable<Step> Hit(int hits)
    {
        World.RequireHost();
        for (var i = 0; i < hits && !Body().IsDead(); i++)
        {
            var her = Body();
            var node = her.GetComponentInChildren<DamageNode>() ?? throw new CommandFailed("Virginia has no DamageNode");
            var way = her.transform.position - LocalPlayer.Transform.position;
            var effects = new Il2CppSystem.Collections.Generic.List<Sons.Gameplay.StatusEffect>().Cast<Il2CppSystem.Collections.Generic.IReadOnlyList<Sons.Gameplay.StatusEffect>>();
            var hit = VailActor.CreateStimuli(node, way, ImpactType.Melee, ImpactProjectileType.None, ImpactMeleeType.Axe, ImpactExplosionType.None, way, 1f, false, effects, false);
            her.ServerProcessImpact(hit, node, 20f, LocalPlayer.Transform.GetComponentInChildren<MonoBehaviourStimuli>(), way, ImpactType.Melee, (int)ImpactMeleeType.Axe, effects, way, 1f, false, false, false, false, false, true, false);
            yield return Step.Wait(0.8f);
        }

        yield return Step.Wait(1f);
        ConsoleLog.Info(FormattableString.Invariant($"health {Body().GetHealth():0}, state {Body().GetState()?._name}, dead {Body().IsDead()}"));
    }

    /// <summary>Stands next to her, on the host or a guest. The host's core says whether it helped.</summary>
    public static IEnumerable<Step> Help()
    {
        World.RequireWorld();
        for (var i = 0; i < 4; i++)
        {
            var her = Body();
            // Not onto her, that would push her away.
            if (Distance(her) > 1.6f)
                PlayerTeleportUtil.GotoPosition(her.transform.position + her.transform.right * NextToHer + UnityEngine.Vector3.up * 0.3f);
            yield return Step.Wait(2f);
        }

        ConsoleLog.Info(FormattableString.Invariant($"{Distance(Body()):0.0} m from Virginia, this PC sees her in state {Body().GetState()?._name}, lying {Body().IsProne()}"));
    }

    /// <summary>This player goes to the ground, as after too many hits.</summary>
    public static IEnumerable<Step> Down()
    {
        World.Partner(); // Alone it would be death.
        foreach (var step in World.God(false))
            yield return step;
        DebugConsole.Instance._killlocalplayer(null);
        yield return Step.Until("this player to be on the ground", 10f, () => IsDown(LocalPlayer.Entity));
        ConsoleLog.Info("this player is on the ground");
    }

    /// <summary>Waits until somebody helped this player up. Waking up somewhere else after dying does not count.</summary>
    public static IEnumerable<Step> Revived()
    {
        World.RequireWorld();
        var place = LocalPlayer.Transform.position;
        yield return Step.Until("this player to be helped up", 180f, () => !IsDown(LocalPlayer.Entity));
        yield return Step.Wait(3f);
        var away = UnityEngine.Vector3.Distance(place, LocalPlayer.Transform.position);
        if (away > 15f)
            throw new CommandFailed($"this player died and woke up {away:0} m away");
        ConsoleLog.Info("this player is up again");
        foreach (var step in World.God(true))
            yield return step;
    }

    /// <summary>What happens when this player has held the button long enough at the partner.</summary>
    public static IEnumerable<Step> Revive()
    {
        var partner = World.Partner();
        var entity = partner.GetComponentInParent<BoltEntity>();
        yield return Step.Until("the partner to be on the ground", 60f, () => IsDown(entity));
        var help = entity.GetComponentInChildren<RevivePlayerInteraction>(true) ?? throw new CommandFailed("the partner has no RevivePlayerInteraction");
        help.DoRevive();
        yield return Step.Until("the partner to be up", 10f, () => !IsDown(entity));
        ConsoleLog.Info("the partner is up again");
    }

    public static VailActor Body()
    {
        var actor = VailActorManager.FindActiveActor(VailActorTypeId.Virginia);
        return actor != null ? actor : throw new CommandFailed("Virginia has no body near the player");
    }

    private static float Distance(VailActor her) => UnityEngine.Vector3.Distance(her.transform.position, LocalPlayer.Transform.position);

    internal static bool IsDown(BoltEntity player) => player != null && player.isAttached && player.GetState<IPlayerState>().Dying == 1;
}
