namespace ExpandedTestConsole;

/// <summary>Runs the checks that Expanded Core does on itself. The core is not needed to start this console.</summary>
internal static class CoreCommands
{
    private static Type Commands => AppDomain.CurrentDomain.GetAssemblies()
        .FirstOrDefault(a => a.GetName().Name == "ExpandedCore")?.GetType("ExpandedCore.TestCommands");

    /// <summary>Why the host did not let this PC in, null if nothing like that happened.</summary>
    public static string Refusal() => (string)Commands?.GetProperty("LastRefusal")?.GetValue(null);

    public static void ForgetRefusal() => Commands?.GetProperty("LastRefusal")?.SetValue(null, null);

    /// <returns>Starts with PASS, FAIL or INFO.</returns>
    public static bool Installed => Commands != null;

    public static string Ask(string line)
    {
        var run = Commands?.GetMethod("Run") ?? throw new CommandFailed("Expanded Core is not installed");
        return (string)run.Invoke(null, new object[] { line });
    }

    /// <summary>One of the core's methods for tracking. It is called often, so it is looked up once.</summary>
    public static T Bind<T>(string name) where T : Delegate =>
        (T)(Commands?.GetMethod(name) ?? throw new CommandFailed($"this Expanded Core has no {name}")).CreateDelegate(typeof(T));

    public static void Run(string line)
    {
        var answer = Ask(line);
        if (answer.StartsWith("FAIL "))
            throw new CommandFailed(answer[5..]);
        ConsoleLog.Info(answer[(answer.IndexOf(' ') + 1)..]);
    }
}
