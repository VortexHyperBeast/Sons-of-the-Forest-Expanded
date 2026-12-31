using System.Numerics;

namespace ExpandedCore;

/// <summary>What the pilot does: each from -1 to 1.</summary>
/// <param name="Power">Moves the power lever, which then stays where it is.</param>
/// <param name="Nose">1 pulls the nose up.</param>
/// <param name="Turn">1 is right.</param>
public readonly record struct GyroInput(float Power, float Nose, float Turn);

/// <summary>What the flight needs to know of the world.</summary>
public interface IGyroWorld
{
    /// <summary>The highest thing under the wheels, water included. Looks from a little above <paramref name="wheels"/>.</summary>
    GyroFloor Floor(Vector3 wheels);

    /// <summary>Moves the body as a ball. False if nothing is in the way.</summary>
    /// <param name="share">How much of the way is free, 0 to 1.</param>
    bool Blocked(Vector3 center, float radius, Vector3 way, out float share, out Vector3 normal);
}

public readonly record struct GyroFloor(float Height, Vector3 Normal, bool Water);

/// <summary>Where the gyrocopter is and how it stands. Position is the point between its wheels, angles are in degrees.</summary>
public readonly record struct GyroPose(Vector3 Position, float Yaw, float Nose, float Bank, float Power, float Rotor);

/// <summary>
/// The flight of the gyrocopter. The rotor has no engine: only the air that flows through it from below turns it and carries.
/// So it needs a run-up, cannot stand in the air, and without power it sinks slowly instead of falling.
/// </summary>
public sealed class GyroFlight
{
    public const float FullHealth = 100f;
    public const float BodyRadius = 1.2f;
    private const float BodyHeight = 1.45f;
    private const float Gravity = 9.81f;
    private const float LongestStep = 1f / 60f;

    // Level flight at about 24 m/s with 57 % power, 33 m/s at most, and a sink of about 4 m/s straight down without power.
    private const float FullThrust = 10f;
    private const float Drag = 0.0085f;
    private const float RotorTilt = 5f;
    private const float LiftOfSpeed = 0.16f;
    private const float LiftOfSink = 0.4f;
    private const float SideDrag = 0.9f;

    private const float MostNoseUp = 20f, MostNoseDown = 16f, MostBank = 38f;
    private const float FastestTurn = 65f, FastestSteer = 55f;
    private const float LeverSpeed = 0.6f;
    private const float LevelPower = 0.57f;
    private const float NosePerPower = 14f;

    /// <summary>It flies over every hill, but not over the whole island at once.</summary>
    public const float Ceiling = 250f;
    private const float CeilingFade = 40f;

    /// <summary>The island ends about here, measured from its middle.</summary>
    public const float Edge = 1950f;

    public const float SoftLanding = 5.5f;
    private const float SoftHit = 4f;
    private const float DamagePerSpeed = 9f;
    private const float HurtsRiders = 9f;
    private const float RiderDamagePerSpeed = 6f;

    /// <summary>Flatter than this it is ground, or something low that the wheels roll over. Steeper than the second it is a wall.</summary>
    private const float RollsOver = 0.85f, IsWall = 0.6f;

    private readonly IGyroWorld _world;
    private Vector3 _slope = Vector3.UnitY;
    private float _time;

    public GyroFlight(IGyroWorld world) => _world = world;

    public Vector3 Position { get; set; }
    public Vector3 Velocity { get; set; }
    public float Yaw { get; set; }
    public float Nose { get; set; }
    public float Bank { get; set; }

    /// <summary>The power lever, 0 to 1.</summary>
    public float Power { get; set; }

    /// <summary>How fast the rotor turns, 0 to 1.</summary>
    public float Rotor { get; set; }

    public float Health { get; set; } = FullHealth;
    public bool OnGround { get; private set; }
    public bool OnWater { get; private set; }
    public float Height { get; private set; }

    /// <summary>0 without wind.</summary>
    public float Wind { get; set; } = 1f;

    /// <summary>Damage that riders take from the hardest hit since the last look.</summary>
    public float RiderDamage { get; private set; }

