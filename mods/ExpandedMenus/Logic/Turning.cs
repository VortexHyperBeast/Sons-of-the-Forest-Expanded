namespace ExpandedMenus;

/// <summary>Which way the character next to the list faces: he turns slowly by himself, and as far as the player turns him.</summary>
public sealed class Turning
{
    /// <summary>He stands a little to the side and sways this far, in degrees.</summary>
    public const float Middle = 14, Sway = 22;

    /// <summary>So long he stays as the player left him, in seconds.</summary>
    public const float Patience = 4;

    /// <summary>A drag over the whole height of the screen, and one second of the stick at its end, in degrees.</summary>
    public const float PerScreen = 300, PerSecond = 170;

    private const float DeadZone = 0.2f, BackSpeed = 1.6f, CalmSpeed = 1.5f;
    private float _own, _still = Patience, _alive = 1;

    /// <summary>0 = to the camera, up to 180 either way.</summary>
    public float Yaw { get; private set; } = Middle;

    /// <summary>His front follows the hand: to the right on the screen is a smaller angle, as he faces the player.</summary>
    public void Drag(float screens) => By(-screens * PerScreen);

    public void Stick(float x, float dt)
    {
        var push = Math.Abs(x) <= DeadZone ? 0 : (Math.Abs(x) - DeadZone) / (1 - DeadZone) * Math.Sign(x);
        if (push != 0)
            By(-push * PerSecond * Math.Min(dt, 0.1f));
    }

    /// <summary>The player has hold of him, even without moving.</summary>
    public void Hold() => _still = 0;

    public void By(float degrees)
    {
        if (!float.IsFinite(degrees))
            return;
        _own = Wrap(_own + degrees);
        Hold();
    }

    public void Reset() => (_own, _still, _alive) = (0, Patience, 1);

    public void Update(float now, float dt)
    {
        _still += dt;
        var free = _still >= Patience;
        _alive = Math.Clamp(_alive + (free ? 1 : -1) * CalmSpeed * dt, 0, 1);
        if (free)
            _own = Math.Abs(_own) < 0.05f ? 0 : _own * MathF.Exp(-BackSpeed * dt);
        Yaw = Wrap(Middle + _own + MathF.Sin(now * 0.45f) * Sway * _alive);
    }

    /// <summary>How far the head turns against the body to go on looking at the player. Nobody looks over his own back.</summary>
    public static float Head(float yaw) => -Math.Clamp(yaw * 0.45f, -35, 35) * Math.Clamp((130 - Math.Abs(yaw)) / 60, 0, 1);

    private static float Wrap(float a) => a - 360 * MathF.Floor((a + 180) / 360);
}
