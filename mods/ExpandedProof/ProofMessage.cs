using Bolt;
using SonsSdk.Networking;
using UdpKit;

namespace ExpandedProof;

internal enum MessageKind : byte
{
    FromGuest = 1,
    ConfirmToGuest = 2,
    FromHost = 3,
    ConfirmToHost = 4,
}

/// <summary>One small packet: what it is, its number and the sender's mod version.</summary>
internal sealed class ProofMessage : Packets.NetEvent
{
    public const int Version = 1;
    private const int Size = 1 + 4 + 4;

    public override string Id => "VortexHyperBeast.ExpandedProof";

    public void ToHost(MessageKind kind, int number) => Send(Fill(NewPacket(Size, GlobalTargets.OnlyServer), kind, number));

    public void ToGuest(BoltConnection guest, MessageKind kind, int number) => Send(Fill(NewPacket(Size, guest), kind, number));

    private static Packets.EventPacket Fill(Packets.EventPacket packet, MessageKind kind, int number)
    {
        packet.Packet.WriteByte((byte)kind);
        packet.Packet.WriteInt(number);
        packet.Packet.WriteInt(Version);
        return packet;
    }

    public override void Read(UdpPacket packet, BoltConnection fromConnection)
    {
        var kind = (MessageKind)packet.ReadByte();
        var number = packet.ReadInt();
        var version = packet.ReadInt();
        try
        {
            Network.Received(kind, number, version, fromConnection);
        }
        catch (Exception e)
        {
            ProofLog.Fail($"message {kind} {number}: {e}");
        }
    }
}
