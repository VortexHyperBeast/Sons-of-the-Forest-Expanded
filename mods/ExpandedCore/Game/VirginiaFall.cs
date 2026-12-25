using Sons.Ai.Vail;
using Sons.StatSystem;
using UnityEngine;

namespace ExpandedCore;

/// <summary>More health than a player, and at the end of it she lies on the ground until somebody helps her up. When is in <see cref="Fall"/>.</summary>
internal sealed class VirginiaFall
{
    private const float HelpDistance = 1.8f;
    private const float LeftOver = 1f; // At 0 the game takes her for dead in many places.
    private const float HealAfter = 20f;
    private const float HealEvery = 1f;
    private const float HealShare = 0.005f;
    private const float StandUpTime = 5f;

    private readonly Fall _fall = new();
    private Stat _health;
    private bool _missing;
    private bool _fell;
    private bool _saved;
    private bool _revived;
    private bool _told;
    private float _hurtAt;
    private float _nextHeal;
    private float _upSince = -1f;
    private int _putBack;

    public bool Down => _fall.Down;

    /// <summary>Too weak to fight after she was down.</summary>
    public bool Weak { get; private set; }

    public void Meet(VailActor actor, float now)
    {
        _health = null;
        _missing = false;
        _upSince = -1f;
        _hurtAt = now;
        FindHealth(actor, now);
        if (actor.IsDying() && !_fall.Down)
        {
            _fall.GoDown(now, again: true);
            Virginia.Tell("Virginia is down. Stay next to her to help her up.");
        }
    }

    /// <summary>A new body gets its numbers a moment later, and may get new ones.</summary>
    private bool FindHealth(VailActor actor, float now)
    {
        if (_health != null && Math.Abs(_health._currentValue - actor.GetHealth()) < 0.5f)
            return true;
        _health = null;
        var stats = actor.GetStatsManager()?.GetStatsManager()?.Stats;
        if (stats != null)
        {
            foreach (var stat in stats)
            {
                if (stat != null && stat._statName == "HealthStat")
                    _health = stat;
            }
        }

        if (_health != null || now - _hurtAt < 10f || _missing)
            return _health != null;
        _missing = true;
        CoreLog.Fail("virginia: her health was not found, it stays as in the game");
        return false;
    }

    /// <summary>The first look at somebody's numbers is slow.</summary>
    public void Warm()
    {
        foreach (var actor in VailActorManager.GetActiveActors())
        {
            if (actor == null)
                continue;
            FindHealth(actor, _hurtAt);
            _health = null;
            break;
        }

        _ = Describe();
    }

    public void Read(string text) => _fall.Read(text);

    public void Reset()
    {
        _fall.Reset();
        _health = null;
        _fell = _saved = _revived = _told = Weak = false;
        _upSince = -1f;
        _putBack = 0;
    }

    /// <summary>Before damage arrives. The last hit leaves a little, the next look puts her on the ground.</summary>
    /// <returns>False: there is no damage at all.</returns>
    public bool Takes(VailActor actor, ref float damage)
    {
        if (_fall.Down || _fell)
            return false;
        if (damage <= 0f)
            return true;
        _hurtAt = Time.realtimeSinceStartup;
        var health = actor.GetHealth();
        if (health - damage >= LeftOver)
            return true;
        damage = Math.Max(0f, health - LeftOver);
        _fell = true;
        return damage > 0f;
    }

    /// <summary>Something else tried to kill her.</summary>
    public void Saved() => _saved = true;

    /// <summary>A player used the game's own way to help her up.</summary>
    public void Revived() => _revived = _fall.Down;

    public void Update(VailActor actor, float now)
    {
        if (!FindHealth(actor, now))
            return;
        _fall.NewDay(VailWorldSimulation.Instance().DaysPassed);
        if (Settings.VirginiaCanDie.Value)
        {
            SetMax(1f);
            _fell = _saved = false;
            return;
        }

        SetMax(_fall.MaxFactor);
        if (!_fall.Down && (_fell || _saved || (actor.IsDying() && _upSince < 0f)))
            GoDown(actor, now);
        _fell = _saved = false;
        if (_fall.Down)
            Lie(actor, now);
        else
            Recover(actor, now);
    }