    public float Speed => Velocity.Length();
    public bool Resting => OnGround && Power <= 0f && Velocity.LengthSquared() < 0.01f;
    public GyroPose Pose => new(Position, Yaw, Nose, Bank, Power, Rotor);

    /// <summary>The hardest hit that did damage, in m/s, and whether it was the ground. For tests.</summary>
    public float HardestHit { get; private set; }
    public bool HitFloor { get; private set; }
    public float LastHit { get; private set; }

    public float TakeRiderDamage()
    {
        var damage = RiderDamage;
        RiderDamage = 0f;
        return damage;
    }

    public void Take(GyroPose pose, Vector3 velocity)
    {
        (Position, Yaw, Nose, Bank, Power, Rotor) = (pose.Position, pose.Yaw, pose.Nose, pose.Bank, pose.Power, pose.Rotor);
        Velocity = velocity;
    }

    public void Update(GyroInput input, float seconds)
    {
        // After a long frame it rather loses time than flies through a wall.
        for (var left = Math.Min(seconds, 0.25f); left > 0.0001f; left -= LongestStep)
            Step(input, Math.Min(left, LongestStep));
    }

    public static (Vector3 Forward, Vector3 Up, Vector3 Right) Axes(float yaw, float nose, float bank)
    {
        var (sinYaw, cosYaw) = MathF.SinCos(Radians(yaw));
        var (sinNose, cosNose) = MathF.SinCos(Radians(nose));
        var (sinBank, cosBank) = MathF.SinCos(Radians(bank));
        var ahead = new Vector3(sinYaw, 0f, cosYaw);
        var right = new Vector3(cosYaw, 0f, -sinYaw);
        var up = Vector3.UnitY * cosNose - ahead * sinNose;
        return (ahead * cosNose + Vector3.UnitY * sinNose, up * cosBank + right * sinBank, right * cosBank - up * sinBank);
    }

    private void Step(GyroInput input, float dt)
    {
        _time += dt;
        var works = Health > 0f;
        Power = works ? Math.Clamp(Power + Limit(input.Power) * LeverSpeed * dt, 0f, 1f) : 0f;

        Turn(input, dt);
        Velocity += Forces(dt) * dt;
        if (OnGround)
            Roll(dt);
        Move(dt);
        TouchFloor();
    }

    private void Turn(GyroInput input, float dt)
    {
        var ahead = Flat(Axes(Yaw, 0f, 0f).Forward);
        var speed = Vector3.Dot(Velocity, ahead);
        var turn = Limit(input.Turn);
        var nose = Limit(input.Nose);
        if (OnGround)
        {
            // The rudder and the front wheel need some speed to do anything.
            Yaw += turn * FastestSteer * Math.Clamp(speed / 5f, -1f, 1f) * dt;
            var floor = _world.Floor(Position);
            var (slopeNose, slopeBank) = Slope(floor.Normal);
            var lift = Math.Clamp((speed - 6f) / 8f, 0f, 1f);
            Nose = Toward(Nose, slopeNose + Math.Max(0f, nose) * 12f * lift, 4f, dt);
            Bank = Toward(Bank, slopeBank, 6f, dt);
        }
        else
        {
            Bank = Toward(Bank, turn * MostBank, 2.2f, dt);
            // More power lifts the nose a little: then the lever alone is enough to climb and to sink.
            var trim = Math.Clamp((Power - LevelPower) * NosePerPower, -6f, 6f);
            Nose = Toward(Nose, trim + nose * (nose > 0f ? MostNoseUp : MostNoseDown), 2f, dt);
            var wanted = Gravity * MathF.Tan(Radians(Bank)) / Math.Max(speed, 8f) * 180f / MathF.PI;
            Yaw += Math.Clamp(wanted, -FastestTurn, FastestTurn) * dt;
        }

        Yaw = Wrap(Yaw);
    }

