using System.Reflection;
using HarmonyLib;
using Patcher = HarmonyLib.Harmony;

namespace ExpandedCore;

/// <summary>Starts the features one by one, so that one that cannot start, or that is named in off.txt, does not take the others down.</summary>
internal sealed class Parts
{
    private readonly PartList _list;
    private readonly Patcher _harmony;
    private readonly Features _features;
    private readonly HashSet<Type> _claimed = new();
    private readonly List<string> _on = new();
    private readonly List<string> _off = new();
    private readonly List<string> _broken = new();
    private readonly List<string> _players = new();
    private readonly List<(string Name, Action Act)> _afterSettings = new();
    private readonly List<(string Name, Action Act)> _inGame = new();

    public Parts(string file, Patcher harmony, Features features)
    {
        _list = new PartList(File.Exists(file) ? File.ReadAllLines(file) : Array.Empty<string>());
        (_harmony, _features) = (harmony, features);
    }

    /// <param name="start">Its patches made by hand and whatever else it needs from the start.</param>
    /// <param name="afterSettings">Once its settings are there.</param>
    /// <param name="inGame">Each time a world is being loaded.</param>
    /// <param name="patches">Classes that hold patches with attributes, for this feature alone.</param>
    /// <param name="personal">Only does something for the player at this PC, so a dedicated server leaves it out.</param>
    public void Add(string name, Func<IFeature> make, Action<Patcher> start = null, Action afterSettings = null, Action inGame = null, Type[] patches = null, bool personal = false)
    {
        patches ??= Type.EmptyTypes;
        _claimed.UnionWith(patches);
        if (_list.IsOff(name))
        {
            _off.Add(name);
            return;
        }

        if (personal && Server.IsDedicated)
        {
            _players.Add(name);
            return;
        }

        try
        {
            foreach (var type in patches)
                Patch(type);
            start?.Invoke(_harmony);
            var feature = make();
            if (feature.Name != name)
                CoreLog.Fail($"the feature \"{feature.Name}\" is called \"{name}\" in the list");
            _features.Add(feature);
        }
        catch (Exception e)
        {
            _broken.Add(name);
            CoreLog.Fail($"{name}: could not start and is left out: {e}");
            return;
        }

        _on.Add(name);
        if (afterSettings != null)
            _afterSettings.Add((name, afterSettings));
        if (inGame != null)
            _inGame.Add((name, inGame));
    }

    /// <summary>What belongs to no feature must work, or the mod does not start.</summary>
    public void PatchTheRest()
    {
        foreach (var type in typeof(Parts).Assembly.GetTypes().Where(t => t.DeclaringType == null && !_claimed.Contains(t)))
            Patch(type);
        if (_off.Count > 0)
            CoreLog.Info($"left out by off.txt: {string.Join(", ", _off)}");
    }

    private void Patch(Type type)
    {
        foreach (var nested in type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
            Patch(nested);
        if (type.GetCustomAttributes(typeof(HarmonyPatch), false).Length > 0)
            _harmony.CreateClassProcessor(type).Patch();
    }

    public void AfterSettings() => DoAll(_afterSettings);

    public void InGame() => DoAll(_inGame);

    /// <summary>It was started and is not in off.txt, or runs at each player's PC while this is a server.</summary>
    public bool Runs(string name) => _on.Contains(name) || _players.Contains(name);

    /// <summary>Only if this feature is on.</summary>
    public void Do(string name, Action act)
    {
        if (!_on.Contains(name))
            return;
        try
        {
            act();
        }
        catch (Exception e)
        {
            CoreLog.Fail($"{name}: {e}");
        }
    }

    private void DoAll(List<(string Name, Action Act)> all)
    {
        foreach (var (name, act) in all)
            Do(name, act);
    }

    /// <summary>For tests. Which features run: all of them, or without those in off.txt.</summary>
    public string Describe() =>
        $"{(_broken.Count == 0 ? "PASS" : "FAIL")} {_on.Count} features on{(_off.Count == 0 ? "" : $", left out: {string.Join(", ", _off)}")}{(_broken.Count == 0 ? "" : $", could not start: {string.Join(", ", _broken)}")}";
}
