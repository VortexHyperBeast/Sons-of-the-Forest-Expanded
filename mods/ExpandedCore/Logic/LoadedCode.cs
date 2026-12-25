using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.Loader;

namespace ExpandedCore;

/// <summary>
/// The parts of the game (DLL files) our code uses are read from the disk at their first use, and the frame waits for that.
/// So they are read ahead, and each one that still comes late is noted.
/// </summary>
public static class LoadedCode
{
    private static readonly ConcurrentQueue<string> Names = new();

    public static int Count => Names.Count;

    public static string Since(int count) => string.Join("+", Names.Skip(count));

    public static void Watch() => AppDomain.CurrentDomain.AssemblyLoad += (_, loaded) => Names.Enqueue(loaded.LoadedAssembly.GetName().Name);

    /// <summary>Reads what an assembly refers to and what those refer to.</summary>
    /// <returns>How many are there now.</returns>
    public static int LoadAhead(Assembly from)
    {
        var context = AssemblyLoadContext.GetLoadContext(from) ?? AssemblyLoadContext.Default;
        var done = new HashSet<string>();
        var direct = Load(from);
        foreach (var assembly in direct)
            Load(assembly);
        return done.Count;

        List<Assembly> Load(Assembly assembly)
        {
            var loaded = new List<Assembly>();
            foreach (var name in assembly.GetReferencedAssemblies())
            {
                if (!done.Add(name.Name))
                    continue;
                try
                {
                    loaded.Add(context.LoadFromAssemblyName(name));
                }
                catch (Exception)
                {
                    done.Remove(name.Name); // Not there, then nobody needed it so far.
                }
            }

            return loaded;
        }
    }
}
