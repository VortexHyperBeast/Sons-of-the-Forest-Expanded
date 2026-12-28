using System.Numerics;

namespace ExpandedCore;

/// <summary>What a bear does with its whole body, besides walking.</summary>
public enum BearPosture
{
    Up,
    Eats,
    Lies,
    Dead,
}

/// <summary>What the game knows of a bear in one frame. All lengths in units of the model, places in the world.</summary>
public struct BearFrame
{
    public Vector3 Place;
    public float Yaw; // Radians, 0 = +z.
    public BearAct Act;
    public float ActSeconds;
    public int Side; // -1 or 1: which paw, and to which side it falls.
    public BearPosture Posture;
    public Vector3? LooksAt;
}

/// <summary>
/// How a bear moves, worked out in every frame instead of played from a film: every foot is put down and stays where it is until it is
/// lifted, so nothing slides, whatever the speed, the turn or the slope. The times and the order of the feet are those measured on
/// grizzlies (Shine et al. 2015: a walk up to 2 m/s, a running walk up to 3, then a canter; they do not trot). Only numbers, no game types.
/// </summary>
public sealed class BearMotion
{
    public const int Hips = 0, Loin = 1, Back = 2, Chest = 3, Neck = 4, Nape = 5, Head = 6, Jaw = 7;
    public const int Fore = 8; // Then for each side: shoulder blade, upper arm, lower arm, paw.
    public const int Hind = 16; // Then for each side: thigh, shin, foot.
    public const int Count = 22;

    public static readonly string[] Names =
    {
        "hips", "loin", "back", "chest", "neck", "nape", "head", "jaw",
        "L_blade", "L_arm", "L_forearm", "L_paw", "R_blade", "R_arm", "R_forearm", "R_paw",
        "L_thigh", "L_shin", "L_foot", "R_thigh", "R_shin", "R_foot",
    };

    private const float Tau = MathF.PI * 2f;
    private const float Grown = 0.72f; // Units of the model to metres.
    private const float MostStep = 1.12f;

    private sealed class Foot
    {
        public bool IsFore;
        public int Side; // 0 left, 1 right.
        public int Bone; // The first of the leg below the body.
        public Vector3 Home; // Of the toes, seen from the middle of the body.
        public Vector3 At; // Of the toes, in the world.
        public Vector3 From;
        public float Swing = -1f; // 0 to 1 while in the air.
        public float Lasts;
        public float Pitch;
        public float High;
        public bool Waits; // Has had its turn in this stride.
    }

    private readonly Vector3[] _rest;
    private readonly Foot[] _feet = new Foot[4]; // Left hind, left fore, right hind, right fore.
    private readonly Func<float, float, float> _ground;
    private bool _begun;
    private Vector3 _place, _velocity, _smoothVelocity;
    private float _yaw, _turn, _speed, _phase, _gallop, _time, _moves, _still;
    private float _rear, _eat, _lie, _dead, _roar, _growl, _swipe, _flinch;
    private float _deadFor;
    private float _hindGround, _foreGround;
    private Vector2 _look;
    private float _deadSide = 1f;

    /// <summary>In the world, units of the model. A bone at rest is not turned at all.</summary>
    public readonly Vector3[] Places = new Vector3[Count];
    public readonly Quaternion[] Turns = new Quaternion[Count];

    public float Speed => _speed;
    public int InTheAir => _feet.Count(f => f.Swing >= 0f);
    public IEnumerable<(Vector3 Toes, bool Down)> Feet => _feet.Select(f => (f.At, f.Swing < 0f));

    /// <param name="rest">Where the joints of the standing bear are: y up, z ahead, 0 on the ground.</param>
    /// <param name="toes">Left fore, right fore, left hind, right hind: the ball of the foot on the ground.</param>
    /// <param name="ground">Height of the ground at x, z.</param>
    public BearMotion(Vector3[] rest, Vector3[] toes, Func<float, float, float> ground)
    {
        if (rest.Length != Count || toes.Length != 4)
            throw new ArgumentException("not this kind of bear");
        (_rest, _ground) = (rest, ground);
        for (var side = 0; side < 2; side++)
        {
            _feet[side * 2] = new Foot { Side = side, Bone = Hind + side * 3, Home = toes[2 + side] };
            _feet[side * 2 + 1] = new Foot { IsFore = true, Side = side, Bone = Fore + side * 4 + 1, Home = toes[side] };
        }
    }

