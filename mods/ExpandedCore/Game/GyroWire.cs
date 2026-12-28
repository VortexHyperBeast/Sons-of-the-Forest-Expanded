using Bolt;
using SonsSdk.Networking;
using UdpKit;

namespace ExpandedCore;

/// <summary>Sends <see cref="GyroPacket"/>s. They go straight out and may get lost, unlike everything that goes through <see cref="Session"/>.</summary>
internal sealed class GyroWire : Packets.NetEvent
{
    public override string Id => "VortexHyperBeast.SotfExpanded.Gyro";

    public void ToHost(byte[] data) => Send(Write(NewPacket(GyroPacket.Size, GlobalTargets.OnlyServer), data));

    public void ToGuest(BoltConnection guest, byte[] data) => Send(Write(NewPacket(GyroPacket.Size, guest), data));

    private static Packets.EventPacket Write(Packets.EventPacket packet, byte[] data)
    {
        packet.Packet.WriteByteArray(data);
        return packet;
    }

    public override void Read(UdpPacket packet, BoltConnection fromConnection)
    {
        try
        {
            if (GyroPacket.TryRead(packet.ReadByteArray(GyroPacket.Size), out var flight))
                Gyros.Received(flight, fromConnection);
        }
        catch (Exception e)
        {
            CoreLog.Fail($"gyrocopter message: {e.Message}");
        }
    }
}