    private Vector3 Forces(float dt)
    {
        var (forward, up, right) = Axes(Yaw, Nose, Bank);
        var air = Velocity - Gust();
        // It rolls along the slope: downhill it would never get off the ground otherwise.
        if (OnGround)
            air.Y += Rise();
        var speed = air.Length();
        var tilt = Radians(RotorTilt);
        var disc = up * MathF.Cos(tilt) - forward * MathF.Sin(tilt);
        // Air that comes through the rotor from below.
        var through = -Vector3.Dot(air, disc);

        // The engine gives the rotor a first spin on the ground, the air does the rest.
        var spin = Math.Clamp(Math.Abs(through) / 1.6f + (OnGround ? Power * 0.6f : 0.35f), 0f, 1f);
        Rotor += (spin - Rotor) * (spin > Rotor ? 0.9f : 0.35f) * dt;

        var force = -Vector3.UnitY * Gravity;
        if (through > 0f)
        {
            var lift = through * (LiftOfSpeed * speed + LiftOfSink * through) * Rotor * Rotor;
            // In a turn it holds its height without the pilot pulling.
            lift = Math.Min(lift, 3f * Gravity) / Math.Max(MathF.Cos(Radians(Bank)), 0.7f);
            force += disc * lift * Room();
        }

        force += forward * FullThrust * Power;
        force -= air * speed * Drag;
        force -= right * Vector3.Dot(air, right) * SideDrag;
        return force + BackToIsland();
    }

    /// <summary>How fast the ground takes it up or down while it rolls.</summary>
    private float Rise() => -(Velocity.X * _slope.X + Velocity.Z * _slope.Z) / Math.Max(_slope.Y, 0.3f);

    /// <summary>1 below the ceiling, then less and less.</summary>
    private float Room() => Math.Clamp(1f - (Height - Ceiling + CeilingFade) / CeilingFade, 0f, 1f);

    private Vector3 Gust()
    {
        if (Wind <= 0f || OnGround)
            return Vector3.Zero;
        var high = Math.Clamp(Height / 30f, 0f, 1f) * Wind;
        return new Vector3(MathF.Sin(_time * 0.7f) + MathF.Sin(_time * 1.9f + 1f) * 0.5f, MathF.Sin(_time * 1.3f + 2f) * 0.35f, MathF.Sin(_time * 0.5f + 4f)) * high;
    }

    private Vector3 BackToIsland()
    {
        var flat = Flat(Position);
        var over = flat.Length() - Edge;
        return over <= 0f ? Vector3.Zero : -Vector3.Normalize(flat) * Math.Min(over * 0.08f, 16f);
    }

    /// <summary>Wheels, or floats on water.</summary>
    private void Roll(float dt)
    {
        var (forward, _, right) = Axes(Yaw, 0f, 0f);
        var along = Vector3.Dot(Velocity, forward);
        var aside = Vector3.Dot(Velocity, right);
        var brake = OnWater ? 0.35f + Math.Abs(along) * 0.05f : Power <= 0f ? 3.5f : 0.4f;
        along = Closer(along, brake * dt);
        aside *= MathF.Exp(-(OnWater ? 2.5f : 8f) * dt);
        Velocity = forward * along + right * aside + Vector3.UnitY * Velocity.Y;
    }

    private void Move(float dt)
    {
        var way = Velocity * dt;
        // Twice, to slide along what is in the way instead of sticking to it.
        for (var i = 0; i < 2 && way.LengthSquared() > 1e-8f; i++)
        {
            if (!_world.Blocked(Position + Vector3.UnitY * BodyHeight, BodyRadius, way, out var share, out var normal))
            {
                Position += way;
                return;
            }

            Position += way * Math.Clamp(share, 0f, 1f);
            var into = -Vector3.Dot(Velocity, normal);
            if (normal.Y > IsWall)
            {
                MeetGround(normal);
            }
            else if (into > 0f)
            {
                Hit(into, SoftHit, floor: false);
                Velocity += normal * into * 1.15f;
            }

            way *= 1f - Math.Clamp(share, 0f, 1f);
            way -= normal * Math.Min(0f, Vector3.Dot(way, normal));
        }
    }

