using SonsSdk;
using TheForest.Utils;
using UnityEngine;
using GameInput = Sons.Input.InputSystem;

namespace ExpandedCore;

/// <summary>The outline in front of the player that shows where the building site will be.</summary>
internal static class GyroPlacer
{
    private const float Ahead = 5.5f;
    private const float Steepest = 0.9f; // Up part of the ground's direction: about 25 degrees.
    private const float TurnSpeed = 90f;
    private const float FirstClickAfter = 0.4f;

    private static GyroModel _outline;
    private static float _turn;
    private static float _since;
    private static bool _wait;

    public static bool Active { get; private set; }

    public static void Begin()
    {
        _outline ??= new GyroModel("ExpandedGyroOutline");
        _outline.Build(0f);
        _outline.Show(true);
        // The model looks best from the side, and that leaves the way ahead free.
        (Active, _turn, _since, _wait) = (true, 90f, Time.realtimeSinceStartup, true);
    }

    public static void Warm()
    {
        Begin();
        End();
        // The half built one is made of other meshes than the outline.
        var half = new GyroModel("ExpandedGyroWarm");
        half.Build(0.5f);
        half.Destroy();
    }

    public static void End()
    {
        Active = false;
        _outline?.Show(false);
    }

    public static void Forget()
    {
        Active = false;
        _outline?.Destroy();
        _outline = null;
    }

    /// <param name="aside">Tests only: how far to the right of where the player looks.</param>
    public static (Vector3 Position, float Yaw, string Problem) Place(float aside = 0f)
    {
        var me = LocalPlayer.Transform;
        var yaw = me.eulerAngles.y + aside;
        var at = me.position + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * Ahead;
        var (height, normal) = GyroSolid.Ground(at + Vector3.up);
        at.y = height;
        yaw = GyroFlight.Wrap(yaw + _turn);
        string problem = null;
        if (LocalPlayer.IsInCaves)
            problem = "Not possible in here";
        else if (Mathf.Abs(height - me.position.y) > 2.5f || normal.y < Steepest)
            problem = "The ground is too steep";
        else if (Sons.Physics.WaterUtilities.WorldPositionDepthInWater(at, false) > 0.6f)
            problem = "The water is too deep to build";
        else if (!GyroSolid.HasRoom(at, Quaternion.Euler(0f, yaw, 0f)))
            problem = "Something is in the way";
        return (at, yaw, problem);
    }

    public static void Update(float now)
    {
        var keys = GameInput.InputMapping.@default;
        if (!keys.enabled)
            return;
        var place = keys.PrimaryAction.IsPressed();
        // The click that chose the page must not place it as well.
        _wait = (_wait && place) || now < _since + FirstClickAfter;
        if (!_wait && (keys.SecondaryAction.WasPressedThisFrame() || keys.Back.WasPressedThisFrame()))
        {
            End();
            return;
        }

        if (keys.Rotate.IsPressed())
            _turn += TurnSpeed * Time.deltaTime;
        var (at, yaw, problem) = Place();
        _outline.Place(at, Quaternion.Euler(0f, yaw, 0f));
        _outline.Allow(problem == null);
        GyroHud.Say(problem ?? $"{GyroHud.Key(keys.PrimaryAction)} place     {GyroHud.Key(keys.Rotate)} turn     {GyroHud.Key(keys.SecondaryAction)} cancel");
        if (_wait || !place)
            return;
        _wait = true;
        if (problem != null)
            return;
        problem = Gyros.Ask(GyroBook.AskPlace(at.ToPlain(), yaw));
        if (problem == null)
            End();
        else
            SonsTools.ShowMessage($"Gyrocopter: {problem}", 5f);
    }
}
