using TheForest.Utils;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ExpandedCore;

/// <summary>
/// LB held speaks to Virginia or Kelvin, RB held shows a place or says yes to a line that offers something. In the plain view the game uses the bumpers
/// only to turn what is being placed, a page, the action camera or a printer's plan; both together belong to the goggles.
/// </summary>
internal static class Bumpers
{
    public static (bool Held, bool Alone) Left => Gamepad.current is { } pad && pad.leftShoulder.isPressed ? (true, !pad.rightShoulder.isPressed) : (false, false);

    public static (bool Held, bool Alone) Right => Gamepad.current is { } pad && pad.rightShoulder.isPressed ? (true, !pad.leftShoulder.isPressed) : (false, false);

    /// <summary>In a golf cart LB is the radio and RB the next song.</summary>
    public static bool InCart => Carts.Around.Any(c => c.Alive && c.HasMe);

    /// <summary>On foot or on the ground, no window, nothing in the arms that the bumpers turn.</summary>
    public static bool Free => LocalPlayer.IsInWorld && Time.timeScale > 0f && !Sons.Input.InputSystem.GetState(Sons.Input.InputState.Console) && (Sons.Input.InputSystem.InputMapping.@default.enabled || Team.IsDown)
                               && !MapScreen.IsBusy && !TradeScreen.IsBusy && !CartScreen.IsBusy && !KelvinScreen.IsOpen
                               && !InCart && !GyroPlacer.Active && CartItems.Carried().Item == 0;
}
