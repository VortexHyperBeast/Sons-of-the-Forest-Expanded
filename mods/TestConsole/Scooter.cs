using Sons.Gameplay;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedTestConsole;

/// <summary>The Knight V: get one, get on, throw its rider about and count who fell off.</summary>
internal static class Scooter
{
    private const int ItemId = 630;
    private const float CheckTime = 15f;
    private const string Usage = "knightv on, knightv off, knightv riding, knightv holds, knightv limit hit, knightv knockdown, knightv drop 5 [10], knightv stop 12, knightv count, knightv countreset, knightv nofalls";

    private static int _tries;
    private static int _falls;

    public static IEnumerable<Step> Strength(int level)
    {
        World.RequireWorld();
        var vitals = LocalPlayer.Vitals;
        vitals.SetStrengthLevel(level.ToString());
        yield return Step.WaitUpTo(CheckTime, () => vitals.CurrentStrengthLevel == level);
        if (vitals.CurrentStrengthLevel != level)
        {
            ConsoleLog.Info($"the game's command gave level {vitals.CurrentStrengthLevel}, setting it directly");
            vitals._currentStrengthLevel = level;
        }

        // The mod looks twice a second.
        yield return Step.Wait(1.5f);
        ConsoleLog.Info($"Strength {vitals.CurrentStrengthLevel} of {vitals._maxStrengthLevel}");
    }

    public static IEnumerable<Step> Run(string[] words)
    {
        World.RequireWorld();
        var what = words.FirstOrDefault()?.ToLowerInvariant();
        float Number(int at, float otherwise) => words.Length <= at ? otherwise
            : World.TryNumber(words[at], out var value) && value >= 0f && value <= 60f ? (float)value : throw new CommandFailed(Usage);
        return what switch
        {
            "on" => GetOn(),
            "off" => GetOff(),
            "riding" => Riding(),
            "holds" => Holds(),
            "knockdown" => Knockdown(),
            "nofalls" => NoFalls(),
            "limit" when words.ElementAtOrDefault(1) is "hit" or "landing" => Limit(words[1] == "hit"),
            "drop" => Drop(Number(1, 5f), Number(2, 0f)),
            "stop" => SuddenStop(Number(1, 12f)),
            "count" => Count(false),
            "countreset" => Count(true),
            _ => throw new CommandFailed(Usage),
        };
    }

    private static KnightVItemController Controller() => LocalPlayer.Transform.root.GetComponentsInChildren<KnightVItemController>(true)
        .FirstOrDefault(c => c.gameObject.activeInHierarchy);

    private static bool IsRiding() => Controller() is { } controller && controller.IsRiding();

    private static IEnumerable<Step> GetOn()
    {
        if (IsRiding())
            yield break;
        if (World.Amount(ItemId) < 1)
            LocalPlayer.Inventory.AddItem(ItemId, 1, true, false, null);
        // After a fall the rider is busy for a few seconds.
        yield return Step.Wait(3f);
        LocalPlayer.Inventory.TryEquip(ItemId, false, false, false);
        yield return Step.Until("the Knight V in the hand", CheckTime, () => Controller() != null);
        yield return Step.Wait(2f);
        Controller().ActivateRiding();
        yield return Step.Until("riding the Knight V", CheckTime, IsRiding);
        yield return Step.Wait(2f);
        if (!IsRiding())
            throw new CommandFailed("thrown off right after getting on");
    }

    private static IEnumerable<Step> GetOff()
    {
        if (IsRiding())
            Controller().Dismount();
        yield return Step.Wait(2f);
    }

    private static IEnumerable<Step> Riding()
    {
        if (!IsRiding())
            throw new CommandFailed("not on the Knight V");
        yield break;
    }

    private static PlayerKnightVAction Action() =>
        LocalPlayer.Transform.root.GetComponentInChildren<PlayerKnightVAction>(true) ?? throw new CommandFailed("no Knight V on the player");