    /// <summary>
    /// The body touches ground that rises, or something that lies on it, before the wheels do. The wheels climb what is low or not steep; the rest
    /// costs speed and hurts. Without this a log of 40 cm cost a third of the condition at 15 m/s.
    /// </summary>
    private void MeetGround(Vector3 normal)
    {
        var steep = Math.Clamp((RollsOver - normal.Y) / (RollsOver - IsWall), 0f, 1f);
        var hit = Impact(normal);
        if (hit > 0f)
            Hit(OnGround ? hit * steep : hit, SoftLanding, floor: true);
        var ahead = -(Velocity.X * normal.X + Velocity.Z * normal.Z);
        if (ahead > 0f)
            Velocity += Flat(normal) * ahead * steep;
        if (Velocity.Y < 0f)
            Velocity = Velocity with { Y = 0f };
    }

    /// <summary>How hard it comes down on ground. What it flies forward into a gentle slope counts only in part: the wheels roll on.</summary>
    private float Impact(Vector3 normal) =>
        -Velocity.Y * normal.Y - (Velocity.X * normal.X + Velocity.Z * normal.Z) * Math.Clamp((1f - normal.Y) / (1f - RollsOver), 0.3f, 1f);

    private void TouchFloor()
    {
        var floor = _world.Floor(Position);
        Height = Position.Y - floor.Height;
        // A little tolerance, otherwise it hops at every bump.
        var touches = Height <= 0f || (OnGround && Height < 0.25f && Velocity.Y <= 0.6f);
        if (!touches)
        {
            // Uphill it takes along how fast it rose, or it would touch down again at once.
            if (OnGround && Velocity.Y > 0.6f)
                Velocity += Vector3.UnitY * Math.Max(0f, Rise());
            OnGround = OnWater = false;
            return;
        }

        var down = -Vector3.Dot(Velocity, floor.Normal);
        if (!OnGround && down > 0f)
        {
            Hit(Impact(floor.Normal), floor.Water ? SoftLanding + 1.5f : SoftLanding, floor: true);
            // Too steep to stand on.
            if (floor.Normal.Y < 0.6f)
                Velocity += floor.Normal * down * 1.2f;
        }

        OnGround = true;
        _slope = floor.Normal;
        OnWater = floor.Water;
        Height = 0f;
        Position = Position with { Y = floor.Height };
        if (Velocity.Y < 0f)
            Velocity = Velocity with { Y = 0f };
    }

    private void Hit(float speed, float soft, bool floor)
    {
        if (speed <= soft)
            return;
        LastHit = speed;
        if (speed > HardestHit)
            (HardestHit, HitFloor) = (speed, floor);
        Health = Math.Max(0f, Health - (speed - soft) * DamagePerSpeed);
        RiderDamage = Math.Max(RiderDamage, CrashDamage(speed));
    }

    /// <summary>What a sudden change of speed does to a rider.</summary>
    public static float CrashDamage(float speed) => Math.Max(0f, (speed - HurtsRiders) * RiderDamagePerSpeed);

    /// <summary>How a slope tilts it, seen in the direction it stands.</summary>
    private (float Nose, float Bank) Slope(Vector3 normal)
    {
        var (forward, _, right) = Axes(Yaw, 0f, 0f);
        var y = Math.Max(normal.Y, 0.3f);
        return (-Degrees(MathF.Atan2(Vector3.Dot(normal, forward), y)), Degrees(MathF.Atan2(Vector3.Dot(normal, right), y)));
    }

    private static float Limit(float value) => float.IsFinite(value) ? Math.Clamp(value, -1f, 1f) : 0f;
    private static float Toward(float from, float to, float perSecond, float dt) => from + (to - from) * (1f - MathF.Exp(-perSecond * dt));
    private static float Closer(float value, float by) => Math.Abs(value) <= by ? 0f : value - Math.Sign(value) * by;
    private static Vector3 Flat(Vector3 v) => v with { Y = 0f };
    private static float Radians(float degrees) => degrees * MathF.PI / 180f;
    private static float Degrees(float radians) => radians * 180f / MathF.PI;

    public static float Wrap(float degrees)
    {
        degrees %= 360f;
        return degrees > 180f ? degrees - 360f : degrees < -180f ? degrees + 360f : degrees;
    }
}
