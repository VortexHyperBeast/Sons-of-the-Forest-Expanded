using ExpandedCore;
using Sons.Ai.Vail;
using Sons.Gameplay.GameSetup;
using TheForest;
using UnityEngine;

namespace ExpandedTestConsole;

/// <summary>Turns a line such as "spawn cannibal 3" into the steps to run. docs/TEST-CONSOLE.md lists them.</summary>
internal static class Commands
{
    public static IEnumerable<Step> Create(string line, string allowFile)
    {
        var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var rest = words.Skip(1).ToArray();
        switch (words.FirstOrDefault()?.ToLowerInvariant())
        {
            case "host":
                var alone = rest.LastOrDefault()?.ToLowerInvariant() == "alone";
                var mode = ParseMode((alone ? rest.SkipLast(1) : rest).FirstOrDefault() ?? "normal");
                return FastJoin.Host(alone ? FastJoin.Nobody : Accounts.ReadPartner(allowFile), mode);
            case "guest":
                return FastJoin.Guest(Accounts.ReadPartner(allowFile));
            case "invite":
                return FastJoin.Invite(Accounts.ReadPartner(allowFile));
            case "title":
                return FastJoin.ToTitle();
            case "free":
                return Freeing.Run(rest.FirstOrDefault() == "scene");
            case "skip":
                return Intro.Skip();
            case "status":
                return Do(() => ConsoleLog.Info(World.Status()));
            case "god":
                return World.God(ParseSwitch(rest));
            case "goto":
                return World.GoTo(ParseTarget(rest));
            case "village":
                return World.GoToVillage();
            case "time":
                var (hour, minute) = ParseTime(rest.FirstOrDefault());
                return World.SetTime(hour, minute);
            case "day":
                return World.SetDay(int.TryParse(rest.FirstOrDefault(), out var day) && day is >= 0 and < 1000 ? day : throw new CommandFailed("day 5"));
            case "give":
                var (item, amount) = ParseCount(rest);
                return World.Give(item, amount);
            case "hold":
                return World.Hold(string.Join(' ', rest));
            case "spawn":
                var (name, count) = ParseCount(rest);
                return name.ToLowerInvariant() switch
                {
                    "kelvin" or "robby" => World.Companion(VailActorTypeId.Robby),
                    "virginia" => World.Companion(VailActorTypeId.Virginia),
                    _ => World.Spawn(name, count),
                };
            case "strength":
                return Scooter.Strength(int.TryParse(rest.FirstOrDefault(), out var level) && level is >= 0 and <= 100 ? level : throw new CommandFailed("strength 25"));
            case "knightv":
                return Scooter.Run(rest);
            case "kill":
                return World.Kill(rest.Length == 0 ? 1 : int.TryParse(rest[0], out var kills) ? kills : throw new CommandFailed("kill 2"));
            case "track":
                return Tracker.Run(rest);
            case "enemies":
                return Enemies.Run(rest);
            case "follow":
                return Stuck.Follow(ParseCompanion(rest.FirstOrDefault()), rest.Skip(1).FirstOrDefault() == "partner");
            case "where":
                return Do(() => ConsoleLog.Info(Stuck.Where(ParseCompanion(rest.FirstOrDefault()))));
            case "stuck":
                return rest.FirstOrDefault() == "off" ? Do(Stuck.Off) : Stuck.Put(ParseCompanion(rest.FirstOrDefault()), rest.Skip(1).FirstOrDefault());
            case "rescued":
                return Stuck.Rescued(ParseCompanion(rest.FirstOrDefault()), rest.Skip(1).FirstOrDefault());
            case "virginia":
                return rest.FirstOrDefault() switch
                {
                    "gun" => Virginia.Gun(rest.Skip(1).FirstOrDefault()),
                    "knock" => Virginia.Knock(),
                    "hit" => Virginia.Hit(int.TryParse(rest.Skip(1).FirstOrDefault(), out var hits) && hits is > 0 and <= 20 ? hits : throw new CommandFailed("virginia hit 4")),
                    "help" => Virginia.Help(),
                    _ => throw new CommandFailed("virginia gun pistol, virginia gun shotgun, virginia knock, virginia hit 4 or virginia help"),
                };
            case "down":
                return Virginia.Down();
            case "revived":
                return Virginia.Revived();
            case "revive":
                return Virginia.Revive();
            case "shoot":
                return Shooting.Shoot(rest);
            case "armour":
                return Shooting.Armour(rest.FirstOrDefault() ?? "", rest.Length > 1 && int.TryParse(rest[1], out var tier) ? tier : 2);
            case "flashlight":
                return World.Flashlight();
            case "torch":
                return Torches.Run(rest);
            case "knightbag":
                return KnightBag.Run(rest);
            case "zipline":
                return Rope.Put(rest.Length == 0 ? 36f : World.TryNumber(rest[0], out var length) && length is >= 15 and <= 150 ? length : throw new CommandFailed("zipline 36, 15 to 150 m"));
            case "wear":
                return Wear.Best();
            case "build":
                return Buildings.Build(string.Join(' ', rest));
            case "base":
                return Buildings.Run(rest);
            case "river":
                return rest.FirstOrDefault() == "log" ? River.Logs(rest.Length > 1 && int.TryParse(rest[1], out var logs) && logs is > 0 and <= 5 ? logs : 1) : River.GoTo();
            case "hours":
                return Buildings.Hours(int.TryParse(rest.FirstOrDefault(), out var hours) && hours is > 0 and <= 48 ? hours : throw new CommandFailed("hours 3, up to 48"));
            case "trap":
                return Traps.Run(rest);
            case "sleep":
                return Traps.Sleep();
            case "store":
                return Storing.Run(rest);
            case "logs":
                return Carry.Run(rest);
            case "goggles":
                return Goggles.Run(rest);
            case "picture":
                if (rest.Length is 3 or 4 && rest[1] == "from")
                    return SideView.Picture(rest[0], rest[2], rest.Length == 4 && rest[3] == "partner");
                return rest.Length == 3 && rest[1] == "at" ? Goggles.PictureOf(rest[0], rest[2]) : Goggles.Picture(rest.FirstOrDefault());
            case "film":
                return rest.Length == 4 && int.TryParse(rest[1], out var shots) && shots is > 1 and <= 12 && rest[2] == "at" ? Goggles.FilmOf(rest[0], shots, rest[3]) : throw new CommandFailed("film NAME 6 at Moose");
            case "until":
                return rest.Length > 1 && World.TryNumber(rest[0], out var most) && most is > 0 and <= 1200 ? Until(most, string.Join(' ', rest.Skip(1))) : throw new CommandFailed("until 600 expect ready");
            case "core":
                return Do(() => CoreCommands.Run(string.Join(' ', rest)));
            case "dive":
                return Diving.Run(rest);
            case "menus":
                return Do(() => MenuCheck.Run(string.Join(' ', rest)));
            case "clicks":
                return Do(() =>
                {
                    if (rest.FirstOrDefault() == "report")
                        ConsoleLog.Info(Clicks.Summary());
                    else
                        Clicks.Switch(ParseSwitch(rest));
                });
            case "wait":
                return Wait(World.TryNumber(rest.FirstOrDefault(), out var seconds) && seconds is > 0 and <= 1200 ? seconds : throw new CommandFailed("wait 60, up to 1200 seconds"));
            case "items":
                return LooseItems.Run(rest);
            case "framelimit":
                return Do(() => Frames.Limit(ParseSwitch(rest)));
            case "frames" when rest.Length > 1:
                return Goggles.Frames(rest);
            case "frames":
                return Frames.Measure(World.TryNumber(rest.FirstOrDefault(), out var span) && span is >= 1 and <= 600 ? span : throw new CommandFailed("frames 30, up to 600 seconds"));
            case "list":
                return Do(() => ConsoleLog.Info(World.List(rest.FirstOrDefault(), string.Join(' ', rest.Skip(1)))));
            case "menu":
                return Do(() => ConsoleLog.Info(Menu.Describe()));
            case "press":
                return Do(() => Menu.Press(string.Join(' ', rest)));
            case "game":
                // The game's own console command. It gives no result, so check the effect yourself.
                return Do(() => World.SendToGame(rest));
            default:
                throw new CommandFailed($"unknown command \"{line}\"");
        }
    }