    /// <summary>Asks the game's own check with a stronger and stronger jolt until it throws the rider.</summary>
    private static IEnumerable<Step> Limit(bool hit)
    {
        foreach (var step in GetOn())
            yield return step;
        var action = Action();
        var forward = LocalPlayer.Transform.forward;
        for (var jolt = 1f; jolt <= 80f; jolt += 0.5f)
        {
            var thrown = hit
                ? action.CollisionVelocityChangedWipeout(new Vector3(0f, 0f, jolt), forward * jolt)
                : action.FallVelocityChangedWipeout(jolt, forward * jolt);
            if (!thrown)
                continue;
            ConsoleLog.Info(FormattableString.Invariant($"{(hit ? "a hit" : "a landing")} throws from a jolt of {jolt:0.0}"));
            yield return Step.Wait(4f);
            yield break;
        }

        throw new CommandFailed("no jolt up to 80 threw the rider");
    }

    /// <summary>Both of the game's own checks with every jolt up to far beyond a crash: neither may throw the rider.</summary>
    private static IEnumerable<Step> Holds()
    {
        foreach (var step in GetOn())
            yield return step;
        var action = Action();
        var forward = LocalPlayer.Transform.forward;
        for (var jolt = 1f; jolt <= 200f; jolt += 1f)
        {
            if (action.CollisionVelocityChangedWipeout(new Vector3(0f, 0f, jolt), forward * jolt) || action.FallVelocityChangedWipeout(jolt, forward * jolt))
                throw new CommandFailed(FormattableString.Invariant($"thrown by a jolt of {jolt:0}"));
        }

        yield return Step.Wait(1f);
        if (!IsRiding())
            throw new CommandFailed("not on the Knight V after the jolts");
        ConsoleLog.Info("no jolt up to 200 throws the rider");
    }

    /// <summary>The knock-down that a hit of an enemy starts.</summary>
    private static IEnumerable<Step> Knockdown()
    {
        foreach (var step in GetOn())
            yield return step;
        LocalPlayer.Vitals.SetFullHealth();
        var health = LocalPlayer.Vitals.GetHealth();
        LocalPlayer.AnimControl.StartKnockdown(PlayerAnimatorControl.KnockdownType.HitKnockdown);
        yield return Step.Wait(5f);
        Note("knock-down", health);
    }

    private static IEnumerable<Step> NoFalls()
    {
        if (_tries == 0 || _falls > 0)
            throw new CommandFailed($"{_falls} falls in {_tries} tries");
        ConsoleLog.Info($"no fall in {_tries} tries");
        yield break;
    }

    private static IEnumerable<Step> Drop(float height, float speed)
    {
        foreach (var step in GetOn())
            yield return step;
        LocalPlayer.Vitals.SetFullHealth();
        yield return Step.Wait(1f);
        var health = LocalPlayer.Vitals.GetHealth();
        LocalPlayer.Transform.position += Vector3.up * height;
        Push(speed);
        yield return Step.Wait(6f);
        Note(FormattableString.Invariant($"drop of {height:0.#} m at {speed:0.#}"), health);
    }

    /// <summary>Rides at a speed and stands still at once, as against a wall.</summary>
    private static IEnumerable<Step> SuddenStop(float speed)
    {
        foreach (var step in GetOn())
            yield return step;
        LocalPlayer.Vitals.SetFullHealth();
        yield return Step.Wait(1f);
        var health = LocalPlayer.Vitals.GetHealth();
        Push(speed);
        yield return Step.Wait(0.3f);
        Push(0f);
        yield return Step.Wait(5f);
        Note(FormattableString.Invariant($"sudden stop from {speed:0.#}"), health);
    }

    private static void Push(float speed)
    {
        var body = Action()._rigidbody;
        var velocity = LocalPlayer.Transform.forward * speed;
        velocity.y = body.velocity.y;
        body.velocity = velocity;
    }

    private static void Note(string what, float healthBefore)
    {
        var fell = !IsRiding();
        _tries++;
        if (fell)
            _falls++;
        ConsoleLog.Info(FormattableString.Invariant(
            $"{what}: {(fell ? "fell off" : "stayed on")}, lost {healthBefore - LocalPlayer.Vitals.GetHealth():0} health (Strength {LocalPlayer.Vitals.CurrentStrengthLevel})"));
    }

    private static IEnumerable<Step> Count(bool reset)
    {
        ConsoleLog.Info($"{_falls} falls in {_tries} tries");
        if (reset)
            (_tries, _falls) = (0, 0);
        yield break;
    }
}
