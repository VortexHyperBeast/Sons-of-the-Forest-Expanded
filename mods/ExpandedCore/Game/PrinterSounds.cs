using RedLoader;
using TheForest.Utils;
using Sons.Weapon;
using UnityEngine;

namespace ExpandedCore;

/// <summary>What printers and laptops sound like when they are switched on or off, hit and broken. All are sounds of the game.</summary>
internal static class PrinterSounds
{
    private const float HumSeconds = 1.5f;

    public static void Switched(bool laptop, bool on, Vector3 place)
    {
        if (!on)
            Play("event:/endgame/sfx_endgame/button_click_off", place);
        else if (laptop)
            Play("event:/SotF Events/player sounds/ElectricGrid/Electric_LightSwitch", place);
        else if (Play("event:/SotF Events/player sounds/ElectricGrid/Electrical_Pulse", place) is { } hum)
            Stop(hum).RunCoro();
    }

    public static void Broken(bool laptop, Vector3 place) =>
        Play(laptop ? "event:/physics/Devices/break_laptop" : "event:/SotF Events/InGame Sequences/Gold Room/Goldroom_2056_LaptopSmash", place);

    /// <summary>With sparks from a printer.</summary>
    public static void Hit(bool laptop, Collider collider)
    {
        if (!LocalPlayer.MainCamTr)
            return;
        var eye = LocalPlayer.MainCamTr.position;
        var place = collider.ClosestPoint(eye);
        Play(laptop ? "event:/physics/metal/metal_impact" : "event:/player/actions/impacts/metal_plane_impact", place);
        if (laptop)
            return;
        Play("event:/SotF Events/Ambient/Spark", place);
        ImpactEffectManager.SpawnSurfaceImpactObject(ImpactEffectManager.ParticleType.Sparks, place, Quaternion.LookRotation(eye - place), Vector3.zero, false);
    }

    private static FMOD.Studio.EventInstance? Play(string name, Vector3 place) =>
        FMOD_StudioSystem.TryGetInstance(out var sounds, false) ? sounds.PlayOneShot(name, place, null) : null;

    /// <summary>The hum of the power grid does not end by itself.</summary>
    private static System.Collections.IEnumerator Stop(FMOD.Studio.EventInstance hum)
    {
        yield return new WaitForSeconds(HumSeconds);
        hum.stop(FMOD.Studio.STOP_MODE.ALLOWFADEOUT);
    }
}
