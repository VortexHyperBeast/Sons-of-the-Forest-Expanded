namespace ExpandedTestConsole;

/// <summary>What a running command waits for before it goes on.</summary>
public sealed class Step
{
    private Step(Func<bool> done, float seconds, string failure)
    {
        Done = done;
        Seconds = seconds;
        Failure = failure;
    }

    public Func<bool> Done { get; }
    public float Seconds { get; }

    /// <summary>The command fails with this text when the time is over. Null: it just goes on.</summary>
    public string Failure { get; }

    public static Step Wait(float seconds) => new(() => false, seconds, null);

    public static Step WaitUpTo(float seconds, Func<bool> done) => new(done, seconds, null);

    public static Step Until(string what, float seconds, Func<bool> done) =>
        new(done, seconds, $"waited {seconds:0} s for {what}");
}

/// <summary>Ends a command with a FAIL line that says why.</summary>
public sealed class CommandFailed : Exception
{
    public CommandFailed(string message) : base(message)
    {
    }
}
