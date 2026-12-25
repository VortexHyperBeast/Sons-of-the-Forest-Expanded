namespace ExpandedCore;

/// <summary>How fast a river carries logs. In the game they creep.</summary>
public enum RiverSpeed { Off, Fast, Faster }

/// <summary>
/// The way of one log in a river: soon as fast as wanted, but never faster, and without the jumps that throw logs out of the water.
/// Plain numbers, X and Z along the ground, Y up.
/// </summary>
public sealed class RiverRules
{
    private const float Pull = 2.5f; // Metres per second, per second.
    private const float MostUp = 0.6f; // A log that bobs is fine, one that jumps lands on the bank.
    private const float SidewaysFade = 1.5f; // Per second.
    private const float TurnTime = 0.6f; // The surface is made of flat pieces, so its direction jumps.
    private const float FlatFor = 4f; // Seconds a log goes on where the water has no direction.
    private const float LeastSlope = 0.004f;
    private const float LeastFlow = 0.05f;
    private const float Moving = 0.4f;
    private const float JammedAfter = 2.5f;
    private const float FirstRest = 4f;
    private const float LongestRest = 30f;
    private const float LongestStep = 0.25f;

    private float _slowFor;
    private float _restLeft;
    private float _rest = FirstRest;
    private float _flatFor = float.MaxValue;

    public float DirectionX { get; private set; }
    public float DirectionZ { get; private set; }

    /// <summary>It lies against something: leave it alone for a while, so that it does not shake and push.</summary>
    public bool Jammed => _restLeft > 0f;

    public static float Wanted(RiverSpeed speed) => speed switch
    {
        RiverSpeed.Fast => 3f,
        RiverSpeed.Faster => 5f,
        _ => 0f,
    };

    /// <summary>Where the water goes: its own movement if the game knows it, else downhill.</summary>
    public bool Flow(float flowX, float flowZ, float normalX, float normalZ, float seconds)
    {
        var (x, z) = Length(flowX, flowZ) > LeastFlow ? (flowX, flowZ) : (normalX, normalZ);
        var length = Length(x, z);
        if (!(length > LeastSlope)) // Also when it is no number.
        {
            _flatFor = _flatFor >= FlatFor ? _flatFor : _flatFor + seconds;
            return _flatFor < FlatFor;
        }

        (x, z) = (x / length, z / length);
        if (_flatFor >= FlatFor)
        {
            (DirectionX, DirectionZ) = (x, z);
        }
        else
        {
            var part = Math.Min(1f, seconds / TurnTime);
            var (newX, newZ) = (DirectionX + (x - DirectionX) * part, DirectionZ + (z - DirectionZ) * part);
            var newLength = Length(newX, newZ);
            (DirectionX, DirectionZ) = newLength < 0.1f ? (x, z) : (newX / newLength, newZ / newLength);
        }

        _flatFor = 0f;
        return true;
    }

    /// <param name="drag">What the game's water takes away, it is given back.</param>
    /// <returns>The new speed, or null when the log should be left to the game.</returns>
    public (float X, float Y, float Z)? Steer(float x, float y, float z, float wanted, float drag, float seconds)
    {
        seconds = Math.Min(seconds, LongestStep);
        if (wanted <= 0f || seconds <= 0f)
            return null;
        var along = x * DirectionX + z * DirectionZ;
        if (_restLeft > 0f)
        {
            _restLeft -= seconds;
            return y > MostUp ? (x, MostUp, z) : null;
        }

        if (along > Moving)
        {
            _slowFor = 0f;
            _rest = FirstRest;
        }
        else if ((_slowFor += seconds) > JammedAfter)
        {
            _slowFor = 0f;
            _restLeft = _rest;
            _rest = Math.Min(LongestRest, _rest * 2f);
            return null;
        }

        var (sideX, sideZ) = (x - along * DirectionX, z - along * DirectionZ);
        var fade = Math.Max(0f, 1f - SidewaysFade * seconds);
        // Faster than wanted, in a steep place: only back to it, slowly.
        along = along > wanted ? Math.Max(wanted, along - Pull * seconds) : Math.Min(wanted, along + (Pull + Math.Max(0f, drag) * wanted) * seconds);
        return (along * DirectionX + sideX * fade, Math.Min(y, MostUp), along * DirectionZ + sideZ * fade);
    }

    private static float Length(float x, float z) => MathF.Sqrt(x * x + z * z);
}
