using System.IO.Compression;
using System.Numerics;

namespace ExpandedCore;

public enum BearPosture
{
    Up,
    Eats,
    Lies,
    Dead,
}

/// <summary>What the game knows of a bear in one frame. Everything a bear does follows from it, so nothing more goes over the network.</summary>
public struct BearFrame
{
    public Vector3 Place; // On the ground, in metres.
    public float Yaw; // Which way it looks, in radians.
    public BearAct Act;
    public float ActSeconds;
    public int Side; // -1 or 1: which kind of blow, which way it looks round.
    public BearPosture Posture;
    public Vector3? LooksAt;
}

/// <summary>One movement of the bear.</summary>
public sealed class BearClip
{
    public string Name;
    public int Count; // Pictures.
    public float Seconds, Speed, Turns; // Metres and radians a second that belong to it.
    public bool Loops;
    public Vector3[] Hips;
    public Quaternion[] Joints; // Picture after picture.
}

/// <summary>The skeleton and the movements, as tools/bear/import_bear.py writes them. All bears of this skeleton share them.</summary>
public sealed class BearMoves
{
    public string[] Bones;
    public int[] Parents;
    public Vector3[] Rest;
    public Dictionary<string, BearClip> Clips = new();

    public BearClip this[string name] => Clips[name];

    public static BearMoves Read(Stream packed)
    {
        using var reader = BearShape.Unpack(packed, "BMOV", 1);
        var moves = new BearMoves();
        int bones = reader.ReadUInt16(), clips = reader.ReadUInt16();
        (moves.Bones, moves.Parents, moves.Rest) = (new string[bones], new int[bones], new Vector3[bones]);
        for (var i = 0; i < bones; i++)
        {
            moves.Bones[i] = new string(reader.ReadChars(reader.ReadByte()));
            moves.Parents[i] = reader.ReadInt16();
            moves.Rest[i] = Place(reader);
            if (moves.Parents[i] >= i || (i > 0 && moves.Parents[i] < 0))
                throw new InvalidDataException("a bone comes before the one it hangs on");
        }

        for (var c = 0; c < clips; c++)
        {
            var clip = new BearClip { Name = new string(reader.ReadChars(reader.ReadByte())), Count = reader.ReadUInt16(), Seconds = reader.ReadSingle(), Speed = reader.ReadSingle(), Turns = reader.ReadSingle(), Loops = reader.ReadByte() == 1 };
            clip.Hips = new Vector3[clip.Count];
            for (var i = 0; i < clip.Count; i++)
                clip.Hips[i] = Place(reader);
            clip.Joints = new Quaternion[clip.Count * bones];
            for (var i = 0; i < clip.Joints.Length; i++)
                clip.Joints[i] = Quaternion.Normalize(new Quaternion(reader.ReadInt16(), reader.ReadInt16(), reader.ReadInt16(), reader.ReadInt16()));
            moves.Clips[clip.Name] = clip;
        }

        return moves;
    }

    private static Vector3 Place(BinaryReader reader) => new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
}

/// <summary>
/// Chooses and blends the movements of one bear in every frame, from where it is, how fast it goes and what it does. Steps are played as fast
/// as the bear really moves, so the feet do not slide. No game types: tools/bear/Preview shows the same thing without the game.
/// </summary>
public sealed class BearMotion
{
    private const float Tau = MathF.PI * 2f;
    private const float Fade = 0.28f;
    private const float Half = 0.62f; // From the middle to where the feet are, for hills.
    private const float Steepest = 0.7f;

    /// <summary>One movement that is going on, or fades out.</summary>
    private sealed class Track
    {
        public BearClip Clip, Left, Right;
        public string Name;
        public float Time, Rate = 1f, Until, Weight, FadeSeconds;
        public bool Over => !Clip.Loops && Time >= Until;
    }

    private static readonly (string Name, float From)[] Gaits = { ("Slow", 0f), ("Walk", 0.7f), ("Trot", 2.5f), ("Run", 6.3f), ("Sprint", 11f) };

    private readonly BearMoves _moves;
    private readonly Func<float, float, float> _ground;
    private readonly float _scale;
    private readonly int _hips, _neck, _nape, _head, _jaw;
    private readonly List<Track> _tracks = new();
    private readonly Vector3[] _places;
    private readonly Quaternion[] _joints, _turns;
    private readonly Quaternion _open;