    private static IEnumerable<Step> Do(Action action)
    {
        action();
        yield break;
    }

    /// <summary>Asks the core again and again, to wait for the other PC.</summary>
    private static IEnumerable<Step> Until(float seconds, string line)
    {
        if (line.StartsWith("core "))
            line = line[5..]; // Easily written by mistake.
        yield return Step.WaitUpTo(seconds, () => CoreCommands.Ask(line) is var answer && (answer.StartsWith("PASS") || answer.StartsWith(TestNotes.TooLate)));
        CoreCommands.Run(line);
    }

    private static IEnumerable<Step> Wait(float seconds)
    {
        yield return Step.Wait(seconds);
    }

    private static VailActorTypeId ParseCompanion(string name) => name?.ToLowerInvariant() switch
    {
        "kelvin" => VailActorTypeId.Robby,
        "virginia" => VailActorTypeId.Virginia,
        _ => throw new CommandFailed("kelvin or virginia"),
    };

    private static Mode ParseMode(string text) =>
        Enum.TryParse<Mode>(text, true, out var mode) && mode is Mode.Normal or Mode.Hard or Mode.HardSurvival or Mode.Peaceful
            ? mode
            : throw new CommandFailed("host normal, hard, hardsurvival or peaceful, and \"alone\" behind it to start without the partner");