    // ---- gaits, metres and seconds ----

    /// <summary>Part of a stride in which a foot stands.</summary>
    public static float Stands(float speed) => speed < 2f ? Math.Clamp(0.76f - 0.12f * speed, 0.52f, 0.72f) : Math.Max(0.26f, 0.63f - 0.07f * speed - 0.02f * Math.Max(0f, speed - 3f));

    public static float StrideSeconds(float speed)
    {
        // The measured bears were 170 kg, ours is heavier and a little slower.
        var measured = speed < 2f ? 1.7f - 0.45f * speed : speed < 3f ? 1.1f - 0.15f * speed : 1f - 0.13f * speed;
        var seconds = 1.08f * Math.Clamp(measured, 0.42f, 1.5f);
        return Math.Min(seconds, MostStep * Grown / Math.Max(0.01f, speed * Stands(speed)));
    }

    /// <summary>When each foot comes down, in parts of a stride: left hind, left fore, right hind, right fore.</summary>
    private float Lands(int foot)
    {
        var walk = foot switch { 0 => 0f, 1 => 0.2f, 2 => 0.5f, _ => 0.7f };
        var gallop = foot switch { 0 => 0f, 1 => 0.44f, 2 => 0.13f, _ => 0.6f };
        return walk + (gallop - walk) * _gallop;
    }

    // ---- every frame ----

    /// <summary>Nobody saw it for a while: it simply stands where it is now.</summary>
    public void Restart() => _begun = false;

    public void Step(in BearFrame frame, float passed)
    {
        passed = Math.Clamp(passed, 0.0001f, 0.1f);
        _time += passed;
        if (!_begun || Vector3.Distance(frame.Place, _place) > 6f)
            Begin(frame);
        Follow(frame, passed);
        Mind(frame, passed);
        if (_dead < 0.5f)
            Walk(passed);
        Body(frame);
    }

    private void Begin(in BearFrame frame)
    {
        _begun = true;
        (_place, _yaw) = (frame.Place, frame.Yaw);
        _velocity = _smoothVelocity = Vector3.Zero;
        _turn = _speed = _moves = _gallop = 0f;
        _hindGround = _foreGround = _place.Y;
        foreach (var foot in _feet)
        {
            foot.At = Ground(_place + Rotate(foot.Home));
            (foot.Swing, foot.Pitch, foot.High) = (-1f, 0f, 0f);
        }

        if (frame.Posture == BearPosture.Dead)
            (_dead, _deadFor) = (1f, 10f);
        _lie = frame.Posture == BearPosture.Lies ? 1f : 0f;
    }

    /// <summary>The place comes in small jumps, above all over the network: go along with it like a heavy body.</summary>
    private void Follow(in BearFrame frame, float passed)
    {
        var before = _place;
        Spring(ref _place.X, ref _velocity.X, frame.Place.X, 0.09f, passed);
        Spring(ref _place.Y, ref _velocity.Y, frame.Place.Y, 0.14f, passed);
        Spring(ref _place.Z, ref _velocity.Z, frame.Place.Z, 0.09f, passed);
        var way = Angle(frame.Yaw - _yaw);
        var yaw = 0f;
        Spring(ref yaw, ref _turn, way, 0.13f, passed);
        _yaw = Angle(_yaw + yaw);
        var velocity = (_place - before) / passed;
        velocity.Y = 0f;
        _smoothVelocity += (velocity - _smoothVelocity) * Part(0.12f, passed);
        _speed = _smoothVelocity.Length();
        var metres = _speed * Grown;
        _moves = Near(_moves, metres > 0.12f || Math.Abs(_turn) > 0.35f ? 1f : 0f, 0.18f, passed);
        _still = metres > 0.12f ? 0f : _still + passed;
        _gallop = Near(_gallop, Smooth((metres - 3f) / 1.4f), 0.3f, passed);
    }

