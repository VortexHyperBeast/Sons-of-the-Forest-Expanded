using System.Globalization;
using TheForest.Utils;
using UnityEngine;
using Numerics = System.Numerics;

namespace ExpandedCore;

/// <summary>Checks for the test console: "core gyro ...".</summary>
internal sealed partial class Gyros
{
    private const string Usage = "gyro on, off, status, solid, ready, runway, takeoff, tookoff, land, home, stand METRES, look gyro|ahead|down SECONDS, chainsaw, spot, find, known, unknown, openbook, book, choose, outline, place, give, add N, add all, has PERCENT, built, sit fly, sit ride, riding, getoff, clean, fly POWER NOSE TURN SECONDS, flying, landed, lift N, taken fly, taken ride, taken none, higher N, faster N, condition LEAST MOST, damage N, repair, saved, down, count N, feet X Y Z, sound, garbage";

    public static string Test(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        try
        {
            return Test(words.FirstOrDefault() ?? "", words.Skip(1).ToArray());
        }
        catch (Exception e) when (e is FormatException or IndexOutOfRangeException or OverflowException)
        {
            return $"FAIL {Usage}";
        }
    }

    private static string Test(string what, string[] rest)
    {
        if (what is "on" or "off")
        {
            Settings.Gyrocopter.Value = what == "on";
            return $"PASS gyrocopter: {what}";
        }

        if (!Settings.GyrocopterOn)
            return "FAIL the gyrocopter is off";
        // Not IsInWorld: with the book in the hand the game's view is another one.
        if (!IsThere)
            return $"FAIL no world, view {LocalPlayer.CurrentView}";
        var me = LocalPlayer.Transform;
        var view = _ridden ?? Views.Values.OrderBy(v => (v.Position - me.position).sqrMagnitude).FirstOrDefault();
        switch (what)
        {
            case "status":
                var spot = Spot is { } s ? $"at {s.Position.x:0.0} {s.Position.y:0.0} {s.Position.z:0.0}" : "nowhere yet";
                return $"INFO blueprint {(Known ? "found" : "not found")}, {spot}; {Views.Count} gyrocopter(s); {(view == null ? "" : Describe(view))}; {GyroRide.Describe()}; text: {GyroHud.Shown.Replace('\n', '/')}";
            case "solid":
                var through = GyroSolid.Problem();
                return Check(through == null, $"{through ?? "good"}, flies against: {GyroSolid.Layers()}");
            case "chainsaw":
                return GyroBlueprint.ChainsawSeen is { } saw ? $"PASS the chainsaw lies at {saw.x:0.0} {saw.y:0.0} {saw.z:0.0}" : "FAIL no chainsaw was seen near";
            case "spot":
                var ahead = me.position + me.forward * 1.6f;
                ahead.y = GyroSolid.Ground(ahead + Vector3.up).Height + 0.012f;
                return Done(Ask(GyroBook.AskSpot(ahead.ToPlain(), 0f)));
            case "find":
                return Done(Ask(GyroBook.AskFound()));
            case "known":
                return Check(Known, GyroPage.LastBook);
            case "unknown":
                return Check(!Known, GyroPage.LastBook);
            case "openbook":
                GyroPage.OpenOnOurs = true;
                return "PASS the book opens on the page of the gyrocopter the next time";
            case "book":
                return Check(GyroPage.LastBook.Contains("is the last"), GyroPage.LastBook);
            case "choose":
                return GyroPage.Choose();
            case "outline":
                return Check(GyroPlacer.Active && LocalPlayer.IsInWorld, $"outline {(GyroPlacer.Active ? "shown" : "not shown")}, view {LocalPlayer.CurrentView}");
            case "place":
                GyroPlacer.End();
                var (at, yaw, problem) = FreePlace();
                return problem != null ? $"FAIL {problem}" : Done(Ask(GyroBook.AskPlace(at.ToPlain(), yaw)));
            case "give":
                foreach (var material in GyroBook.Materials)
                    LocalPlayer.Inventory.AddItem(material.Item, material.Count, true, false, null);
                return "PASS asked for the materials, what does not fit is left out";
            case "count":
                return Check(Views.Count == (int)Number(rest[0]), $"{Views.Count} gyrocopter(s)");
            case "ready":
                return Ready();
            case "garbage":
                return Garbage();
            case "feet":
                GyroRide.FeetFromSeat = new Vector3(Number(rest[0]), Number(rest[1]), Number(rest[2]));
                return "PASS until the game is closed";
        }

        if (view == null)
            return "FAIL there is no gyrocopter";
        switch (what)
        {
            case "runway":
                return Runway(view);
            case "takeoff":
                return TakeOff();
            case "tookoff":
                return Check(_pilot is { TookOff: true }, $"{_pilot?.Doing}; {Describe(view)}");
            case "land":
                return Land();
            case "home":
                return Home(view);
            case "stand":
                return Stand(view, Number(rest[0]));
            case "look":
                return Look(rest[0], Number(rest[1]));
            case "add":
                return AddForTest(view, rest[0]);
            case "has":
                return Check(Math.Abs(view.Data.Progress * 100f - Number(rest[0])) < 3f, Describe(view));
            case "built":
                return Check(view.Data.Built, Describe(view));
            case "sit":
                return Done(Ask(GyroBook.AskSit(view.Data.Id, rest[0] == "ride" ? Gyro.Passenger : Gyro.Pilot, MyNet)));
            case "riding":
                var away = _ridden == null ? 0f : (me.position - GyroRide.SeatOf(view.Position, view.Pose.Turn(), _seat).Position).magnitude;
                return Check(GyroRide.Riding && away < 0.5f, $"{away:0.00} m from the seat; {GyroRide.Describe()}");
            case "getoff":
                if (!GyroRide.Riding)
                    return "FAIL not on a seat";
                GetOff(view, tell: true);
                return "PASS got off";
            case "clean":
                return Check(GyroRide.Clean, GyroRide.Describe());
            case "fly":
                _test = (Time.realtimeSinceStartup + Number(rest[3]), new GyroInput(Number(rest[0]), Number(rest[1]), Number(rest[2])));
                return Check(GyroRide.Riding && _seat == Gyro.Pilot, "as if by hand");
            case "flying":
                return Check(view.Moves && Height(view) > 2f, Describe(view));
            case "landed":
                return Check(!view.Moves, Describe(view));
            case "lift":
                if (!view.Mine || !GyroRide.Riding)
                    return "FAIL not on the pilot's seat";
                // Not every place has room for a run-up.
                view.Flight.Take(view.Pose with { Position = view.Pose.Position + Numerics.Vector3.UnitY * Number(rest[0]), Nose = 0f, Bank = 0f, Power = 0.6f, Rotor = 1f }, GyroFlight.Axes(view.Pose.Yaw, 0f, 0f).Forward * 24f);
                return "PASS in the air";
            case "taken":
                return Check(rest[0] == "none" ? view.Data.Empty : view.Data.Seats[rest[0] == "ride" ? 1 : 0] != null, Describe(view));
            case "higher":
                return Check(Height(view) > Number(rest[0]), Describe(view));
            case "faster":
                return Check(view.Velocity.Length() > Number(rest[0]), Describe(view));
            case "condition":
                return Check(view.Health >= Number(rest[0]) && view.Health <= Number(rest[1]), Describe(view));
            case "damage":
                if (!Host || !Book.Gyros.TryGetValue(view.Data.Id, out var gyro) || view.Data.Moving)
                    return "FAIL only the host, and only while it is parked";
                gyro.Health = Math.Max(0f, gyro.Health - Number(rest[0]));
                Session.State.Set(SharedName + Text(gyro.Id), gyro.Write(withRiders: true));
                if (view.Mine)
                    view.Flight.Health = gyro.Health;
                return "PASS damaged";
            case "repair":
                return Done(Repair(view));
            case "saved":
                WriteDown();
                var again = new GyroBook();
                var bad = again.Load(Worlds.Data.Parts.GetValueOrDefault(DataName));
                return Check(Host && bad == 0 && again.Gyros.Count == Book.Gyros.Count && again.BlueprintFound == Book.BlueprintFound, $"{again.Gyros.Count} of {Book.Gyros.Count} can be read back from the world");
            case "down":
                return Done(Ask(GyroBook.AskRemove(view.Data.Id, MyNet)));
            case "sound":
                return Check(view.Sound.Playing, "engine and rotor");
            default:
                return $"FAIL {Usage}";
        }
    }

