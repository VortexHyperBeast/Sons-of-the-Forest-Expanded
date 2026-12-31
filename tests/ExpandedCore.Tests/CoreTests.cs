using System.IO.Compression;
using System.Text.Json;
using Xunit;

namespace ExpandedCore.Tests;

public sealed class CoreTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory().FullName;

    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public void Allowlist_reads_adds_and_keeps_notes()
    {
        var file = Path.Combine(_root, "allow.txt");
        File.WriteAllText(file, "# friends\n76561190000000001 # Ann");
        var list = new Allowlist(file);
        Assert.False(list.Allows(76561190000000001));
        Assert.True(list.Refresh());
        Assert.True(list.Allows(76561190000000001));
        Assert.True(list.Add(76561190000000002));
        Assert.False(list.Add(76561190000000002));
        Assert.False(list.Add(0));
        var again = new Allowlist(file);
        again.Refresh();
        Assert.Equal(2, again.Count);
        Assert.Contains("# Ann", File.ReadAllText(file));
        File.Delete(file);
        Assert.True(list.Refresh());
        Assert.False(list.Allows(76561190000000001));
    }

    [Fact]
    public void Redact_hides_accounts_and_the_windows_name()
    {
        Assert.Equal(@"C:\Users\<user>\AppData\Saves\...0123\x", Redact.Text(@"C:\Users\Some One\AppData\Saves\76561190000000123\x"));
        Assert.Equal("...0007", Redact.Id(76561190000000007));
        Assert.Equal("unknown", Redact.Id(0));
    }

    [Fact]
    public void Safe_mode_stops_a_feature_that_keeps_failing_but_not_a_rare_error()
    {
        var rare = new SafeMode();
        for (var i = 0; i < 50; i++)
            Assert.False(rare.Error(i * 20f));
        var bad = new SafeMode();
        Assert.Equal(1, Enumerable.Range(0, 20).Count(i => bad.Error(i)));
        Assert.True(bad.Off);
        bad.Reset();
        Assert.False(bad.Off);
    }

    [Fact]
    public void Cost_meter_counts()
    {
        var meter = new CostMeter();
        Assert.Equal(0, meter.Average);
        var ms = System.Diagnostics.Stopwatch.Frequency / 1000;
        Assert.True(meter.Add(ms));
        Assert.True(meter.Add(3 * ms));
        Assert.False(meter.Add(2 * ms));
        Assert.Equal(2, meter.Average, 3);
        Assert.Equal(3, meter.Worst, 3);
        Assert.Equal(2, meter.LastMs, 3);
    }

    [Fact]
    public void Cost_meter_tells_stalls_from_own_work()
    {
        var meter = new CostMeter();
        Assert.Equal(0, meter.AverageOwn);
        var ms = System.Diagnostics.Stopwatch.Frequency / 1000;
        meter.Add(ms);
        meter.Own(1);
        meter.Add(41 * ms); // Stood still for 40 ms.
        meter.Own(1);
        Assert.Equal(21, meter.Average, 3);
        Assert.Equal(1, meter.AverageOwn, 3);
        Assert.Equal(1, meter.WorstOwn, 3);
        meter.Reset();
        Assert.Equal(0, meter.AverageOwn);
    }

    [Fact]
    public void What_our_code_refers_to_is_loaded_ahead()
    {
        LoadedCode.Watch();
        var before = LoadedCode.Count;
        Assert.True(LoadedCode.LoadAhead(typeof(CoreTests).Assembly) > 5);
        Assert.Contains(AppDomain.CurrentDomain.GetAssemblies(), a => a.GetName().Name == "xunit.core");
        Assert.Equal(LoadedCode.Count > before, LoadedCode.Since(before) != "");
    }

    [Fact]
    public void A_long_frame_blames_the_feature_only_for_its_own_part()
    {
        Assert.Equal(40, new LongFrame(40, 38, 0, 0, false).Own); // Compiling is ours.
        Assert.Equal(2, new LongFrame(40, 0, 38, 0, false).Own);
        Assert.Equal(1, new LongFrame(40, 0, 38, 39, false).Own); // The thread waited for the clean-up: counted once.
        Assert.Equal(0, new LongFrame(40, 0, 0, 0, true).Own);

        Assert.Equal(65, new LongFrame(81, 65, 0, 63, false).Own); // It waited while compiling.
        Assert.Equal(2, new LongFrame(40, 0, 0, 0, false) { Waiting = 38 }.Own); // Inside the game's own work.
        Assert.Equal(50, new LongFrame(50, 0, 0, 45, false, "Sons.Item").Own);
        Assert.Equal(3, new LongFrame(50, 0, 0, 47, false).Own);

        var probe = new LongFrameProbe(7);
        GC.Collect();
        var frame = probe.Explain(1000, 8);
        Assert.True(frame.ModCleanup > 0);
        Assert.True(frame.GameCleanup);
        Assert.False(new LongFrameProbe(7).Explain(5, 7).GameCleanup);
    }

    [Fact]
    public void Backups_copy_a_changed_world_and_keep_three()
    {
        var save = Path.Combine(_root, "Saves", "Multiplayer", "42");
        var backups = new Backups(Path.Combine(_root, "backups")) { Keep = 3 };
        var time = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        Assert.Null(backups.Make(save, time));
        Directory.CreateDirectory(Path.Combine(save, "sub"));
        Assert.Null(backups.Make(save, time));
        File.WriteAllText(Path.Combine(save, "sub", "a.txt"), "1");
        var copy = backups.Make(save, time);
        Assert.Equal("1", File.ReadAllText(Path.Combine(copy, "sub", "a.txt")));
        Assert.Null(backups.Make(save, time.AddMinutes(1)));

        // Something else in that folder is never touched.
        var other = Directory.CreateDirectory(Path.Combine(copy, "..", "mine")).FullName;
        for (var i = 1; i <= 5; i++)
        {
            File.WriteAllText(Path.Combine(save, "sub", "a.txt"), i.ToString());
            File.SetLastWriteTimeUtc(Path.Combine(save, "sub", "a.txt"), time.AddHours(i));
            Assert.NotNull(backups.Make(save, time.AddHours(i)));
        }

        Assert.True(Directory.Exists(other));
        var kept = Directory.GetDirectories(Path.Combine(_root, "backups", "Multiplayer-42")).Select(Path.GetFileName).OrderBy(n => n).ToList();
        Assert.Equal(new[] { "20260101-150000", "20260101-160000", "20260101-170000", "mine" }, kept);
        Assert.Equal("5", File.ReadAllText(Path.Combine(save, "sub", "a.txt")));
    }

    [Fact]
    public void Save_format_is_found_in_the_nested_text_of_a_save()
    {
        Assert.Equal(0, SaveFormat.Read(Path.Combine(_root, "none")));
        var save = Directory.CreateDirectory(Path.Combine(_root, "save")).FullName;
        Write(save, "GameStateSaveData.json", "{\"SotfExpandedFormat\":9}");
        Assert.Equal(0, SaveFormat.Read(save));
        // As SonsSdk stores it: our data as text, in a list as text, in the game's own wrapper.
        var ours = JsonSerializer.Serialize(new { SotfExpandedFormat = 12, WorldId = "x" });
        var list = JsonSerializer.Serialize(new[] { new { Name = "SotfExpanded", Data = ours } });
        Write(save, "ModSaveData.json", JsonSerializer.Serialize(new { Version = "0.0.0", Data = new { Mod = JsonSerializer.Serialize(new { ModData = list }) } }));
        Assert.Equal(12, SaveFormat.Read(save));
        File.WriteAllText(Path.Combine(save, "ModSaveData.json"), "{\"SotfExpandedFormat\":7}");
        Assert.Equal(7, SaveFormat.Read(save));
    }

    private static void Write(string folder, string name, string text)
    {
        using var zip = ZipFile.Open(Path.Combine(folder, "SaveData.zip"), ZipArchiveMode.Update);
        using var writer = new StreamWriter(zip.CreateEntry(name).Open());
        writer.Write(text);
    }

    [Fact]
    public void Freeze_watch_writes_the_start_and_the_end_once()
    {
        var lines = new List<string>();
        var watch = new FreezeWatch(TimeSpan.FromSeconds(5), lines.Add);
        var time = new DateTime(2026, 1, 1);
        watch.Look(time.AddYears(1));
        watch.Doing = "loading";
        watch.Beat(time);
        watch.Look(time.AddSeconds(4));
        Assert.Empty(lines);
        watch.Look(time.AddSeconds(6));
        watch.Look(time.AddSeconds(9));
        watch.Beat(time.AddSeconds(12));
        watch.Beat(time.AddSeconds(13));
        Assert.Equal(new[] { "freeze: no answer for 6 s, while: loading", "freeze: over after 12 s" }, lines);
    }

    private static int CallsMuch(int number)
    {
        var list = new List<int> { number, 2 };
        switch (number)
        {
            case 0: return 1;
            case 1: return list.Count;
            case 2: return (int)Math.Round(3.5);
            case 3: return Math.Max(4, number);
        }

        return list.Select(n => (long)n + 5000000000L).Count(n => n > 3) + string.Concat("a", number.ToString()).Length;
    }

    [Fact]
    public void Calls_in_a_method_are_found_and_compiled()
    {
        var method = typeof(CoreTests).GetMethod(nameof(CallsMuch), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        var called = IlCalls.In(method).ToList();
        Assert.Contains(called, c => c.DeclaringType == typeof(Math) && c.Name == "Round");
        Assert.Contains(called, c => c.DeclaringType == typeof(List<int>) && c.Name == "Add");
        Assert.Contains(called, c => c.Name == "Select" && !c.ContainsGenericParameters);
        Assert.Contains(called, c => c.DeclaringType == typeof(string) && c.Name == "Concat");
        Assert.True(IlCalls.Compile(new[] { method }, _ => true) >= called.Distinct().Count());
    }

    private readonly record struct Spot(float X, float Y);

    private static class Slow
    {
        public static readonly int Ran = Count();
        private static int Count() => ++SlowRuns;
    }

    private static int SlowRuns;
    private static T First<T>(IEnumerable<T> all, Func<T, bool> fits) => all.FirstOrDefault(fits);

    private static float Sorts(int count)
    {
        var all = Enumerable.Range(0, count).Select(i => (Id: i, At: new Spot(count - i, i))).OrderBy(t => t.At.X).ToList();
        all.Sort((a, b) => a.At.Y.CompareTo(b.At.Y));
        var known = all.GroupBy(t => t.At).ToDictionary(g => g.Key, g => g.Count());
        return known.Count + First(all, t => t.Id == 1).At.X + all.Where(t => t.Id > 0).Max(t => t.At.Y) + Slow.Ran;
    }

    [Fact]
    public void Nothing_is_left_to_compile_at_the_first_use()
    {
        const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly;
        var ours = typeof(CoreTests).Assembly;
        var methods = new[] { typeof(CoreTests) }.Concat(typeof(CoreTests).GetNestedTypes(all)).Where(t => !t.ContainsGenericParameters)
            .SelectMany(t => t.GetMethods(all | System.Reflection.BindingFlags.Public)).Where(m => m.Name.Contains("Sorts")).ToList();
        foreach (var method in methods)
            System.Runtime.CompilerServices.RuntimeHelpers.PrepareMethod(method.MethodHandle);
        Assert.True(IlCalls.Compile(methods, a => a == ours) > 100);
        Assert.Equal(0, SlowRuns); // Compiled, but not run.
        var before = System.Runtime.JitInfo.GetCompiledMethodCount(currentThread: true);
        Sorts(5);
        Assert.InRange(System.Runtime.JitInfo.GetCompiledMethodCount(currentThread: true) - before, 0, 15);
    }

    [Fact]
    public void Late_compiling_is_named()
    {
        using var late = new LateCode();
        _ = late.Take();
        _ = new Dictionary<Spot, Spot> { [new Spot(1, 2)] = new Spot(3, 4) };
        var names = new List<string>();
        for (var i = 0; i < 100 && !names.Any(n => n.Contains("Dictionary") && n.Contains("Spot")); i++)
        {
            Thread.Sleep(50);
            names.AddRange(late.Take());
        }

        Assert.Contains(names, n => n.Contains("Dictionary") && n.Contains("Spot"));
    }

    [Fact]
    public void Time_inside_the_games_work_is_summed_and_explained()
    {
        var meter = new HookMeter();
        for (var i = 0; i < 2; i++)
        {
            var mark = HookMeter.Begin();
            Thread.Sleep(3);
            Assert.True(meter.End(mark) >= 2);
        }

        Assert.True(meter.Take() >= System.Diagnostics.Stopwatch.Frequency / 250);
        Assert.Equal(0, meter.Take());
        var frame = new LongFrame(10, 1, 0, 0, false).With(new HookMeter.Parts(20, 2, 3));
        Assert.Equal((10, 3, 3), (frame.Waiting, frame.Compiling, frame.ModCleanup));
    }
}