    private static bool ParseSwitch(string[] words) => words.FirstOrDefault() switch
    {
        "on" => true,
        "off" => false,
        _ => throw new CommandFailed("on or off"),
    };

    private static Vector3 ParseTarget(string[] words)
    {
        if (words.Length == 1 && words[0] == "partner")
            return World.PartnerPosition();
        if (words.Length == 1 && words[0] == "facing")
            return World.PartnerPosition() + World.Partner().forward * 3f;
        if (words.Length == 1 && words[0] == "apart")
            return Enemies.Apart();
        if (words.Length == 1 && words[0] == "virginia")
            return Virginia.Body().transform.position + Vector3.right * 3f + Vector3.up * 0.5f;
        if (words.Length == 3 && World.TryNumber(words[0], out var x) && World.TryNumber(words[1], out var y) && World.TryNumber(words[2], out var z))
            return new Vector3(x, y, z);
        throw new CommandFailed("goto X Y Z, goto partner, goto facing (in front of the partner), goto apart or goto virginia");
    }

    private static (int Hour, int Minute) ParseTime(string text)
    {
        var parts = (text switch { "day" => "12:00", "night" => "23:00", _ => text ?? "" }).Split(':');
        if (parts.Length == 2 && int.TryParse(parts[0], out var hour) && int.TryParse(parts[1], out var minute) &&
            hour is >= 0 and < 24 && minute is >= 0 and < 60)
            return (hour, minute);
        throw new CommandFailed("time HH:MM, time day or time night");
    }

    /// <summary>"modern axe 2": the last word is the number, 1 if it is missing. "379" alone is an item's id.</summary>
    private static (string Name, int Count) ParseCount(string[] words)
    {
        if (words.Length == 0)
            throw new CommandFailed("a name is missing");
        return words.Length > 1 && int.TryParse(words[^1], out var count) && count > 0
            ? (string.Join(' ', words[..^1]), count)
            : (string.Join(' ', words), 1);
    }
}
