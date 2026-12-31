using SonsSdk;
using TheForest.Utils;
using UnityEngine;
using GameInput = Sons.Input.InputSystem;

namespace ExpandedCore;

/// <summary>What this PC's player does with a gyrocopter: build, repair, take down, get on, fly, get off.</summary>
internal sealed partial class Gyros
{
    private const float Reach = 4.6f;
    private const float AddEvery = 0.22f;
    private const float HoldToTakeDown = 1.5f;
    private const float ShortPress = 0.4f;
    private const float HoldToJump = 0.8f;
    private const float SlowEnough = 2.5f;
    private const float AnswerWithin = 3f;
    private const float HelpFor = 14f;
    private const float HudEvery = 0.15f;

    private static View _ridden;
    private static int _seat;
    private static float _ridingSince;
    private static int _leftId;
    private static float _leftUntil;
    private static float _nextAdd;
    private static float _askedToSit;
    private static float _heldSince = -1f, _repairSince = -1f;
    private static string _hudText = "";
    private static float _nextHud;

    /// <summary>Tests fly without hands: until when, and what.</summary>
    private static (float Until, GyroInput Input)? _test;

    /// <summary>Near enough and in the middle of the view.</summary>
    public static bool LooksAt(Vector3 at, float reach, float radius)
    {
        var eye = LocalPlayer.MainCamTr;
        if (eye == null || LocalPlayer.IsInInventory)
            return false;
        var way = at - eye.position;
        var along = Vector3.Dot(way, eye.forward);
        return way.sqrMagnitude < reach * reach && along > 0f && (way - eye.forward * along).magnitude < radius;
    }

    // ---- on foot ----

    private static void Hands(float now)
    {
        var keys = GameInput.InputMapping.@default;
        View near = null;
        foreach (var view in Views.Values)
        {
            if (!view.Data.Moving && LooksAt(view.Position + Vector3.up * 1.2f, Reach, 1.7f))
                near = view;
        }

        if (near == null || !keys.enabled || LocalPlayer.IsInMidAction)
        {
            _heldSince = -1f;
            return;
        }

        if (near.Data.Built)
            AtFinished(near, keys, now);
        else
            AtSite(near, keys, now);
    }

    private static void AtSite(View view, Sons.Input.SonsInputMapping.DefaultActions keys, float now)
    {
        var data = view.Data;
        var missing = Enumerable.Range(0, GyroBook.Materials.Count).Where(i => data.Missing(i) > 0).ToList();
        var next = missing.FindIndex(i => LocalPlayer.Inventory.Owns(GyroBook.Materials[i].Item));
        if (now >= _nextHud)
        {
            _nextHud = now + HudEvery;
            var list = string.Join("   ", missing.Select(i => $"{GyroBook.Materials[i].Name} {data.Have[i]}/{GyroBook.Materials[i].Count}"));
            var what = next < 0 ? "You have nothing of what is missing" : $"{GyroHud.Key(keys.Take)} add {GyroBook.Materials[missing[next]].Name}";
            _hudText = $"Gyrocopter: {list}\n{what}     {GyroHud.Key(keys.Place)} hold to take it down";
        }

        GyroHud.Say(_hudText);
        if (TakesDown(view, keys, now) || next < 0)
            return;
        GyroHud.Sign(view.Position + Vector3.up * 1.2f);
        if (keys.Take.IsPressed() && now >= _nextAdd)
        {
            _nextAdd = now + AddEvery;
            Add(view, missing[next]);
        }
    }

    private static string Add(View view, int material)
    {
        if (!LocalPlayer.Inventory.RemoveItem(GyroBook.Materials[material].Item, 1, false, true, false, null, false))
            return "the item could not be taken";
        var problem = Ask(GyroBook.AskAdd(view.Data.Id, material, MyNet));
        return problem;
    }

