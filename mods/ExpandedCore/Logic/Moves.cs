namespace ExpandedCore;

/// <summary>What an action of the game means in a fight.</summary>
public enum Move
{
    /// <summary>Anything else: being hit, dodging, climbing, eating... never touched.</summary>
    Other,
    Attack,
    /// <summary>Runs a long way towards somebody.</summary>
    Charge,
    /// <summary>Goes around somebody.</summary>
    Flank,
    /// <summary>Shows off in front of somebody.</summary>
    Taunt,
    /// <summary>Slowly closer.</summary>
    Closer,
    /// <summary>Stands, looks or steps back.</summary>
    Wait,
    /// <summary>Runs away.</summary>
    Flee,
    /// <summary>Notices somebody, or goes to look for them.</summary>
    Notice,
}

/// <summary>The names of the game's animations of cannibals (its "sequences"), as found in the game's own data.</summary>
public static class Moves
{
    public static Move Of(string name)
    {
        name ??= "";
        bool Has(string part) => name.Contains(part, StringComparison.OrdinalIgnoreCase);
        bool Starts(string part) => name.StartsWith(part, StringComparison.OrdinalIgnoreCase);
        if (Has("Structure") || Starts("Dodge"))
            return Move.Other;
        if (name == "RunToHelpFight")
            return Move.Charge;
        if (Starts("FlankTarget") || name == "RunFlankPlayer" || Starts("CircleTarget"))
            return Move.Flank;
        if (name is "Taunt" or "TauntFullBody" or "TauntAligned")
            return Move.Taunt;
        if (name is "WalkToStopFar" or "StepForwardSlow")
            return Move.Closer;
        if (Starts("HoldPosition") || name is "StepBack" or "BackAway")
            return Move.Wait;
        if (name is "FleeFromStimuli" or "BackupRunAway" || Starts("RunBack_"))
            return Move.Flee;
        if (name is "SeenTargetAlertOthers" or "TargetSightedAlert" or "RunToAndSearch")
            return Move.Notice;
        return Has("Attack") ? Move.Attack : Move.Other;
    }

    /// <summary>Time that a player sees as "he does not dare".</summary>
    public static bool Hesitates(Move move) => move is Move.Taunt or Move.Closer or Move.Wait or Move.Flank;
}
