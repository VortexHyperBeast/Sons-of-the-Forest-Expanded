using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Sons.Items.Core;
using Sons.Quality;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedTestConsole;

/// <summary>Puts the game's night vision goggles on and off, takes pictures and measures how long a frame takes.</summary>
internal static class Goggles
{
    private const string Plain = "nightvision";
    private const int Battery = 527; // From the calls of the goggles.
    private const float Settle = 2f;
    private const int LeastPoints = 40; // Of every fourth point of the screen: somebody 10 m away has thousands.
    private const int MostByChance = 40;
    private static readonly EquipmentSlot[] Slots = Enum.GetValues<EquipmentSlot>();
    private static readonly Dictionary<string, (double Frame, double Gpu)> Measured = new();
    private static string _folder;

    public static void Init(string folder) => _folder = Path.Combine(folder, "pictures");

    public static IEnumerable<Step> Run(string[] words) => words.FirstOrDefault() switch
    {
        "on" => On(),
        "off" => Off(),
        "shows" when words.Length > 2 => Shows(words[1], words.Skip(2).ToArray()),
        _ => throw new CommandFailed("goggles on, goggles off or goggles shows PICTURE enemy friend animal (or nobody)"),
    };

    /// <summary>Looks at a picture taken before: are the colors of these in it, and is it more than one bright area?</summary>
    private static IEnumerable<Step> Shows(string name, string[] who)
    {
        var file = Path.Combine(_folder, $"{name}.png");
        if (!File.Exists(file))
            throw new CommandFailed($"there is no picture {name}");
        var picture = new Texture2D(2, 2);
        PictureLook look;
        try
        {
            if (!ImageConversion.LoadImage(picture, new Il2CppStructArray<byte>(File.ReadAllBytes(file)), false))
                throw new CommandFailed($"{name} cannot be read");
            var (width, points) = (picture.width, picture.GetPixels32());
            look = PictureLook.Of(width, picture.height, (x, y) =>
            {
                var c = points[y * width + x];
                return (c.r, c.g, c.b);
            });
        }
        finally
        {
            UnityEngine.Object.Destroy(picture);
        }

        if (look.WashedOut > 0.5f)
            throw new CommandFailed($"{name} is washed out: {look}");
        foreach (var one in who)
        {
            if (one == "nobody" ? look.Orange > MostByChance : look.Count(one) < LeastPoints)
                throw new CommandFailed($"{name} does not show {one}: {look}");
        }

        ConsoleLog.Info($"{name}: {look}");
        yield break;
    }

    private static int Id()
    {
        foreach (var item in ItemDatabaseManager.Items)
        {
            if (item != null && item.Name != null && Names.Plain(item.Name).Contains(Plain))
                return item._id;
        }

        throw new CommandFailed("the game has no night vision goggles");
    }

    private static List<EquipmentSlot> Worn(int id) => Slots.Where(s => LocalPlayer.Inventory.HasInSlot(s, id)).ToList();

    private static IEnumerable<Step> On()
    {
        World.RequireWorld();
        var id = Id();
        var inventory = LocalPlayer.Inventory;
        if (World.Amount(id) < 1)
            inventory.AddItem(id, 1, true, false, null);
        if (World.Amount(Battery) < 2)
            inventory.AddItem(Battery, 2, true, false, null);
        yield return Step.WaitUpTo(3f, () => World.Amount(id) > 0);
        if (Worn(id).Count == 0)
            inventory.TryEquip(id, false, false, false);
        yield return Step.Until($"the goggles ({id}) to be put on", 20f, () => Worn(id).Count > 0);
        yield return Step.WaitUpTo(20f, () => CoreCommands.Ask("goggles status").Contains("worn True"));
        yield return Step.Wait(1.5f); // They fade in.
        ConsoleLog.Info($"goggles {id} in slot {string.Join(" ", Worn(id))}. {CoreCommands.Ask("goggles status")}");
    }

    private static IEnumerable<Step> Off()
    {
        World.RequireWorld();
        var id = Id();
        foreach (var slot in Worn(id))
            LocalPlayer.Inventory.UnequipItemAtSlot(slot, false, true, false, false, false, false);
        yield return Step.Until("the goggles to be taken off", 20f, () => Worn(id).Count == 0);
        yield return Step.Wait(1.5f);
    }

    /// <summary>"MaleCannibal" is only the name to spawn one with: the game calls the men Carl, Andy, Billy and so on.</summary>
    private static bool IsCalled(Sons.Ai.Vail.VailActor actor, string type) => type.EndsWith("Cannibal", StringComparison.OrdinalIgnoreCase)
        ? actor.ClassId == Sons.Ai.Vail.VailActorClassId.Cannibal && !actor.IsDead()
        : actor.TypeId.ToString().Contains(type, StringComparison.OrdinalIgnoreCase);

