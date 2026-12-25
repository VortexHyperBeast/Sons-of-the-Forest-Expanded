namespace ExpandedTestConsole;

/// <summary>Runs the checks that Expanded Core does on itself. The core is not needed to start this console.</summary>
internal static class CoreCommands
{
    public static void Run(string line)
    {
        var core = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "ExpandedCore")
                   ?? throw new CommandFailed("Expanded Core is not installed");
        var run = core.GetType("ExpandedCore.TestCommands")?.GetMethod("Run")
                  ?? throw new CommandFailed("this version of Expanded Core has no commands");
        var answer = (string)run.Invoke(null, new object[] { line });
        if (answer.StartsWith("FAIL "))
            throw new CommandFailed(answer[5..]);
        ConsoleLog.Info(answer[(answer.IndexOf(' ') + 1)..]);
    }
}
