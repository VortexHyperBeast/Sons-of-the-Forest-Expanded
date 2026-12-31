// How much there is to compile ahead for the real mod, and what takes long. Compiles only, nothing of the game runs.
//   CompileAhead <ExpandedCore.dll> <folder with dlls>...
using System.Diagnostics;
using System.Reflection;
using System.Runtime;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using ExpandedCore;

AssemblyLoadContext.Default.Resolving += (context, name) =>
    args.Skip(1).Select(folder => Path.GetFullPath(Path.Combine(folder, name.Name + ".dll"))).FirstOrDefault(File.Exists) is { } file ? context.LoadFromAssemblyPath(file) : null;
const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
var mod = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[0]));
var methods = mod.GetTypes().Where(t => !t.ContainsGenericParameters).SelectMany(t => t.GetMethods(all)).Where(m => !m.IsAbstract && !m.ContainsGenericParameters).ToList();
Report("our own methods", () => methods.Count(m => Try(m)));
bool OfGame(Assembly a) => a != mod && a.GetName().Name is { } name && !name.StartsWith("System.") && name != "netstandard";
// Step by step, to see what each kind adds.
Report("what they call in the game", () => methods.SelectMany(IlCalls.In).Distinct().Count(m => m is { ContainsGenericParameters: false, IsAbstract: false, DeclaringType: { IsGenericType: false } type } && !m.IsGenericMethod && OfGame(type.Assembly) && Try(m)));
var types = methods.SelectMany(IlCalls.In).Select(m => m.DeclaringType).Where(t => t is { ContainsGenericParameters: false } && OfGame(t.Assembly) && t.TypeInitializer != null).Distinct().ToList();
var slow = new List<(double Ms, string Name)>();
Report("what runs before a type of the game is used", () => types.Count(t =>
{
    var clock = Stopwatch.StartNew();
    var done = Try(t.TypeInitializer);
    slow.Add((clock.Elapsed.TotalMilliseconds, t.Name));
    return done;
}));
Console.WriteLine("AHEAD   longest: " + string.Join(", ", slow.OrderByDescending(s => s.Ms).Take(12).Select(s => FormattableString.Invariant($"{s.Name} {s.Ms:0.0} ms"))));
var kinds = new Dictionary<string, int>();
Report("everything else IlCalls finds", () => IlCalls.Compile(methods, a => a == mod || OfGame(a), m =>
{
    var kind = $"{m.DeclaringType?.Name} in {m.Module.Assembly.GetName().Name}";
    kinds[kind] = kinds.GetValueOrDefault(kind) + 1;
}));
foreach (var (kind, count) in kinds.OrderByDescending(k => k.Value).Take(40))
    Console.WriteLine($"AHEAD   {count} {kind}");

static bool Try(MethodBase method)
{
    try
    {
        RuntimeHelpers.PrepareMethod(method.MethodHandle);
        return true;
    }
    catch (Exception)
    {
        return false;
    }
}

static void Report(string what, Func<int> work)
{
    var (clock, count, bytes) = (Stopwatch.StartNew(), JitInfo.GetCompiledMethodCount(), JitInfo.GetCompiledILBytes());
    var asked = work();
    Console.WriteLine(FormattableString.Invariant($"AHEAD {what}: {asked} asked for, {JitInfo.GetCompiledMethodCount() - count} compiled, {(JitInfo.GetCompiledILBytes() - bytes) / 1024} KB, {clock.ElapsedMilliseconds} ms"));
}