    private bool _begun;
    private Vector3 _place;
    private float _yaw, _turning, _lean, _pitch, _roll, _lookYaw, _lookPitch, _mouth, _time, _actSeconds, _restless;
    private int _gait, _idles;
    private BearAct _act;

    /// <param name="ground">How high the ground is at x and z, in metres.</param>
    /// <param name="scale">Metres of the game for one metre of the model.</param>
    public BearMotion(BearMoves moves, Func<float, float, float> ground, float scale)
    {
        (_moves, _ground, _scale) = (moves, ground, scale);
        int Bone(string name) => Array.IndexOf(moves.Bones, name) is var i and >= 0 ? i : throw new InvalidDataException($"no bone {name}");
        (_hips, _neck, _nape, _head, _jaw) = (Bone("Pelvis"), Bone("Neck1"), Bone("Neck2"), Bone("Head"), Bone("Jaw"));
        (_places, _joints, _turns) = (new Vector3[moves.Bones.Length], new Quaternion[moves.Bones.Length], new Quaternion[moves.Bones.Length]);
        // The mouth is widest open in the middle of this blow.
        var slam = moves["Slam"];
        _open = slam.Joints[(int)(1.67f / slam.Seconds * (slam.Count - 1)) * moves.Bones.Length + _jaw];
    }

    /// <summary>Of the bones, as seen from the bear, before the model is made larger or smaller.</summary>
    public Vector3[] Places => _places;
    public Quaternion[] Turns => _turns;
    /// <summary>Which way the whole bear stands, hills included.</summary>
    public Quaternion Stands { get; private set; } = Quaternion.Identity;
    /// <summary>Metres a second in the game.</summary>
    public float Speed { get; private set; }
    public string Doing => _tracks.Count == 0 ? "" : _tracks[^1].Name;
    public int Head => _head;
    public int Hips => _hips;

    /// <summary>Nobody saw it for a while: it simply stands where it is now.</summary>
    public void Restart() => _begun = false;

    public void Step(in BearFrame frame, float passed)
    {
        passed = Math.Clamp(passed, 0.001f, 0.1f);
        _time += passed;
        if (!_begun || Vector3.Distance(frame.Place, _place) > 6f)
            Begin(frame);
        var way = frame.Place - _place;
        way.Y = 0f;
        // Backwards or aside counts, too: the feet have to do something.
        var ahead = way.X * MathF.Sin(frame.Yaw) + way.Z * MathF.Cos(frame.Yaw);
        Speed = Near(Speed, Math.Max(ahead, way.Length() * 0.7f) / passed, 0.1f, passed);
        _turning = Near(_turning, Angle(frame.Yaw - _yaw) / passed, 0.14f, passed);
        (_place, _yaw) = (frame.Place, frame.Yaw);

        Choose(frame);
        Play(passed);
        Blend();
        Mouth(frame, passed);
        Look(frame, passed);
        Pose();
        Hill(frame, passed);
        (_act, _actSeconds) = (frame.Act, frame.ActSeconds);
    }

    private void Begin(in BearFrame frame)
    {
        _begun = true;
        (_place, _yaw, Speed, _turning, _lean, _gait) = (frame.Place, frame.Yaw, 0f, 0f, 0f, 0);
        (_lookYaw, _lookPitch, _mouth) = (0f, 0f, 0f);
        (_act, _actSeconds) = (BearAct.None, 0f);
        _pitch = _roll = float.NaN;
        _restless = _time + 6f;
        _tracks.Clear();
        // What is over is not shown again: a dead bear lies.
        if (frame.Posture == BearPosture.Dead)
            Start("Die", 0f, from: _moves["Die"].Seconds);
        else if (frame.Posture == BearPosture.Lies)
            Start("Lie", 0f);
        else
            Start(frame.Posture == BearPosture.Eats ? "Eat" : "Stand", 0f);
    }

    // ---- what it does ----