    private void SetMax(float factor)
    {
        var wanted = VirginiaRules.MaxHealth * factor;
        var max = _health._max;
        if (Math.Abs(max - wanted) < 0.5f)
            return;
        CoreLog.Info(FormattableString.Invariant($"virginia: her full health is {wanted:0} now, it was {max:0}"));
        var share = max <= 0f ? 1f : Math.Clamp(_health._currentValue / max, 0f, 1f);
        _health.SetMax(wanted);
        // A lower limit after a fall is no wound, a higher one keeps the wound as big as it was.
        _health.SetCurrentValue(wanted > max ? share * wanted : Math.Min(_health._currentValue, wanted));
    }

    private void GoDown(VailActor actor, float now)
    {
        _fall.GoDown(now);
        _revived = _told = false;
        _putBack = 0;
        Weak = true;
        Virginia.SaveFalls(_fall.ToString());
        _health.SetCurrentValue(LeftOver);
        Orders.Told(actor, "virginia", "go down");
        actor.InterruptCurrentAction(InterruptReason.Unknown);
        actor.SetCurrentState(State.Dying, false);
        Virginia.Tell("Virginia is down. Stay next to her to help her up.");
        CoreLog.Info($"virginia: down number {_fall.FallsToday} today, state {actor.GetState()?._name}");
    }

    private void Lie(VailActor actor, float now)
    {
        var near = false;
        var place = actor.transform.position;
        foreach (var player in Virginia.Players)
            near |= !player.Dying && Vector3.Distance(player.Position, place) < HelpDistance;
        var step = _revived ? FallStep.HelpedUp : _fall.Next(now, near);
        if (near && !_told)
        {
            _told = true;
            Virginia.Tell(Virginia.Helping);
        }

        _told &= near;
        if (step == FallStep.None)
        {
            // The game heals her a little and may let her stand up, or something brought her into another state.
            if (_health._currentValue > LeftOver)
                _health.SetCurrentValue(LeftOver);
            if (actor.GetState()?._name != "Dying")
            {
                if (++_putBack <= 5)
                    CoreLog.Info($"virginia: was {actor.GetState()?._name} while down, put back ({_putBack})");
                actor.SetCurrentState(State.Dying, false);
            }

            return;
        }

        var health = _health._max * (step == FallStep.HelpedUp ? Fall.HelpedHealth : Fall.AloneHealth);
        _fall.GetUp();
        _revived = false;
        _upSince = now;
        actor.Revive();
        _revived = false; // That was ourselves.
        _health.SetCurrentValue(health);
        Virginia.Tell(step == FallStep.HelpedUp ? "Virginia is up again." : "Virginia got up by herself, but she is weak.");
    }

    private void Recover(VailActor actor, float now)
    {
        if (_upSince >= 0f && actor.GetState()?._name != "Dying")
        {
            Virginia.Note(FormattableString.Invariant($"stood up by the game after {now - _upSince:0.0} s"));
            _upSince = -1f;
        }
        else if (_upSince >= 0f && now - _upSince > StandUpTime)
        {
            CoreLog.Info("virginia: the game did not let her stand up, changing her state");
            actor.SetCurrentState(State.World, false);
            _upSince = -1f;
        }

        if (now >= _nextHeal && now - _hurtAt > HealAfter && _health._currentValue < _health._max)
        {
            _nextHeal = now + HealEvery;
            _health.SetCurrentValue(Math.Min(_health._max, _health._currentValue + _health._max * HealShare));
        }

        Weak &= _health._currentValue < _health._max * VirginiaRules.FightsAbove;
    }

    public string Describe() => FormattableString.Invariant($"{(Down ? $"down, helped {_fall.Help(Time.realtimeSinceStartup) * 100f:0} %" : Weak ? "too weak to fight" : "able to fight")}, {_fall.FallsToday} falls today");
}
