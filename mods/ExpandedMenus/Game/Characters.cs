using UnityEngine;
using HarmonyLib;
using Sons.Wearable.Race;
using TheForest.Utils;

namespace ExpandedMenus;

/// <summary>
/// Gives this player the character of the settings. The choice is read once for each world, when it starts, so nobody changes in
/// the middle of a game. The game itself tells the other players, as for the character it would have chosen.
/// </summary>
public static class Characters
{
    private const float CheckEvery = 2;
    private const int MostTries = 5;

    private static bool _read, _settingUp;
    private static int? _number;
    private static float _next;
    private static int _tries;

    /// <summary>What the last check in a world said, for the test console.</summary>
    internal static string State { get; private set; } = "no world yet";

    /// <summary>A new world begins: from here on the choice stands.</summary>
    internal static void Read()
    {
        if (_read)
            return;
        _read = true;
        _number = Looks.Number(Config.Character.Value);
        _tries = 0;
        _next = 0;
        State = "not in the world yet";
    }

    internal static void Forget() => _read = false;

    /// <summary>A saved world brings its own character, and in a game for one nobody asks for a new one: so it is checked.</summary>
    internal static void Update(float now)
    {
        if (!_read || now < _next)
            return;
        _next = now + CheckEvery;
        if (!LocalPlayer.IsInWorld)
            return;
        var system = LocalPlayer.RaceSystem;
        if (system == null)
            return;
        var has = (int)system.CurrentRace;
        if (_number is not { } wanted || has == wanted)
        {
            State = $"{Looks.Name(has)}{(_number == null ? ", chosen by the game" : "")}";
            _tries = 0;
            return;
        }
        if (_tries >= MostTries)
            return;
        _tries++;
        system.ApplyRace((PlayerRace.Race)wanted);
        State = $"{Looks.Name(has)} instead of {Looks.Name(wanted)}, tried {_tries} times";
        Core.Log($"character: {Looks.Name(has)} becomes {Looks.Name(wanted)}");
    }

    /// <summary>In a multiplayer game the game draws lots here and tells everybody: the right one at once.</summary>
    [HarmonyPatch(typeof(BoltPlayerSetup), nameof(BoltPlayerSetup.LocalAttached))]
    private static class SetUp
    {
        private static void Prefix()
        {
            Read();
            _settingUp = true;
        }

        private static void Finalizer() => _settingUp = false;
    }

    [HarmonyPatch(typeof(PlayerRaceSystem), nameof(PlayerRaceSystem.GetRandomRace))]
    private static class Lots
    {
        private static void Postfix(ref PlayerRace.Race __result)
        {
            if (_settingUp && _number is { } number)
                __result = (PlayerRace.Race)number;
        }
    }
}