    private void Choose(in BearFrame frame)
    {
        var now = _tracks[^1];
        if (frame.Posture == BearPosture.Dead)
        {
            if (now.Name != "Die")
                Start("Die", 0.15f);
            return;
        }

        if (now.Name == "Die")
            Start("Stand", 0f);
        var pace = Speed / _scale;
        if (frame.Act != BearAct.None && (frame.Act != _act || frame.ActSeconds < _actSeconds) && frame.ActSeconds < 0.5f && Acts(frame, pace))
            return;
        now = _tracks[^1];
        switch (now.Name)
        {
            case "Rise" when now.Over && pace < 1.5f:
                Start("Tall", 0.3f);
                return;
            case "Tall" when now.Time < 1.1f && pace < 1.5f:
            case "Rise" or "Down" or "Hit" or "Swipe" or "Slam" when !now.Over && pace < 1.5f:
            case "Swipe" or "Slam" when !now.Over && now.Time < now.Until * 0.7f:
            case "Leap" when !now.Over:
                return;
            case "Tall" when pace < 1.5f:
                Start("Down", 0.3f, 0.35f, 2f, 3f);
                return;
        }

        if (frame.Posture == BearPosture.Lies && pace < 0.6f)
        {
            if (now.Name is not ("LieDown" or "Lie" or "LieIdle"))
                Start("LieDown", 0.35f);
            else if (now.Name == "LieDown" && now.Over)
                Start("Lie", 0.4f);
            else if (now.Name != "LieDown" && now.Time > (now.Name == "Lie" ? 12.5f : 8.3f))
                Start(now.Name == "Lie" ? "LieIdle" : "Lie", 0.8f);
            return;
        }

        if (now.Name is "LieDown" or "Lie" or "LieIdle" && pace < 0.6f)
        {
            Start("GetUp", 0.4f, 0f, frame.LooksAt == null ? 1f : 1.7f);
            return;
        }

        if (now.Name == "GetUp" && !now.Over && pace < 0.6f)
            return;
        if (pace > (_gait > 0 ? 0.16f : 0.28f))
        {
            Goes(now, pace);
            return;
        }

        _gait = 0;
        var turns = MathF.Abs(_turning);
        if (turns > (now.Name is "TurnL" or "TurnR" ? 0.15f : 0.35f))
        {
            var name = _turning < 0f ? "TurnL" : "TurnR";
            if (now.Name != name)
                Start(name, 0.3f);
            _tracks[^1].Rate = Math.Clamp(turns / MathF.Abs(_tracks[^1].Clip.Turns), 0.6f, 3.2f);
            return;
        }

        if (frame.Posture == BearPosture.Eats)
        {
            if (now.Name != "Eat")
                Start("Eat", 0.5f);
            return;
        }

        var angry = frame.LooksAt != null;
        if (now.Name is "Idle1" or "Idle2" or "AngryIdle" && !now.Over && now.Name == "AngryIdle" == angry)
            return;
        var stands = angry ? "Angry" : "Stand";
        if (now.Name != stands)
        {
            Start(stands, 0.5f);
            _restless = _time + (angry ? 4f : 7f) + 5f * (_idles * 7 % 4) / 3f;
        }
        else if (_time > _restless)
        {
            _idles++;
            Start(angry ? "AngryIdle" : _idles % 2 == 0 ? "Idle2" : "Idle1", 0.6f);
        }
    }

    /// <returns>False when it cannot be seen in what the whole body does.</returns>
    private bool Acts(in BearFrame frame, float pace)
    {
        switch (frame.Act)
        {
            case BearAct.Roars when pace < 1.5f:
                Start("Rise", 0.2f, 0.45f, 1.9f, 2.1f);
                return true;
            case BearAct.Swipes when pace > 3f:
                Start("Leap", 0.12f, 0.25f, 1.05f, 1.05f); // All of them come down after BearRules.SwipeHits.
                return true;
            case BearAct.Swipes when frame.Side < 0:
                Start("Swipe", 0.14f, 0.38f, 1.3f, 1.95f);
                return true;
            case BearAct.Swipes:
                Start("Slam", 0.16f, 0.62f, 1.55f, 2.35f);
                return true;
            case BearAct.Flinches when pace < 1.2f && _tracks[^1].Name is not ("Swipe" or "Slam" or "Rise"):
                Start("Hit", 0.1f, 0f, 1.25f, 1.7f);
                return true;
            default:
                return false;
        }
    }

