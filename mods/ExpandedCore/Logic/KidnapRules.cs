using System.Globalization;

namespace ExpandedCore;

public enum Captivity
{
    Free,
    /// <summary>Somebody pulls him away right now.</summary>
    Dragged,
    /// <summary>He sits in a camp and waits.</summary>
    Held,
}

/// <summary>When a tribe takes Kelvin, and how he gets away. Times are hours of the game unless said otherwise.</summary>
public static class KidnapRules
{
    public const float Every = 120f;
    public const float EscapesAfter = 96f;
    /// <summary>Seconds nobody helps him before they dare.</summary>
    public const float LeftAloneFor = 10f;
    public const float KidnapperWithin = 20f;
    public const float PlayerKeepsAway = 12f;
    /// <summary>A player this close frees him.</summary>
    public const float CatchesAt = 3.5f;
    /// <summary>Gone from sight: metres to every player.</summary>
    public const float GoneAt = 45f;
    /// <summary>Seconds after which he is gone if nobody is close behind.</summary>
    public const float LongestDrag = 90f;
    public const float LostAfter = 25f;
    public const float LeastWay = 150f;
    public const float FreesSeconds = 5f;
    public const float FreesWithin = 2.2f;
    public const float GuardsComeAt = 130f;
    /// <summary>Guards at the prisoner, by the players who come for him.</summary>
    public static int Guards(int players) => Math.Clamp(players + 1, 3, 5);

    /// <summary>How likely they take him instead of leaving him there.</summary>
    public static float Chance(float hatred) => Math.Clamp(0.25f + hatred / 200f, 0.25f, 0.75f);

    /// <summary>On his way he often stands next to a player, because he comes out of the fight: only a player at the one on the ground keeps him away then.</summary>
    /// <param name="lost">Part of his health the kidnapper lost since he began.</param>
    /// <param name="player">Metres from him to the nearest player who stands.</param>
    /// <param name="beside">The same from the one on the ground.</param>
    public static bool LetsGo(bool pulls, float lost, float player, float beside) => lost > 0.3f || (pulls ? player : beside) < CatchesAt;

    /// <summary>Which one goes, smaller is better: the nearest, but rather one whom no player keeps busy.</summary>
    public static float Prefers(float metres, float player) => metres + (player < CatchesAt * 1.5f ? 100f : 0f);

    public static bool IsAway(float player, float seconds) => player > GoneAt || (seconds > LostAfter && player > 0.6f * GoneAt) || seconds > LongestDrag;

    /// <summary>The nearest camp of the tribe that is worth a rescue, otherwise the furthest.</summary>
    /// <returns>-1 when there is none.</returns>
    public static int Camp(IReadOnlyList<float> metres)
    {
        var best = -1;
        for (var i = 0; i < metres.Count; i++)
        {
            if (best < 0 || (metres[i] >= LeastWay ? metres[best] < LeastWay || metres[i] < metres[best] : metres[best] < LeastWay && metres[i] > metres[best]))
                best = i;
        }

        return best;
    }
}

/// <summary>Where Kelvin is held. Saved with the world, and the map of every player shows it.</summary>
public sealed class Captive
{
    public Captivity State { get; private set; }
    public int Tribe { get; private set; } = -1;
    public float X { get; private set; }
    public float Y { get; private set; }
    public float Z { get; private set; }
    public float Since { get; private set; }
    public float NextAt { get; set; }
    public bool Guarded { get; set; }

    public void Drag(int tribe, float hours) => (State, Tribe, Since) = (Captivity.Dragged, tribe, hours);

    public void Hold(int tribe, float x, float y, float z, float hours) =>
        (State, Tribe, X, Y, Z, Since, Guarded) = (Captivity.Held, tribe, x, y, z, hours, false);

    public void Free(float hours) => (State, Tribe, NextAt, Guarded) = (Captivity.Free, -1, hours + KidnapRules.Every, false);

    public override string ToString()
    {
        string Text(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);
        // Being dragged is not saved: after loading he lies there and is free.
        var state = State == Captivity.Dragged ? Captivity.Free : State;
        return $"1|{(int)state}|{Tribe}|{Text(X)}|{Text(Y)}|{Text(Z)}|{Text(Since)}|{Text(NextAt)}|{(Guarded ? 1 : 0)}";
    }

    public static Captive Read(string text)
    {
        var found = new Captive();
        var parts = (text ?? "").Split('|');
        if (parts.Length != 9 || parts[0] != "1" || !int.TryParse(parts[1], out var state) || !int.TryParse(parts[2], out var tribe))
            return found;
        var numbers = new float[5];
        for (var i = 0; i < numbers.Length; i++)
        {
            if (!float.TryParse(parts[3 + i], NumberStyles.Float, CultureInfo.InvariantCulture, out numbers[i]) || !float.IsFinite(numbers[i]))
                return found;
        }

        found.NextAt = numbers[4];
        if (state != (int)Captivity.Held || tribe < 0)
            return found;
        found.Hold(tribe, numbers[0], numbers[1], numbers[2], numbers[3]);
        found.Guarded = parts[8] == "1";
        return found;
    }

    /// <summary>For the map. Empty while he is free.</summary>
    public string Place => State != Captivity.Held ? "" : FormattableString.Invariant($"{X:0},{Z:0}");

    public static (float X, float Z)? PlaceOf(string text)
    {
        var parts = (text ?? "").Split(',');
        return parts.Length == 2 && float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var z)
            ? (x, z)
            : null;
    }
}