    private void Mind(in BearFrame frame, float passed)
    {
        var up = BearRules.Rises(frame.Act, frame.ActSeconds);
        var alive = frame.Posture != BearPosture.Dead;
        _rear = Near(_rear, alive && frame.Act == BearAct.Roars ? up : 0f, 0.13f, passed);
        _roar = Near(_roar, alive && frame.Act == BearAct.Roars ? Smooth((frame.ActSeconds - 0.35f) / 0.3f) * Smooth((BearRules.RoarSeconds - 0.4f - frame.ActSeconds) / 0.4f) : 0f, 0.07f, passed);
        _swipe = alive && frame.Act == BearAct.Swipes ? Smooth(frame.ActSeconds / 0.12f) * Smooth((BearRules.SwipeSeconds - frame.ActSeconds) / 0.22f) : Near(_swipe, 0f, 0.08f, passed);
        _growl = Near(_growl, alive && frame.Act == BearAct.Growls && frame.ActSeconds < 1.8f ? 1f : 0f, 0.18f, passed);
        _flinch = alive && frame.Act == BearAct.Flinches ? Smooth(frame.ActSeconds / 0.09f) * Smooth((0.55f - frame.ActSeconds) / 0.4f) : Near(_flinch, 0f, 0.1f, passed);
        _eat = Near(_eat, frame.Posture == BearPosture.Eats && _speed * Grown < 0.6f ? 1f : 0f, 0.45f, passed);
        _lie = Near(_lie, frame.Posture == BearPosture.Lies ? 1f : 0f, 0.55f, passed);
        if (alive)
            (_dead, _deadFor) = (0f, 0f);
        else
        {
            if (_deadFor <= 0f)
                _deadSide = frame.Side < 0 ? -1f : 1f;
            _deadFor += passed;
            _dead = 1f;
        }

        // Where it looks: at somebody, otherwise around when it stands.
        var goal = new Vector2(Wander(0.21f) * 0.45f, Wander(0.17f, 5f) * 0.12f) * (1f - 0.7f * _moves);
        if (alive && frame.LooksAt is { } at)
        {
            var toIt = Vector3.Transform(at - _place - new Vector3(0f, _rest[Head].Y, 0f), Quaternion.CreateFromAxisAngle(Vector3.UnitY, -_yaw));
            goal = new Vector2(Math.Clamp(MathF.Atan2(toIt.X, toIt.Z), -1.1f, 1.1f), Math.Clamp(-MathF.Atan2(toIt.Y, new Vector2(toIt.X, toIt.Z).Length()), -0.5f, 0.5f));
        }

        _look += (goal - _look) * Part(0.22f, passed);
    }

    // ---- feet ----

    private void Walk(float passed)
    {
        var metres = _speed * Grown;
        // Turning on the spot takes steps too.
        var pace = Math.Max(metres, Math.Min(1.2f, Math.Abs(_turn) * 0.45f));
        var (stands, seconds) = (Stands(pace), StrideSeconds(pace));
        var busy = _rear > 0.15f || _lie > 0.3f;
        if (_moves > 0.3f && !busy)
            _phase = (_phase + passed / seconds) % 1f;
        for (var i = 0; i < 4; i++)
        {
            var foot = _feet[i];
            var at = (_phase - Lands(i) + 2f) % 1f;
            if (foot.Swing < 0f)
            {
                if (at < stands)
                    foot.Waits = false;
                var home = Ground(_place + Rotate(foot.Home));
                var away = new Vector2(foot.At.X - home.X, foot.At.Z - home.Z).Length();
                var starts = _moves > 0.3f && !busy && at >= stands && !foot.Waits && at < 0.97f;
                // Standing: one foot after the other goes where it is comfortable.
                var settles = _moves <= 0.3f && _swipe < 0.1f && away > (busy ? 0.3f : 0.13f) && _still > 0.12f && InTheAir == 0;
                if (starts || settles || away > MostStep * 0.75f)
                {
                    (foot.Swing, foot.From, foot.Waits) = (0f, foot.At, true);
                    foot.Lasts = settles ? 0.42f : Math.Clamp((1f - stands) * seconds * (starts ? Math.Clamp((1f - at) / (1f - stands), 0.45f, 1f) : 1f), 0.16f, 0.6f);
                }
            }

            if (foot.Swing >= 0f)
                Swing(foot, stands * seconds, passed);
            else
            {
                // The heel goes up while the body passes over the toes.
                var late = _moves * Smooth((at / stands - 0.62f) / 0.38f) * (at < stands ? 1f : 0f);
                foot.Pitch = Near(foot.Pitch, late * (foot.IsFore ? 0.5f : 0.75f), 0.05f, passed);
                foot.High = 0f;
            }
        }

        // The ground under the front and under the back, for slopes.
        _hindGround = Near(_hindGround, (Under(_feet[0]) + Under(_feet[2])) / 2f, 0.16f, passed);
        _foreGround = Near(_foreGround, (Under(_feet[1]) + Under(_feet[3])) / 2f, 0.16f, passed);
    }

