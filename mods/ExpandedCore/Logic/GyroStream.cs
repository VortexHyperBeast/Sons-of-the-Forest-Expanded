using System.Numerics;

namespace ExpandedCore;

/// <summary>
/// One message of a moving gyrocopter. Sent about 15 times a second and never again when it is lost: the next one is better.
/// </summary>
/// <param name="Time">Seconds on the clock of the one who flies.</param>
/// <param name="Rests">It has come to a stop. This one is sent a few times.</param>
public readonly record struct GyroPacket(int Id, float Time, GyroPose Pose, Vector3 Velocity, float Health, bool Rests)
{
    public const int Size = 1 + 4 + 12 + 6 + 6 + 3 + 1;
    private const float AngleScale = 100f, SpeedScale = 200f;

    public byte[] Write()
    {
        var bytes = new byte[Size];
        using var to = new BinaryWriter(new MemoryStream(bytes));
        to.Write((byte)Id);
        to.Write(Time);
        to.Write(Pose.Position.X);
        to.Write(Pose.Position.Y);
        to.Write(Pose.Position.Z);
        to.Write(Short(GyroFlight.Wrap(Pose.Yaw), AngleScale));
        to.Write(Short(Pose.Nose, AngleScale));
        to.Write(Short(Pose.Bank, AngleScale));
        to.Write(Short(Velocity.X, SpeedScale));
        to.Write(Short(Velocity.Y, SpeedScale));
        to.Write(Short(Velocity.Z, SpeedScale));
        to.Write(Part(Pose.Power));
        to.Write(Part(Pose.Rotor));
        to.Write(Part(Health / GyroFlight.FullHealth));
        to.Write(Rests);
        return bytes;
    }

    public static bool TryRead(byte[] bytes, out GyroPacket packet)
    {
        packet = default;
        if (bytes == null || bytes.Length != Size)
            return false;
        using var from = new BinaryReader(new MemoryStream(bytes));
        var id = from.ReadByte();
        var time = from.ReadSingle();
        var position = new Vector3(from.ReadSingle(), from.ReadSingle(), from.ReadSingle());
        var (yaw, nose, bank) = (from.ReadInt16() / AngleScale, from.ReadInt16() / AngleScale, from.ReadInt16() / AngleScale);
        var velocity = new Vector3(from.ReadInt16(), from.ReadInt16(), from.ReadInt16()) / SpeedScale;
        var (power, rotor, health) = (from.ReadByte() / 255f, from.ReadByte() / 255f, from.ReadByte() / 255f * GyroFlight.FullHealth);
        packet = new GyroPacket(id, time, new GyroPose(position, yaw, nose, bank, power, rotor), velocity, health, from.ReadBoolean());
        return float.IsFinite(time) && float.IsFinite(position.LengthSquared()) && position.LengthSquared() < 1e8f;
    }

    private static short Short(float value, float scale) => (short)Math.Clamp(value * scale, short.MinValue, short.MaxValue);
    private static byte Part(float value) => (byte)MathF.Round(Math.Clamp(value, 0f, 1f) * 255f);
}

/// <summary>Shows a gyrocopter that somebody else flies: a moment late, but without jerks.</summary>
public sealed class GyroBuffer
{
    public const float Delay = 0.12f;
    private const float LongestGuess = 0.4f;
    private const float Forget = 2f;
    private readonly List<GyroPacket> _packets = new();
    private float _clockGap;

    public bool Any => _packets.Count > 0;
    public GyroPacket Last => _packets[^1];

    /// <summary>When the last one came, on this PC's clock.</summary>
    public float LastAt { get; private set; }

    public void Add(GyroPacket packet, float now)
    {
        // Another pilot has another clock.
        if (Any && Math.Abs(packet.Time - Last.Time) > Forget)
            _packets.Clear();
        var gap = now - packet.Time;
        // The fastest message says most about the difference of the clocks.
        _clockGap = Any ? Math.Min(gap, _clockGap + 0.001f) : gap;
        LastAt = now;
        var at = _packets.FindLastIndex(p => p.Time <= packet.Time) + 1;
        if (at > 0 && _packets[at - 1].Time == packet.Time)
            return;
        _packets.Insert(at, packet);
        if (_packets.Count > 20)
            _packets.RemoveAt(0);
    }

    public void Clear() => _packets.Clear();

    public GyroPose At(float now)
    {
        var time = now - _clockGap - Delay;
        var next = _packets.FindIndex(p => p.Time > time);
        if (next == 0)
            return _packets[0].Pose;
        if (next < 0)
        {
            var guess = Last.Rests ? 0f : Math.Clamp(time - Last.Time, 0f, LongestGuess);
            return Last.Pose with { Position = Last.Pose.Position + Last.Velocity * guess };
        }

        var (a, b) = (_packets[next - 1], _packets[next]);
        var share = (time - a.Time) / (b.Time - a.Time);
        return new GyroPose(Vector3.Lerp(a.Pose.Position, b.Pose.Position, share), Angle(a.Pose.Yaw, b.Pose.Yaw, share), Angle(a.Pose.Nose, b.Pose.Nose, share),
            Angle(a.Pose.Bank, b.Pose.Bank, share), Between(a.Pose.Power, b.Pose.Power, share), Between(a.Pose.Rotor, b.Pose.Rotor, share));
    }

    private static float Between(float a, float b, float share) => a + (b - a) * share;
    private static float Angle(float a, float b, float share) => GyroFlight.Wrap(a + GyroFlight.Wrap(b - a) * share);
}