    private static void AtFinished(View view, Sons.Input.SonsInputMapping.DefaultActions keys, float now)
    {
        var data = view.Data;
        // From the left side the pilot's seat, from the right side the other one, as long as it is free.
        var side = Quaternion.Inverse(view.Pose.Turn()) * (LocalPlayer.Transform.position - view.Position);
        var seat = side.x <= 0f ? Gyro.Pilot : Gyro.Passenger;
        if (data.Seats[seat] != null)
            seat = 1 - seat;
        var free = data.Seats[seat] == null;
        var repairs = view.Health < GyroFlight.FullHealth && LocalPlayer.Inventory.Owns(GyroBook.TapeItem);
        if (now >= _nextHud)
        {
            _nextHud = now + HudEvery;
            var lines = new List<string>();
            if (free)
                lines.Add($"{GyroHud.Key(keys.Take)} {(seat == Gyro.Pilot ? "fly" : "ride along")}");
            if (view.Health < GyroFlight.FullHealth)
                lines.Add($"Condition {view.Health:0} %, {(repairs ? $"{GyroHud.Key(keys.Reload)} repair with Duct Tape" : "Duct Tape repairs it")}");
            if (data.Empty)
                lines.Add($"{GyroHud.Key(keys.Place)} hold to take it down");
            _hudText = string.Join("     ", lines);
        }

        GyroHud.Say(_hudText);
        // On a gamepad X is both: a short press repairs, holding takes it down.
        if (keys.Reload.WasPressedThisFrame())
            _repairSince = now;
        if (repairs && keys.Reload.WasReleasedThisFrame() && now - _repairSince < ShortPress)
            Repair(view);
        if (data.Empty && TakesDown(view, keys, now))
            return;
        if (!free)
            return;
        GyroHud.Sign(view.Position + view.Pose.Turn() * (seat == Gyro.Pilot ? GyroShape.PilotSeat : GyroShape.PassengerSeat).ToUnity() + Vector3.up * 0.3f);
        if (keys.Take.WasPressedThisFrame() && now > _askedToSit + 1f)
        {
            _askedToSit = now;
            Tell(Ask(GyroBook.AskSit(data.Id, seat, MyNet)));
        }
    }

    private static string Repair(View view)
    {
        if (!LocalPlayer.Inventory.RemoveItem(GyroBook.TapeItem, 1, false, true, false, null, false))
            return "no Duct Tape";
        return Ask(GyroBook.AskRepair(view.Data.Id, MyNet));
    }

    private static bool TakesDown(View view, Sons.Input.SonsInputMapping.DefaultActions keys, float now)
    {
        // X as for the game's own buildings. Its "utility" button has no key at all on a keyboard.
        if (!keys.Place.IsPressed())
        {
            _heldSince = -1f;
            return false;
        }

        if (_heldSince < 0f)
            _heldSince = now;
        if (_heldSince == 0f)
            return true; // Done with this press.
        if (now - _heldSince < ShortPress)
            return true;
        GyroHud.Say($"Taking it down {Math.Min(1f, (now - _heldSince) / HoldToTakeDown) * 100f:0} %. You get the materials back.");
        if (now - _heldSince >= HoldToTakeDown)
        {
            _heldSince = 0f;
            Tell(Ask(GyroBook.AskRemove(view.Data.Id, MyNet)));
        }

        return true;
    }

    private static void Tell(string problem)
    {
        if (problem != null)
            SonsTools.ShowMessage($"Gyrocopter: {problem}", 5f);
    }

    // ---- on a seat ----

    private static void Ride(float now)
    {
        if (!GyroRide.Riding)
        {
            var me = MyNet;
            foreach (var view in Views.Values)
            {
                var seat = view.Data.SeatOf(me);
                // Right after getting off the host has not heard of it yet.
                if (seat < 0 || !view.Data.Built || (view.Data.Id == _leftId && now < _leftUntil))
                    continue;
                (_ridden, _seat, _ridingSince, _heldSince) = (view, seat, now, -1f);
                GyroHud.ForgetKeys();
                GyroRide.Begin(seat);
                break;
            }
        }

        if (!GyroRide.Riding || _ridden == null)
            return;
        if (_ridden.Data.SeatOf(MyNet) != _seat)
        {
            GetOff(_ridden, tell: false);
            return;
        }

        if (GyroRide.MustLeave)
        {
            GetOff(_ridden, tell: true, placed: true);
            return;
        }

        GyroRide.Follow(_ridden.Position, _ridden.Pose.Turn());
        var keys = GameInput.InputMapping.@default;
        ShowFlight(_ridden, keys, now);
        if (!keys.enabled)
            return;
        var parked = !_ridden.Moves || (_ridden.Velocity.Length() < SlowEnough && Height(_ridden) < 0.3f);
        if (!keys.Drop.IsPressed())
        {
            _heldSince = -1f;
            return;
        }

        if (_heldSince < 0f)
            _heldSince = now;
        if (now - _heldSince >= (parked ? 0f : HoldToJump) && now > _ridingSince + 0.7f)
            GetOff(_ridden, tell: true);
    }