    private static float Under(Foot foot) => foot.At.Y - foot.High;

    private void Swing(Foot foot, float standSeconds, float passed)
    {
        foot.Swing += passed / foot.Lasts;
        var t = Math.Min(1f, foot.Swing);
        var left = (1f - t) * foot.Lasts;
        // Where the body will be when the foot comes down, and half a step ahead of it.
        var ahead = _smoothVelocity * (left + standSeconds * 0.5f * _moves);
        var yaw = _yaw + _turn * (left + standSeconds * 0.4f * _moves);
        var home = foot.Home;
        // The faster, the closer to the middle line.
        home.X *= 1f - 0.28f * Smooth(_speed * Grown / 5f);
        var goal = Ground(_place + Vector3.Transform(home, Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw)) + Limit(ahead, MostStep * 0.62f + _speed * left));
        var along = Ease(t);
        var ground = foot.From.Y + (goal.Y - foot.From.Y) * along;
        var high = Math.Clamp(0.1f + 0.035f * _speed * Grown, 0.1f, foot.IsFore ? 0.34f : 0.27f);
        foot.High = high * MathF.Pow(MathF.Sin(MathF.PI * MathF.Pow(t, 0.82f)), 1.25f);
        foot.At = Vector3.Lerp(foot.From, goal, along) with { Y = ground + foot.High };
        // A front paw swings a little to the inside and hangs, then reaches out. The hind foot follows flatter.
        if (foot.IsFore)
            foot.At += Rotate(new Vector3((foot.Side == 0 ? 1f : -1f) * 0.05f * MathF.Sin(MathF.PI * t), 0f, 0f));
        foot.Pitch = (foot.IsFore ? 1.15f : 0.8f) * MathF.Pow(1f - t, 0.8f) * Smooth((t + 0.25f) / 0.45f) - 0.28f * Smooth((t - 0.55f) / 0.3f) * Smooth((1f - t) / 0.12f);
        if (t < 1f)
            return;
        (foot.Swing, foot.High, foot.At) = (-1f, 0f, goal);
    }

    private Vector3 Ground(Vector3 at) => at with { Y = _ground(at.X, at.Z) };

    // ---- the body ----

    private void Body(in BearFrame frame)
    {
        var metres = _speed * Grown;
        var walk = _moves * (1f - _gallop) * Math.Min(1f, 0.35f + metres * 0.45f);
        var run = _moves * _gallop;
        var breath = MathF.Sin(_time * Tau / (metres > 3f ? 0.9f : 3.4f)) * (1f - 0.6f * _moves);
        var stride = _phase * Tau;
        var middle = Stands(metres) * 0.5f * Tau;
        // Hips and shoulders lean over the foot that stands, and sink between two steps.
        float Lean(int foot) => MathF.Cos(stride - Lands(foot) * Tau - middle);
        var (hipSway, chestSway) = (Lean(0), Lean(1));
        var hipBob = MathF.Cos(2f * (stride - Lands(0) * Tau - middle));
        var chestBob = MathF.Cos(2f * (stride - Lands(1) * Tau - middle));
        var shift = Wander(0.09f, 9f) * (1f - _moves) * (1f - _lie);

        // Gallop: the back bends when the hind feet come forward, and stretches when they push.
        var bound = MathF.Cos(stride - 0.02f * Tau);
        var pitchRun = 0.1f * MathF.Sin(stride - 0.12f * Tau) * run;
        var bend = 0.24f * bound * run;

        var between = _rest[Chest].Z - _rest[Hips].Z;
        var slope = MathF.Atan2(_foreGround - _hindGround, 1.35f) * (1f - _rear);
        var (roarSway, roarUp) = (_rear * 0.05f * MathF.Sin(_time * 2.3f), _rear);
        var strike = frame.ActSeconds;
        var paw = frame.Act == BearAct.Swipes ? BearRules.Paw(strike) : 0f;
        var side = frame.Side < 0 ? -1f : 1f;
        var lifts = _swipe * 0.42f;

        // Dying: the legs give way, it falls on its side and comes to rest.
        var (sinks, falls) = (0f, 0f);
        if (_dead > 0f)
        {
            sinks = Smooth(_deadFor / 0.45f);
            var t = Math.Clamp((_deadFor - 0.22f) / 0.75f, 0f, 1f);
            falls = t * t * (1f + 0.55f * (1f - t));
            if (t >= 1f)
                falls += 0.05f * MathF.Exp(-(_deadFor - 0.97f) * 6f) * MathF.Sin((_deadFor - 0.97f) * 17f);
        }

        var hipYaw = -0.07f * hipSway * walk;
        var chestYaw = 0.055f * chestSway * walk - side * 0.5f * paw * _swipe;
        var curve = Math.Clamp(_turn * 0.22f, -0.38f, 0.38f) * (1f - _lie);
        var hips = Euler(-slope - 0.92f * roarUp - 0.16f * lifts + pitchRun + bend * 0.45f - 0.03f * _flinch + 0.03f * breath * 0.3f,
            hipYaw - curve * 0.45f + roarSway, 0.055f * hipSway * walk + 0.02f * shift - Math.Clamp(_turn * metres * 0.03f, -0.12f, 0.12f));
        var roll = falls * 1.5f * _deadSide;
        var fallen = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -roll);
        hips = fallen * hips;

        var low = _lie * 0.72f + sinks * 0.52f + _flinch * 0.05f + _growl * 0.03f;
        var hipAt = new Vector3(
            (-0.035f * hipSway * walk) + 0.03f * shift + roarSway * 0.5f,
            _rest[Hips].Y - low + (0.016f * hipBob * walk) + 0.075f * MathF.Sin(stride - 0.3f * Tau) * run + 0.006f * breath - 0.02f * walk - 0.03f * run,
            _rest[Hips].Z - 0.06f * _flinch + 0.02f * roarUp - 0.05f * _swipe * (paw > 0f ? paw : 0f) + 0.14f * _swipe * Math.Max(0f, -paw));
        hipAt.X -= side * 0.04f * _swipe;
        if (falls > 0f)
        {
            // On its side the body lies on its ribs.
            var lying = new Vector3(_deadSide * 0.55f, 0.36f, _rest[Hips].Z);
            hipAt = Vector3.Lerp(hipAt, lying, Math.Min(1f, falls));
        }

        Set(Hips, World(hipAt, _hindGround), hips);
        var part = Euler(0.13f * _eat - 0.2f * roarUp - 0.1f * lifts - bend * 0.55f - _flinch * 0.05f, (chestYaw - hipYaw) / 3f + curve * 0.3f, (0.05f * chestSway - 0.055f * hipSway) * walk / 3f);
        Hang(Loin, Hips, part);
        Hang(Back, Loin, part);
        Hang(Chest, Back, part * Euler(-0.012f * breath + 0.012f * chestBob * walk, 0f, 0f));

        Heads(frame, walk, run, chestBob, falls, side, paw);
        for (var i = 0; i < 4; i++)
        {
            if (_feet[i].IsFore)
                ForeLeg(_feet[i], falls, side, paw);
            else
                HindLeg(_feet[i], falls);
        }

        for (var i = 0; i < Count; i++)
        {
            Places[i] = _place + Rotate(Places[i]);
            Turns[i] = Quaternion.CreateFromAxisAngle(Vector3.UnitY, _yaw) * Turns[i];
        }
    }

    /// <summary>From here on everything is seen from the bear: 0 = where it stands.</summary>
    private Vector3 World(Vector3 at, float ground) => at with { Y = at.Y + (ground - _place.Y) };

    private void Set(int bone, Vector3 at, Quaternion turn) => (Places[bone], Turns[bone]) = (at, turn);

    private void Hang(int bone, int on, Quaternion turn)
    {
        Places[bone] = Places[on] + Vector3.Transform(_rest[bone] - _rest[on], Turns[on]);
        Turns[bone] = Turns[on] * turn;
    }

    private void Heads(in BearFrame frame, float walk, float run, float chestBob, float falls, float side, float paw)
    {
        var alive = 1f - Math.Min(1f, falls * 1.2f);
        // The head stays nearly level whatever the body does.
        var ahead = Vector3.Transform(Vector3.UnitZ, Turns[Chest]);
        var tilt = MathF.Asin(Math.Clamp(ahead.Y, -1f, 1f)) * alive;
        var down = 0.17f * walk + 0.1f * run + 0.42f * _growl + 1.15f * _eat + 0.5f * _lie + 0.05f * chestBob * walk + 0.12f * MathF.Sin(_phase * Tau + 0.6f) * run;
        var roars = _roar * (-0.22f + 0.035f * MathF.Sin(_time * 47f) + 0.05f * MathF.Sin(_time * 9f));
        var yaw = _look.X * alive * (1f - 0.8f * _eat) * (1f - 0.5f * _lie) - 0.07f * _roar * MathF.Sin(_time * 5.1f);
        var pitch = _look.Y * alive * (1f - _eat) * (1f - _lie) + tilt * 0.88f;
        var shake = 0.35f * _flinch * MathF.Sin(frame.ActSeconds * 24f) * side;
        var limp = falls * 0.18f;
        yaw += side * 0.3f * paw * _swipe + shake;
        var nibble = _eat * 0.05f * MathF.Sin(_time * 5.5f);
        Hang(Neck, Chest, Euler(pitch * 0.4f + down * 0.62f + roars * 0.4f + limp, yaw * 0.34f, 0f));
        Hang(Nape, Neck, Euler(pitch * 0.32f + down * 0.36f + roars * 0.4f, yaw * 0.33f, 0f));
        Hang(Head, Nape, Euler(pitch * 0.28f - down * 0.42f + roars + nibble + 0.1f * _swipe, yaw * 0.33f, 0.12f * _look.X * alive + 0.05f * _roar * MathF.Sin(_time * 13f)));
        var opens = 0.62f * _roar * (0.9f + 0.1f * MathF.Sin(_time * 31f)) + 0.14f * _growl + 0.3f * _swipe + 0.25f * _flinch + _eat * 0.1f * (1f + MathF.Sin(_time * 8f)) + 0.07f * run * (1f + MathF.Sin(_time * 7f)) + 0.12f * falls;
        Hang(Jaw, Head, Euler(opens, 0f, 0f));
    }

    private void ForeLeg(Foot foot, float falls, float side, float paw)
    {
        var (blade, arm, lower, hand) = (foot.Bone - 1, foot.Bone, foot.Bone + 1, foot.Bone + 2);
        var way = foot.Side == 0 ? -1f : 1f;
        var toes = Seen(foot.At);
        var pitch = foot.Pitch;
        var yaw = 0f;
        var shoulder = Places[Chest] + Vector3.Transform(_rest[arm] - _rest[Chest], Turns[Chest]);

        // Standing on its hind legs the paws hang before the chest.
        var hangs = shoulder + new Vector3(way * -0.02f, -0.5f + 0.03f * MathF.Sin(_time * 2.6f + way), 0.4f);
        Mix(ref toes, ref pitch, hangs, 0.75f, Smooth((_rear - 0.08f) / 0.5f));
        if (_swipe > 0f && way * side > 0f)
        {
            // Out and back, then across and down.
            var hits = Smooth((1f - paw) / 2f);
            var swings = Vector3.Lerp(shoulder + new Vector3(way * 0.42f, 0.02f, 0.38f), shoulder + new Vector3(way * -0.3f, -0.42f, 0.74f), hits);
            swings.Z += 0.24f * MathF.Sin(MathF.PI * hits);
            Mix(ref toes, ref pitch, swings, 0.55f - 0.75f * hits, _swipe);
            yaw = way * (0.5f - 1.1f * hits) * _swipe;
        }

        if (_lie > 0f)
        {
            var folded = Seen(_place + Rotate(new Vector3(foot.Home.X * 1.05f, 0f, foot.Home.Z + 0.34f)));
            folded.Y = _foreGround - _place.Y + 0.02f;
            toes = Vector3.Lerp(toes, folded, _lie);
            pitch *= 1f - _lie;
        }

        if (falls > 0f)
        {
            var limp = Places[Chest] + Vector3.Transform(foot.Home - _rest[Chest] + new Vector3(0f, 0.16f, way * _deadSide > 0f ? 0.18f : 0.3f), Turns[Chest]);
            // The legs are heavy: the lower one lies on the ground, the upper one sinks onto it.
            limp.Y += ((way * _deadSide > 0f ? 0.27f : 0.08f) - limp.Y) * 0.85f;
            toes = Vector3.Lerp(toes, limp, Math.Min(1f, falls * 1.3f));
            pitch = 0.45f * Math.Min(1f, falls);
        }

        // The shoulder blade glides with the leg: half of a bear's long step comes from it.
        Hang(blade, Chest, Quaternion.Identity);
        var goesAhead = Vector3.Transform(toes - Places[Chest], Quaternion.Inverse(Turns[Chest])).Z - (foot.Home.Z - _rest[Chest].Z);
        Turns[blade] = Turns[Chest] * Euler(-Math.Clamp(goesAhead * 0.42f, -0.36f, 0.42f), 0f, 0f);
        Leg(foot, arm, lower, hand, blade, toes, pitch, yaw, new Vector3(way * 0.18f, 0f, -1f));
    }

    private void HindLeg(Foot foot, float falls)
    {
        var way = foot.Side == 0 ? -1f : 1f;
        var toes = Seen(foot.At);
        var pitch = foot.Pitch;
        if (_lie > 0f)
        {
            var folded = Seen(_place + Rotate(new Vector3(foot.Home.X * 1.5f, 0f, foot.Home.Z + 0.22f)));
            folded.Y = _hindGround - _place.Y + 0.02f;
            toes = Vector3.Lerp(toes, folded, _lie);
            pitch *= 1f - _lie;
        }

        if (falls > 0f)
        {
            var limp = Places[Hips] + Vector3.Transform(foot.Home - _rest[Hips] + new Vector3(0f, 0.2f, way * _deadSide > 0f ? -0.1f : 0.1f), Turns[Hips]);
            // The legs are heavy: the lower one lies on the ground, the upper one sinks onto it.
            limp.Y += ((way * _deadSide > 0f ? 0.27f : 0.08f) - limp.Y) * 0.85f;
            toes = Vector3.Lerp(toes, limp, Math.Min(1f, falls * 1.3f));
            pitch = 0.6f * Math.Min(1f, falls);
        }

        Leg(foot, foot.Bone, foot.Bone + 1, foot.Bone + 2, Hips, toes, pitch, 0f, new Vector3(way * 0.22f, 0f, 1f));
    }

    private Vector3 Seen(Vector3 world) => Vector3.Transform(world - _place, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -_yaw));

    private static void Mix(ref Vector3 toes, ref float pitch, Vector3 other, float otherPitch, float much)
    {
        toes = Vector3.Lerp(toes, other, much);
        pitch += (otherPitch - pitch) * much;
    }

    /// <summary>Puts the toes where they belong and bends elbow or knee to the right side.</summary>
    private void Leg(Foot foot, int upper, int lower, int end, int on, Vector3 toes, float pitch, float yaw, Vector3 bends)
    {
        Places[upper] = Places[on] + Vector3.Transform(_rest[upper] - _rest[on], Turns[on]);
        var body = Turns[foot.IsFore ? Chest : Hips];
        // The foot keeps to the ground, and to the body when that lies or stands up.
        var loose = foot.IsFore ? Math.Max(Smooth(_rear * 1.6f) * 0.55f, _swipe * 0.4f) : 0f;
        if (_dead > 0f)
            loose = Math.Clamp((_deadFor - 0.2f) / 0.5f, 0f, 1f);
        var flat = Quaternion.Slerp(Quaternion.Identity, body, loose);
        var slope = foot.High > 0f || loose > 0f ? 0f : MathF.Atan2(_foreGround - _hindGround, 1.35f);
        var turn = flat * Euler(pitch - slope, yaw, 0f);
        var joint = toes + Vector3.Transform(_rest[end] - foot.Home, turn);
        var (one, two) = (Vector3.Distance(_rest[upper], _rest[lower]), Vector3.Distance(_rest[lower], _rest[end]));
        var way = joint - Places[upper];
        var far = Math.Max(0.001f, way.Length());
        var most = (one + two) * 0.992f;
        // Near its full length a leg gives way softly instead of snapping straight.
        var soft = most * 0.93f;
        var used = far <= soft ? far : soft + (most - soft) * (1f - MathF.Exp(-(far - soft) / (most - soft)));
        used = Math.Max(used, Math.Abs(one - two) * 1.05f + 0.02f);
        way /= far;
        joint = Places[upper] + way * used;
        var cos = Math.Clamp((one * one + used * used - two * two) / (2f * one * used), -1f, 1f);
        var aside = Vector3.Transform(bends, body);
        aside -= way * Vector3.Dot(aside, way);
        aside = aside.LengthSquared() < 1e-6f ? Vector3.UnitX : Vector3.Normalize(aside);
        var knee = Places[upper] + (way * cos + aside * MathF.Sqrt(1f - cos * cos)) * one;
        Places[lower] = knee;
        Places[end] = joint;
        Turns[upper] = Between(_rest[lower] - _rest[upper], bends, knee - Places[upper], aside);
        Turns[lower] = Between(_rest[end] - _rest[lower], bends, joint - knee, aside);
        Turns[end] = turn;
    }

    /// <summary>The turn that brings one direction and the side it bends to onto another.</summary>
    private static Quaternion Between(Vector3 from, Vector3 fromSide, Vector3 to, Vector3 toSide) => Frame(to, toSide) * Quaternion.Inverse(Frame(from, fromSide));

    private static Quaternion Frame(Vector3 along, Vector3 side)
    {
        var y = Vector3.Normalize(along);
        var x = Vector3.Normalize(Vector3.Cross(y, side));
        var z = Vector3.Cross(x, y);
        // Rows, as System.Numerics has them.
        return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(new Matrix4x4(x.X, x.Y, x.Z, 0f, y.X, y.Y, y.Z, 0f, z.X, z.Y, z.Z, 0f, 0f, 0f, 0f, 1f)));
    }

    // ---- small things ----

    /// <summary>Around x: nose down. Around y: to the right. Around z: the right side up.</summary>
    private static Quaternion Euler(float pitch, float yaw, float roll) =>
        Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitch) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, roll);

    private Vector3 Rotate(Vector3 v) => Vector3.Transform(v, Quaternion.CreateFromAxisAngle(Vector3.UnitY, _yaw));

    private static Vector3 Limit(Vector3 v, float most) => v.Length() is var l && l > most ? v * (most / l) : v;

    private static float Part(float seconds, float passed) => 1f - MathF.Exp(-passed / seconds);

    private static float Near(float value, float goal, float seconds, float passed) => value + (goal - value) * Part(seconds, passed);

    /// <summary>Follows a goal without jumps in place or speed.</summary>
    private static void Spring(ref float value, ref float speed, float goal, float seconds, float passed)
    {
        var w = 2f / seconds;
        var x = w * passed;
        var fade = 1f / (1f + x + 0.48f * x * x + 0.235f * x * x * x);
        var change = value - goal;
        var temp = (speed + w * change) * passed;
        speed = (speed - w * temp) * fade;
        value = goal + (change + temp) * fade;
    }

    private static float Angle(float a) => a - Tau * MathF.Round(a / Tau);

    private static float Ease(float t) => t * t * (3f - 2f * t);

    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    /// <summary>Slow movement without a rhythm one could see, about -1 to 1.</summary>
    private float Wander(float rate, float from = 0f) => (MathF.Sin(_time * rate * Tau + from) + MathF.Sin(_time * rate * 1.73f * Tau + from * 2f + 1f)) * 0.5f;
}