    /// <summary>Looks at the nearest character of this type while the picture is taken.</summary>
    public static IEnumerable<Step> PictureOf(string name, string type)
    {
        World.RequireWorld();
        var target = Sons.Ai.Vail.VailActorManager.GetActiveActors()
            .Where(a => a != null && IsCalled(a, type))
            .MinBy(a => Vector3.Distance(a.transform.position, LocalPlayer.Transform.position)) ?? throw new CommandFailed($"no {type} near");
        ConsoleLog.Info(FormattableString.Invariant($"{target.TypeId} is {Vector3.Distance(target.transform.position, LocalPlayer.Transform.position):0} m away"));
        var until = Time.realtimeSinceStartup + 0.7f;
        // The player's own way of looking: turning only the camera is undone by the game in the same frame.
        void Look()
        {
            if (target != null)
                LocalPlayer.SetLookRotation(Quaternion.LookRotation(target.transform.position + Vector3.up - LocalPlayer.MainCamTr.position), false, false);
        }

        yield return Step.WaitUpTo(2f, () =>
        {
            Look();
            return Time.realtimeSinceStartup > until;
        });
        foreach (var step in Picture(name, Look))
            yield return step;
        if (target == null)
            throw new CommandFailed($"the {type} is gone");
        var at = LocalPlayer.MainCam.WorldToViewportPoint(target.transform.position + Vector3.up);
        var where = FormattableString.Invariant($"{target.TypeId} at {at.x:0.00} {at.y:0.00} of the picture, {at.z:0} m away");
        if (at.z <= 0f || at.x is < 0.15f or > 0.85f || at.y is < 0.15f or > 0.85f)
            throw new CommandFailed($"not in the middle: {where}");
        ConsoleLog.Info(where);
    }

    /// <summary>Several pictures shortly after each other, so that one can see how somebody moves. The view follows him all the time.</summary>
    public static IEnumerable<Step> FilmOf(string name, int count, string type)
    {
        World.RequireWorld();
        if (string.IsNullOrEmpty(name) || name.Any(c => !char.IsLetterOrDigit(c) && c != '-'))
            throw new CommandFailed("film NAME 6 at Moose, the name with letters, digits and - only");
        var target = Sons.Ai.Vail.VailActorManager.GetActiveActors()
            .Where(a => a != null && IsCalled(a, type))
            .MinBy(a => Vector3.Distance(a.transform.position, LocalPlayer.Transform.position)) ?? throw new CommandFailed($"no {type} near");
        Directory.CreateDirectory(_folder);
        var files = Enumerable.Range(1, count).Select(i => Path.Combine(_folder, $"{name}-{i}.png")).ToList();
        files.ForEach(File.Delete);
        var (taken, next, log) = (0, Time.realtimeSinceStartup + 1f, "");
        yield return Step.Until("the pictures", 30f, () =>
        {
            if (target == null)
                throw new CommandFailed($"the {type} is gone");
            var at = target.transform.position;
            LocalPlayer.SetLookRotation(Quaternion.LookRotation(at + Vector3.up * 0.8f - LocalPlayer.MainCamTr.position), false, false);
            var now = Time.realtimeSinceStartup;
            // The one before is written first, otherwise the game stops for all of them at once.
            if (taken < count && now >= next && (taken == 0 || File.Exists(files[taken - 1])))
            {
                next = now + 0.15f;
                log += FormattableString.Invariant($" {now:0.00} s {at.x:0.0} {at.z:0.0};");
                ScreenCapture.CaptureScreenshot(files[taken++]);
            }

            return taken == count && files.All(f => File.Exists(f) && new FileInfo(f).Length > 0);
        });
        ConsoleLog.Info($"pictures/{name}-1 to {count}.png:{log}");
    }

    /// <summary>A picture of the whole screen, taken by the game itself.</summary>
    /// <param name="meanwhile">In every frame until it is there.</param>
    public static IEnumerable<Step> Picture(string name, Action meanwhile = null)
    {
        // Of anything: the world, the inventory, the book, scenes, the main menu.
        if (string.IsNullOrEmpty(name) || name.Any(c => !char.IsLetterOrDigit(c) && c != '-'))
            throw new CommandFailed("picture NAME, with letters, digits and - only");
        // A test that stares at something shall have it in the picture.
        if (meanwhile == null && CoreCommands.Installed && CoreCommands.Ask("turn").StartsWith("PASS"))
        {
            meanwhile = () => CoreCommands.Ask("turn");
            yield return Step.WaitUpTo(0.7f, () =>
            {
                meanwhile();
                return false;
            });
        }

        Directory.CreateDirectory(_folder);
        var file = Path.Combine(_folder, $"{name}.png");
        File.Delete(file);
        ScreenCapture.CaptureScreenshot(file);
        yield return Step.Until("the picture", 10f, () =>
        {
            meanwhile?.Invoke();
            return File.Exists(file) && new FileInfo(file).Length > 0;
        });
        ConsoleLog.Info($"pictures/{name}.png, {new FileInfo(file).Length / 1024} KB");
    }

