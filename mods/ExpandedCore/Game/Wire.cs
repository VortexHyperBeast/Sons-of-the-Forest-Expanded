using Bolt;
using HarmonyLib;
using SonsSdk.Networking;
using UdpKit;

namespace ExpandedCore;

/// <summary>
/// Puts a frame of a <see cref="Link"/> into a packet. Different versions of the mod have to understand each other
/// up to the refusal, so this layout, the topics Hello and Refused and their contents never change.
/// </summary>
internal sealed class Wire : Packets.NetEvent
{
    private const int HeadSize = 1 + 4 + 4 + 1 + 2;
    private const byte AckFlag = 1;
    private const byte LastFlag = 2;

    public override string Id => "VortexHyperBeast.SotfExpanded";

    public void ToHost(Frame frame) => Send(Write(NewPacket(HeadSize + frame.Data.Length, GlobalTargets.OnlyServer), frame));

    public void ToGuest(BoltConnection guest, Frame frame) => Send(Write(NewPacket(HeadSize + frame.Data.Length, guest), frame));

    private static Packets.EventPacket Write(Packets.EventPacket packet, Frame frame)
    {
        var to = packet.Packet;
        to.WriteByte((byte)((frame.IsAck ? AckFlag : 0) | (frame.Last ? LastFlag : 0)));
        to.WriteInt(frame.Session);
        to.WriteInt(frame.Number);
        to.WriteByte(frame.Topic);
        to.WriteUShort((ushort)frame.Data.Length);
        if (frame.Data.Length > 0)
            to.WriteByteArray(frame.Data);
        return packet;
    }

    public override void Read(UdpPacket packet, BoltConnection fromConnection)
    {
        try
        {
            var flags = packet.ReadByte();
            var session = packet.ReadInt();
            var number = packet.ReadInt();
            var topic = packet.ReadByte();
            int size = packet.ReadUShort();
            if (size > Link.MaxPiece)
                return;
            byte[] data = size == 0 ? Array.Empty<byte>() : packet.ReadByteArray(size);
            Session.Received(new Frame((flags & AckFlag) != 0, session, number, topic, (flags & LastFlag) != 0, data), fromConnection);
        }
        catch (Exception e)
        {
            CoreLog.Fail($"message: {e.Message}");
        }
    }

    /// <summary>The game crashes on a lost packet that was not one of its own, and RedLoader's packets are not.</summary>
    [HarmonyPatch(typeof(BoltConnection), nameof(BoltConnection.PacketLost))]
    internal static class LostPatch
    {
        private static bool Prefix(Packet packet) => packet != null;
    }
}
