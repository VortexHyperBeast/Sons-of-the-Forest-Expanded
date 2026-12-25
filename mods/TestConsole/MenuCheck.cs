namespace ExpandedTestConsole;

/// <summary>Runs the checks of Expanded Menus. That mod is not needed to start this console.</summary>
internal static class MenuCheck
{
    public static void Run(string line)
    {
        var check = AppDomain.CurrentDomain.GetData("ExpandedMenus.check") as Func<string, string> ?? throw new CommandFailed("Expanded Menus is not installed or did not start");
        var answer = check(line);
        if (answer.StartsWith("FAIL "))
            throw new CommandFailed(answer[5..]);
        ConsoleLog.Info(answer[(answer.IndexOf(' ') + 1)..]);
    }
}