    private static string AddForTest(View view, string count)
    {
        var left = count == "all" ? GyroBook.Materials.Sum(m => m.Count) : (int)Number(count);
        var added = 0;
        for (var material = 0; material < GyroBook.Materials.Count; material++)
        {
            // What this PC knows of it changes only when the host has answered.
            for (var missing = view.Data.Missing(material); missing > 0 && added < left; missing--)
            {
                if (!LocalPlayer.Inventory.Owns(GyroBook.Materials[material].Item))
                    break;
                var problem = Add(view, material);
                if (problem != null)
                    return $"FAIL after {added}: {problem}";
                added++;
            }
        }

        return Check(added > 0, $"{added} added");
    }

    /// <summary>What a broken or dishonest guest might send.</summary>
    private static string Garbage()
    {
        var before = Views.Count;
        foreach (var request in new[] { "", "place", "place|NaN|0|0|0", "add|1|99|0", "sit|1|7|0", "sit|99|0|0", "remove|x|0", "leave|1", new string('x', 1500) })
            Ask(request);
        return Check(Views.Count == before, "nothing changed at once");
    }

    private static string Describe(View view) => FormattableString.Invariant(
        $"number {view.Data.Id} {(view.Data.Built ? "built" : $"site {view.Data.Progress * 100f:0} %")}, at {view.Position.x:0.0} {view.Position.y:0.0} {view.Position.z:0.0}, height {Height(view):0.0}, speed {view.Velocity.Length():0.0}, power {view.Pose.Power:0.00}, rotor {view.Pose.Rotor:0.00}, condition {view.Health:0}, {(view.Flight is { HardestHit: > 0f } hit ? $"hardest hit {hit.HardestHit:0.0} m/s on the {(hit.HitFloor ? "ground" : "side")}, " : "")}{(_pilot == null ? "" : $"{_pilot.Doing}, ")}{(view.Moves ? "moves" : "rests")}, {(view.Mine ? "flown here" : "shown")}, seats {(view.Data.Seats[0] == null ? "free" : "taken")}/{(view.Data.Seats[1] == null ? "free" : "taken")}");

    private static string Done(string problem) => problem == null ? "PASS asked for" : $"FAIL {problem}";
    private static string Check(bool good, string text) => $"{(good ? "PASS" : "FAIL")} {text}";
    private static float Number(string text) => float.Parse(text, CultureInfo.InvariantCulture);
}