    private void Goes(Track now, float pace)
    {
        if (_gait == 0)
            _gait = 1;
        while (_gait < Gaits.Length && pace > Gaits[_gait].From * 1.08f)
            _gait++;
        while (_gait > 1 && pace < Gaits[_gait - 1].From * 0.88f)
            _gait--;
        var name = Gaits[_gait - 1].Name;
        if (now.Name != name)
        {
            // The new way of walking takes over at the same place of the step.
            var part = now.Left != null && now.Name[..^1] != "Turn" ? now.Time / now.Clip.Seconds : 0.1f;
            Start(name, now.Left != null ? 0.22f : Fade, part * _moves[name].Seconds);
            now = _tracks[^1];
            (now.Left, now.Right) = (_moves[name + "L"], _moves[name + "R"]);
        }

        now.Rate = Math.Clamp(pace / now.Clip.Speed, 0.35f, 2.6f);
    }

    private void Start(string name, float fade, float from = 0f, float rate = 1f, float until = float.MaxValue)
    {
        var clip = _moves[name];
        if (fade <= 0f)
            _tracks.Clear();
        _tracks.Add(new Track { Clip = clip, Name = name, Time = from, Rate = rate, Until = Math.Min(until, clip.Seconds), FadeSeconds = fade, Weight = _tracks.Count == 0 ? 1f : 0f });
        if (_tracks.Count > 5)
            _tracks.RemoveAt(0);
    }

    private void Play(float passed)
    {
        foreach (var track in _tracks)
        {
            track.Time += passed * track.Rate;
            if (!track.Clip.Loops)
                track.Time = Math.Min(track.Time, track.Clip.Seconds);
        }

        // Each one covers those before it more and more.
        for (var i = _tracks.Count - 1; i >= 0; i--)
        {
            var track = _tracks[i];
            track.Weight = track.FadeSeconds <= 0f ? 1f : Math.Min(1f, track.Weight + passed / track.FadeSeconds);
            if (track.Weight >= 1f)
            {
                _tracks.RemoveRange(0, i);
                break;
            }
        }

        _tracks[0].Weight = 1f;
        var gait = _tracks[^1];
        _lean = Near(_lean, gait.Left == null ? 0f : Math.Clamp(_turning / gait.Right.Turns / Math.Max(gait.Rate, 0.5f), -1.2f, 1.2f), 0.18f, passed);
    }

    // ---- the pose ----

    private void Blend()
    {
        for (var i = 0; i < _tracks.Count; i++)
        {
            var track = _tracks[i];
            var part = i == 0 ? 1f : Ease(track.Weight);
            Mix(track.Clip, track.Time, part);
            if (track.Left != null && MathF.Abs(_lean) > 0.02f)
                Mix(_lean < 0f ? track.Left : track.Right, track.Time / track.Clip.Seconds * (_lean < 0f ? track.Left : track.Right).Seconds, part * Math.Min(1f, MathF.Abs(_lean)));
        }
    }

    /// <summary>Brings the pose so far this much nearer to a moment of a movement.</summary>
    private void Mix(BearClip clip, float time, float much)
    {
        var at = clip.Loops ? time / clip.Seconds % 1f * (clip.Count - 1) : Math.Clamp(time / clip.Seconds, 0f, 1f) * (clip.Count - 1);
        var first = Math.Min((int)at, clip.Count - 2);
        var part = at - first;
        var bones = _joints.Length;
        var hips = Vector3.Lerp(clip.Hips[first], clip.Hips[first + 1], part);
        _places[_hips] = much >= 1f ? hips : Vector3.Lerp(_places[_hips], hips, much);
        for (var i = 0; i < bones; i++)
        {
            var turn = Quaternion.Lerp(clip.Joints[first * bones + i], clip.Joints[(first + 1) * bones + i], part);
            _joints[i] = much >= 1f ? turn : Quaternion.Slerp(_joints[i], turn, much);
        }
    }

