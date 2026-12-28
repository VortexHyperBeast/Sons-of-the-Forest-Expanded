using Endnight.Environment;
using Sons.Ai.Vail;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// For tests: a stage for a bear. Looks for a place where nothing stands between the player and a line 8 m in front of them, puts the player there and lets
/// the bear walk or run along that line, so that pictures show it whole and from the side. <c>core bears free</c> gives it its own mind back.
/// </summary>
internal static class BearShow
{
    private const float Away = 8f; // Nearer than 7 m it attacks without a warning.
    private const float Aside = 6f;
    private const float Farthest = 45f;
    private const float Settles = 2.5f;

    private static int _bear;
    private static Vector3 _player, _left, _right;
    private static bool _found, _toRight;
    private static string _does;
    private static float _movedAt, _toldAt;
    private static int _moves;

    public static bool Has(int bear) => _bear != 0 && _bear == bear;
    public static bool Set => _bear != 0;
    public static Vector3 Right => _right;

    public static string Begin(Vector3 me)
    {
        End();
        _moves = 0;
        Move(me);
        return _found ? "looks for a free view" : "nothing free within reach yet";
    }

    public static void End()
    {
        BearBody.Film(0);
        (_bear, _does, _found) = (0, null, false);
    }

    /// <summary>The view is free, and still is after everything around the player has appeared.</summary>
    public static bool Clear(float now, Vector3 me, out string text)
    {
        text = FormattableString.Invariant($"place {_moves}, waits for what stands around there");
        if (Set)
        {
            text = "the bear is on its way";
            return true;
        }

        if (now - _movedAt < Settles)
            return false;
        if (_found && Free(me, (_left + _right) * 0.5f - _player, out _left, out _right))
        {
            text = FormattableString.Invariant($"free view at {me.x:0} {me.y:0} {me.z:0}, place {_moves}");
            return true;
        }

        Move(me);
        return false;
    }

    public static string Enter(int bear, string text)
    {
        if (bear == 0)
            return "FAIL the game made no bear";
        (_bear, _does) = (bear, "stands");
        return $"PASS bear {bear} comes, {text}";
    }

    public static string Shows(string what, VailActor actor)
    {
        (_does, _toldAt) = (what, float.NegativeInfinity);
        _toRight = Vector3.Distance(actor.transform.position, _left) < Vector3.Distance(actor.transform.position, _right);
        BearBody.Film(what == "stands" ? 0 : _bear);
        actor.InterruptCurrentAction(InterruptReason.Unknown);
        return $"bear {_bear} {what}";
    }

    /// <returns>What it turns to while it stands.</returns>
    public static Vector3? Leads(VailActor actor, float now, float walks, float runs)
    {
        if (_does == "stands")
            return _player;
        var place = actor.transform.position;
        var goal = _toRight ? _right : _left;
        if (Vector3.Distance(place, goal) < (_does == "runs" ? 3f : 1.8f))
        {
            _toRight = !_toRight;
            goal = _toRight ? _right : _left;
            _toldAt = float.NegativeInfinity;
        }

        if (now - _toldAt < 1.5f || (now - _toldAt < 1000f && !Creatures.Stands(actor)))
            return null;
        _toldAt = now;
        Creatures.Walk(actor, goal, _does == "runs" ? runs : walks, 1f, "bears");
        return null;
    }

    private static void Move(Vector3 me)
    {
        (_found, _movedAt) = (false, Time.realtimeSinceStartup);
        for (var i = 0; i < 40 && !_found; i++)
        {
            if ((i == 0 && _moves == 0 ? me : Wild.OnRing(me, 8f, Farthest)) is not { } place)
                continue;
            var turn = UnityEngine.Random.Range(0f, 360f);
            for (var d = 0; d < 8 && !_found; d++)
            {
                if (!Free(place, Quaternion.Euler(0f, turn + 45f * d, 0f) * Vector3.forward, out _left, out _right))
                    continue;
                (_found, _player) = (true, place);
            }
        }

        _moves++;
        // Without a free view somewhere else entirely.
        if (!_found && Wild.OnRing(me, 80f, 200f) is { } away)
            _player = away;
        else if (!_found)
            return;
        LocalPlayer.Transform.position = _player + Vector3.up * 0.7f;
    }

    private static bool Free(Vector3 place, Vector3 way, out Vector3 left, out Vector3 right)
    {
        way.y = 0f;
        way.Normalize();
        var side = new Vector3(way.z, 0f, -way.x);
        place.y = TerrainUtilities.GetTerrainHeight(place);
        left = place + way * Away - side * Aside;
        right = place + way * Away + side * Aside;
        var eye = place + Vector3.up * 1.65f + way * 0.6f;
        for (var i = -2; i <= 2; i++)
        {
            var there = place + way * Away + side * (Aside * 0.5f * i);
            there.y = TerrainUtilities.GetTerrainHeight(there);
            if (Mathf.Abs(there.y - place.y) > 1.2f || Wild.Ground(there, 1.5f) == null)
                return false;
            if (UnityEngine.Physics.Linecast(eye, there + Vector3.up * 0.45f, ~0, QueryTriggerInteraction.Ignore) || UnityEngine.Physics.Linecast(eye, there + Vector3.up * 1.4f, ~0, QueryTriggerInteraction.Ignore)
                || UnityEngine.Physics.Linecast(there + Vector3.up * 2.5f, there + Vector3.up * 0.5f, ~0, QueryTriggerInteraction.Ignore))
                return false;
            if (i == -2)
                left = there;
            else if (i == 2)
                right = there;
        }

        return true;
    }
}
