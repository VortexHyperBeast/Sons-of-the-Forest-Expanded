namespace ExpandedCore;

public enum RescueStep
{
    None,

    /// <summary>Stop the current walk, so that the game looks for a new path.</summary>
    Nudge,

    /// <summary>To the nearest clear ground.</summary>
    Hop,

    /// <summary>To the player or the place it was going to.</summary>
    Teleport,
}

public enum Trap
{
    None,
    Water,
    UnderMap,
}

/// <summary>What one look at a character showed.</summary>
/// <param name="Busy">It rests, fights, is hurt, rides or takes orders: not our business.</param>
/// <param name="WantsToWalk">It is on its way, or could not find a way since the last look.</param>
/// <param name="GoalDistance">Metres to the place it wants to go to, -1 when unknown.</param>
public readonly record struct Look(float X, float Y, float Z, bool Busy, bool WantsToWalk, Trap Trap, float GoalDistance);

/// <summary>Decides from regular looks at one character whether it is stuck, and which step of the rescue comes next.</summary>
public sealed class StuckWatch
{
    public const float StillAfter = 20f;
    public const float PennedAfter = 75f;
    public const float UnderMapAfter = 4f;
    public const float NextStepAfter = 10f;
    public const int MostTeleports = 3;
    public const float GiveUpFor = 600f;

    private const float StillRadius = 2.5f;
    private const float PennedRadius = 10f;
    private const float PennedGoal = 20f;
    private const float WantsFor = 8f;
    private const float LongestGap = 10f;

    private (float X, float Y, float Z) _still;
    private (float X, float Y, float Z) _penned;
    private (float X, float Y, float Z) _placed;
    private float _stillFor;
    private float _pennedFor;
    private float _underFor;
    private float _last = float.NegativeInfinity;
    private float _wantedAt = float.NegativeInfinity;
    private float _stepAt;
    private float _firstStepAt;
    private float _quietUntil = float.NegativeInfinity;
    private RescueStep _done;
    private int _teleports;
    private bool _knownSpot;

    /// <summary>Why it counts as stuck, "" when it does not.</summary>
    public string Reason { get; private set; } = "";

    public bool Rescuing => _done != RescueStep.None;

    /// <summary>Set for one look when a rescue has ended.</summary>
    public string Ended { get; private set; }

    /// <summary>True when the last rescue ended with the character walking again.</summary>
    public bool Worked { get; private set; }

    public float StillFor => _stillFor;

    /// <param name="knownSpot">It got stuck here more than once before: do not lose time with small steps.</param>
    public RescueStep Next(float now, Look look, bool knownSpot = false)
    {
        Ended = null;
        var passed = now - _last;
        _last = now;
        if (passed > LongestGap || look.Busy)
        {
            // Away from all players it only exists as data, and somebody who fights or sleeps may stand still.
            if (Rescuing)
                End(passed <= LongestGap, passed <= LongestGap ? "busy with something else again" : "no player was near any more");
            Start(look);
            return RescueStep.None;
        }

        if (look.WantsToWalk)
            _wantedAt = now;
        Count(passed, look, now - _wantedAt <= WantsFor);
        Reason = Judge(look);

        if (Rescuing && HasRecovered(now, look))
            return RescueStep.None;
        if (Reason == "" || now < _quietUntil)
            return RescueStep.None;
        if (!Rescuing)
        {
            _knownSpot = knownSpot;
            _firstStepAt = now;
            return look.Trap != Trap.None || knownSpot ? RescueStep.Hop : RescueStep.Nudge;
        }

        if (now - _stepAt < NextStepAfter)
            return RescueStep.None;
        if (_done != RescueStep.Teleport)
            return _done + 1;
        if (_teleports < MostTeleports)
            return RescueStep.Teleport;
        End(false, $"still stuck after {_teleports} teleports, trying again in {GiveUpFor / 60:0} minutes");
        _quietUntil = now + GiveUpFor;
        return RescueStep.None;
    }

    /// <summary>The step was taken (or was not possible), and the character is now here.</summary>
    public void Took(RescueStep step, float now, float x, float y, float z)
    {
        _done = step;
        _stepAt = now;
        _placed = _still = _penned = (x, y, z);
        _underFor = 0f;
        // Ten seconds without walking are enough to see that this step did not help.
        _stillFor = StillAfter - NextStepAfter;
        _pennedFor = 0f;
        if (step == RescueStep.Teleport)
            _teleports++;
    }

    public void Reset()
    {
        _last = _wantedAt = _quietUntil = float.NegativeInfinity;
        _done = RescueStep.None;
        _teleports = 0;
        Reason = "";
        Ended = null;
        Worked = false;
    }

    private void Start(Look look)
    {
        _still = _penned = (look.X, look.Y, look.Z);
        _stillFor = _pennedFor = _underFor = 0f;
        _wantedAt = float.NegativeInfinity;
        _done = RescueStep.None;
        _teleports = 0;
        Reason = "";
    }

    private void Count(float passed, Look look, bool wants)
    {
        if (Away(_still, look) > StillRadius)
        {
            _still = (look.X, look.Y, look.Z);
            _stillFor = 0f;
        }
        else
        {
            _stillFor = wants ? _stillFor + passed : 0f;
        }

        if (Away(_penned, look) > PennedRadius || !wants || look.GoalDistance < PennedGoal)
        {
            _penned = (look.X, look.Y, look.Z);
            _pennedFor = 0f;
        }
        else
        {
            _pennedFor += passed;
        }

        _underFor = look.Trap == Trap.UnderMap ? _underFor + passed : 0f;
    }

    private string Judge(Look look)
    {
        if (_underFor >= UnderMapAfter)
            return "under the map";
        if (_stillFor >= StillAfter)
            return look.Trap == Trap.Water ? "caught in water" : FormattableString.Invariant($"wants to walk but has not moved for {StillAfter:0} s");
        return _pennedFor >= PennedAfter ? $"walks around in a small place, {PennedGoal:0} m or more from where it wants to go" : "";
    }

    private bool HasRecovered(float now, Look look)
    {
        if (look.Trap != Trap.None)
            return false;
        // After a small step, walking around in the same small place is no success.
        var far = _done == RescueStep.Teleport ? StillRadius * 2 : StillRadius * 3;
        if (Away(_placed, look) > far)
            return End(true, FormattableString.Invariant($"walks again {now - _firstStepAt:0} s after the first step ({Describe()})"));
        if (now - _wantedAt > WantsFor * 2 && now - _stepAt > WantsFor * 2)
            return End(true, FormattableString.Invariant($"does not want to go anywhere any more ({Describe()})"));
        return false;
    }

    private string Describe() => $"last step: {_done.ToString().ToLowerInvariant()}{(_knownSpot ? ", known bad spot" : "")}";

    private bool End(bool worked, string text)
    {
        Worked = worked;
        Ended = text;
        _done = RescueStep.None;
        _teleports = 0;
        _stillFor = _pennedFor = _underFor = 0f;
        Reason = "";
        return true;
    }

    private static float Away((float X, float Y, float Z) from, Look look) =>
        MathF.Sqrt(MathF.Pow(from.X - look.X, 2) + MathF.Pow(from.Y - look.Y, 2) + MathF.Pow(from.Z - look.Z, 2));
}