    /// <summary>"frames NAME 8" measures, "frames compare A B 2" says whether B takes at most 2 ms longer than A.</summary>
    public static IEnumerable<Step> Frames(string[] words)
    {
        if (words.Length == 4 && words[0] == "compare" && World.TryNumber(words[3], out var most))
            return Compare(words[1], words[2], most);
        if (words.Length > 4 && words[0] == "turns" && World.TryNumber(words[1], out var limit))
        {
            var both = string.Join(' ', words.Skip(2)).Split(" or ");
            if (both.Length == 2)
                return Turns(limit, both[0], both[1]);
        }

        if (words.Length == 2 && World.TryNumber(words[1], out var seconds) && seconds is >= 2 and <= 30)
            return Measure(words[0], seconds);
        throw new CommandFailed("frames NAME 8, frames compare NAME NAME 2, or frames turns 2 goggles mode night or goggles mode thermal");
    }

    /// <summary>Limits on the frame rate and the game's own scaling of the picture would hide the cost, so both are held still meanwhile.</summary>
    private static IEnumerable<Step> Measure(string name, float seconds)
    {
        World.RequireWorld();
        var (sync, limit) = (QualitySettings.vSyncCount, Application.targetFrameRate);
        var scale = DynamicResolutionScaler.GetCurrentScale();
        var frames = 0;
        double gpu = 0;
        var gpuFrames = 0;
        var timings = new Il2CppStructArray<FrameTiming>(1);
        try
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            DynamicResolutionScaler.SetOverride(true, scale);
            yield return Step.Wait(Settle);
            var (start, first) = (Time.realtimeSinceStartupAsDouble, Time.frameCount);
            yield return Step.WaitUpTo(seconds, () =>
            {
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, timings) > 0 && timings[0].gpuFrameTime > 0)
                {
                    gpu += timings[0].gpuFrameTime;
                    gpuFrames++;
                }

                return false;
            });
            frames = Time.frameCount - first;
            if (frames < 10)
                throw new CommandFailed($"only {frames} frames");
            Measured[name] = ((Time.realtimeSinceStartupAsDouble - start) * 1000 / frames, gpuFrames == 0 ? 0 : gpu / gpuFrames);
        }
        finally
        {
            QualitySettings.vSyncCount = sync;
            Application.targetFrameRate = limit;
            DynamicResolutionScaler.SetOverride(false, scale);
        }

        ConsoleLog.Info($"{name}: {Describe(name)}, {frames} frames, picture scale {scale:0.00}, {Screen.width} x {Screen.height}");
    }

    /// <summary>
    /// The core is told one thing, then the other, in turns, in the same place. Night, moon and animals change the time per frame by itself
    /// within minutes, so two measurements far apart say little.
    /// </summary>
    private static IEnumerable<Step> Turns(float most, string first, string second)
    {
        World.RequireWorld();
        var (sync, limit) = (QualitySettings.vSyncCount, Application.targetFrameRate);
        var scale = DynamicResolutionScaler.GetCurrentScale();
        var times = new[] { new List<double>(), new List<double>() };
        try
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            DynamicResolutionScaler.SetOverride(true, scale);
            yield return Step.Wait(Settle);
            foreach (var turn in new[] { 0, 1, 1, 0, 0, 1, 1, 0 })
            {
                CoreCommands.Run(turn == 0 ? first : second);
                yield return Step.Wait(1.5f);
                var (start, frame) = (Time.realtimeSinceStartupAsDouble, Time.frameCount);
                yield return Step.Wait(3f);
                times[turn].Add((Time.realtimeSinceStartupAsDouble - start) * 1000 / Math.Max(1, Time.frameCount - frame));
            }
        }
        finally
        {
            QualitySettings.vSyncCount = sync;
            Application.targetFrameRate = limit;
            DynamicResolutionScaler.SetOverride(false, scale);
        }

        var more = times[1].Average() - times[0].Average();
        string All(int turn) => string.Join(" ", times[turn].Select(t => t.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)));
        var text = FormattableString.Invariant($"\"{second}\" takes {more:0.00} ms more per frame than \"{first}\" (limit {most:0.0}): {All(1)} against {All(0)}");
        if (more > most)
            throw new CommandFailed(text);
        ConsoleLog.Info(text);
    }

    private static string Describe(string name) => FormattableString.Invariant($"{Measured[name].Frame:0.00} ms per frame, graphics chip {(Measured[name].Gpu > 0 ? $"{Measured[name].Gpu:0.00} ms" : "unknown")}");

    private static IEnumerable<Step> Compare(string before, string after, float most)
    {
        if (!Measured.ContainsKey(before) || !Measured.ContainsKey(after))
            throw new CommandFailed($"measure {before} and {after} first");
        var more = Measured[after].Frame - Measured[before].Frame;
        var text = FormattableString.Invariant($"{after} takes {more:0.00} ms more than {before} (limit {most:0.0}): {Describe(before)}; {Describe(after)}");
        if (more > most)
            throw new CommandFailed(text);
        ConsoleLog.Info(text);
        yield break;
    }
}
