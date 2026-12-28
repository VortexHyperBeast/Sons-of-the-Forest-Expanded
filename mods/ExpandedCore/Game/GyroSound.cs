using FMODCustom;
using SonsSdk;
using UnityEngine;

namespace ExpandedCore;

/// <summary>The engine and the rotor of one gyrocopter, heard from where it is.</summary>
internal sealed class GyroSound
{
    private const string EngineName = "expanded-gyro-engine", RotorName = "expanded-gyro-rotor";
    private const float HeardFull = 5f, HeardTo = 260f;
    private const float Quiet = 0.02f;
    private static string _folder;
    private static volatile bool _written;
    private static bool _registered;

    private Channel _engine, _rotor;

    /// <summary>RedLoader takes sounds from files. They are made by the mod itself, so the download holds none.</summary>
    public static void MakeFiles(string folder)
    {
        _folder = folder;
        new Thread(() =>
        {
            try
            {
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder, "gyro-engine.wav"), EngineSound.Engine());
                File.WriteAllBytes(Path.Combine(folder, "gyro-rotor.wav"), EngineSound.Rotor());
                _written = true;
            }
            catch (Exception e)
            {
                CoreLog.Fail($"gyrocopter: its sounds could not be made: {e.Message}");
            }
        }) { IsBackground = true, Name = "Expanded gyro sound" }.Start();
    }

    public static void Register()
    {
        if (_registered || !_written)
            return;
        _registered = true;
        SoundTools.RegisterSound(EngineName, Path.Combine(_folder, "gyro-engine.wav"), true);
        SoundTools.RegisterSound(RotorName, Path.Combine(_folder, "gyro-rotor.wav"), true);
    }

    public bool Playing => _engine != null;

    public void Update(Vector3 at, float power, float rotor, float speed, bool works)
    {
        var heard = LocalPlayerNear(at) && Time.timeScale > 0f && (power > Quiet || rotor > Quiet);
        if (!heard || !_registered)
        {
            Stop();
            return;
        }

        _engine ??= Start(EngineName, at);
        _rotor ??= Start(RotorName, at);
        var volume = SoundTools.SfxVolume;
        Set(ref _engine, at, works && power > Quiet ? volume * (0.35f + 0.45f * power) : 0f, 0.7f + 0.9f * power);
        Set(ref _rotor, at, volume * rotor * (0.25f + Math.Min(speed, 30f) / 60f), 0.4f + 0.7f * rotor);
    }

    public void Stop()
    {
        _engine?.stop();
        _rotor?.stop();
        (_engine, _rotor) = (null, null);
    }

    private static bool LocalPlayerNear(Vector3 at) => (TheForest.Utils.LocalPlayer.Transform.position - at).sqrMagnitude < HeardTo * HeardTo;

    private static Channel Start(string name, Vector3 at)
    {
        var channel = SoundTools.PlaySound(SoundTools.GetSound(name), Audio3dAttributes.FromPosition(at), MODE._3D_WORLDRELATIVE | MODE._3D_LINEARSQUAREROLLOFF | MODE.LOOP_NORMAL, HeardTo, 0f, 1f);
        channel.set3DMinMaxDistance(HeardFull, HeardTo);
        return channel;
    }

    private static void Set(ref Channel channel, Vector3 at, float volume, float pitch)
    {
        SoundTools.SetPosition(ref channel, Audio3dAttributes.FromPosition(at));
        channel.setVolume(volume);
        channel.setPitch(pitch);
    }
}