    /// <summary>A parked one is solid, the look down would find itself.</summary>
    private static float Height(View view) => view.Mine ? view.Flight.Height : !view.Moves ? 0f : view.Pose.Position.Y - view.Solid.Floor(view.Pose.Position).Height;

    /// <param name="tell">False: the host knows it already.</param>
    /// <param name="placed">The game has put the player somewhere already.</param>
    private static void GetOff(View view, bool tell, bool placed = false)
    {
        var turn = view.Pose.Turn();
        var aside = turn * Vector3.right * (_seat == Gyro.Pilot ? -1.9f : 1.9f);
        aside.y = 0f;
        var place = view.Position + aside;
        // Not into a wall or a tree that stands right there.
        if (UnityEngine.Physics.CheckSphere(place + Vector3.up * 1.2f, 0.4f, UnityEngine.Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            place = view.Position - aside;
        var floor = GyroSolid.Ground(place + Vector3.up).Height;
        place.y = Mathf.Max(view.Position.y, floor) + 0.1f;
        GyroRide.End(placed ? null : place, view.Pose.Yaw, view.Velocity.ToUnity());
        _ridden = null;
        (_test, _pilot) = (null, null);
        if (!tell)
            return;
        // The newest place first, the host flies on from there.
        if (view.Mine && !Host)
            SendPose(view, Time.realtimeSinceStartup, view.Flight.Resting);
        (_leftId, _leftUntil) = (view.Data.Id, Time.realtimeSinceStartup + AnswerWithin);
        Ask(GyroBook.AskLeave(view.Data.Id));
    }

    private static GyroInput Controls(float now)
    {
        if (_pilot != null && _ridden?.Flight != null)
            return _pilot.Next(_ridden.Flight);
        if (_test is { } test)
        {
            if (now < test.Until)
                return test.Input;
            _test = null;
        }

        var keys = GameInput.InputMapping.@default;
        if (!keys.enabled)
            return default;
        var up = keys.Jump.IsPressed() || keys.PrimaryAction.IsPressed();
        var down = keys.Crouch.IsPressed() || keys.SecondaryAction.IsPressed();
        // Pushing the stick ahead puts the nose down, as in every aircraft.
        return new GyroInput((up ? 1f : 0f) - (down ? 1f : 0f), -keys.Vertical.ReadValue<float>(), keys.Horizontal.ReadValue<float>());
    }

    private static void ShowFlight(View view, Sons.Input.SonsInputMapping.DefaultActions keys, float now)
    {
        if (now >= _nextHud)
        {
            _nextHud = now + HudEvery;
            var text = $"{view.Velocity.Length() * 3.6f:0} km/h     Height {Math.Max(0f, Height(view)):0} m     Condition {view.Health:0} %";
            if (_seat == Gyro.Pilot)
                text = $"Power {view.Pose.Power * 100f:0} %     {text}";
            if (view.Health <= 0f)
                text += "\nThe engine is broken. Glide down and repair it with Duct Tape.";
            else if (_seat == Gyro.Pilot && now < _ridingSince + HelpFor)
                text = $"{GyroHud.Key(keys.PrimaryAction)} more power   {GyroHud.Key(keys.SecondaryAction)} less   {GyroHud.Key(keys.Drop)} get off, in the air hold it\nGive full power on even ground or downhill, let it roll, and pull back a little.\n{text}";
            _hudText = text;
        }

        GyroHud.Say(_hudText);
    }

    private static void Hurt(float damage)
    {
        if (damage >= 1f)
            LocalPlayer.Stats.Hit(damage, true, ImpactType.Unknown, 0f, false, LocalPlayer.Transform.position, false, false);
    }
}