    private void Mouth(in BearFrame frame, float passed)
    {
        var t = frame.ActSeconds;
        var open = frame.Posture == BearPosture.Dead ? 0.12f : frame.Act switch
        {
            BearAct.Roars when t is > 0.45f and < BearRules.RoarSeconds - 0.6f => 0.9f + 0.1f * MathF.Sin(_time * 33f),
            BearAct.Growls when t < 1.3f => 0.4f + 0.08f * MathF.Sin(_time * 27f),
            BearAct.Flinches when t < 0.7f => 0.6f,
            BearAct.Swipes when t < 0.7f => 0.7f,
            _ => 0f,
        };
        _mouth = Near(_mouth, open, open > _mouth ? 0.07f : 0.16f, passed);
        if (_mouth > 0.01f && Angle(_joints[_jaw]) < Angle(_open) * _mouth)
            _joints[_jaw] = Quaternion.Slerp(_joints[_jaw], _open, _mouth);
    }

    private static float Angle(Quaternion turn) => 2f * MathF.Acos(Math.Min(1f, MathF.Abs(turn.W)));

    private void Look(in BearFrame frame, float passed)
    {
        var (yaw, pitch) = (0f, 0f);
        if (frame.LooksAt is { } there && frame.Posture == BearPosture.Up && _tracks[^1].Name is not ("Swipe" or "Slam" or "Leap" or "Hit"))
        {
            var way = there - (frame.Place + new Vector3(0f, 1.2f * _scale, 0f));
            yaw = Angle(MathF.Atan2(way.X, way.Z) - frame.Yaw);
            // Nobody looks behind himself for long.
            yaw = MathF.Abs(yaw) > 2.4f ? 0f : Math.Clamp(yaw, -1.05f, 1.05f);
            pitch = Math.Clamp(-MathF.Atan2(way.Y, new Vector2(way.X, way.Z).Length()), -0.45f, 0.4f);
        }

        if (frame.Act == BearAct.Roars && frame.ActSeconds is > 0.4f and < BearRules.RoarSeconds - 0.6f)
            pitch -= 0.3f;
        _lookYaw = Near(_lookYaw, yaw, 0.22f, passed);
        _lookPitch = Near(_lookPitch, pitch, 0.22f, passed);
    }

    /// <summary>From joint to joint, the hips first.</summary>
    private void Pose()
    {
        var look = Quaternion.CreateFromAxisAngle(Vector3.UnitY, _lookYaw / 3f) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, _lookPitch / 3f);
        for (var i = 0; i < _joints.Length; i++)
        {
            var on = _moves.Parents[i];
            if (on < 0)
            {
                _turns[i] = Quaternion.Normalize(_joints[i]);
                continue;
            }

            _places[i] = _places[on] + Vector3.Transform(_moves.Rest[i], _turns[on]);
            var turn = _turns[on] * _joints[i];
            _turns[i] = Quaternion.Normalize(i == _neck || i == _nape || i == _head ? look * turn : turn);
        }
    }

    private void Hill(in BearFrame frame, float passed)
    {
        var (sin, cos, far) = (MathF.Sin(frame.Yaw), MathF.Cos(frame.Yaw), Half * _scale);
        var place = frame.Place;
        float At(float right, float ahead) => _ground(place.X + right * cos + ahead * sin, place.Z - right * sin + ahead * cos);
        var pitch = -MathF.Atan2(At(0f, far) - At(0f, -far), 2f * far);
        var roll = MathF.Atan2(At(far * 0.5f, 0f) - At(-far * 0.5f, 0f), far);
        // On its feet it bends its legs instead of leaning over; standing on two legs it is upright.
        roll *= frame.Posture is BearPosture.Dead or BearPosture.Lies ? 1f : 0.45f;
        pitch *= _tracks[^1].Name is "Rise" or "Tall" ? 0.25f : 1f;
        (pitch, roll) = (Math.Clamp(pitch, -Steepest, Steepest), Math.Clamp(roll, -Steepest, Steepest));
        _pitch = float.IsNaN(_pitch) ? pitch : Near(_pitch, pitch, 0.16f, passed);
        _roll = float.IsNaN(_roll) ? roll : Near(_roll, roll, 0.16f, passed);
        Stands = Quaternion.CreateFromAxisAngle(Vector3.UnitY, frame.Yaw) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, _pitch) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, _roll);
    }

    private static float Near(float value, float goal, float seconds, float passed) => value + (goal - value) * (1f - MathF.Exp(-passed / seconds));

    private static float Angle(float a) => a - Tau * MathF.Round(a / Tau);

    private static float Ease(float t) => t * t * (3f - 2f * t);
}
