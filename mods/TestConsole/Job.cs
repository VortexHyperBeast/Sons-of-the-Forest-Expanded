namespace ExpandedTestConsole;

/// <summary>Runs one command over many frames. It ends with exactly one result.</summary>
public sealed class Job
{
    private const float CheckEvery = 0.25f;

    private readonly IEnumerator<Step> _steps;
    private Step _step;
    private float _stepEnd;
    private float _nextCheck;

    public Job(IEnumerable<Step> steps) => _steps = steps.GetEnumerator();

    public bool Finished { get; private set; }

    /// <summary>Null after a command that worked.</summary>
    public string Error { get; private set; }

    /// <summary>Stops where it is. The command still cleans up after itself.</summary>
    public void Cancel(string reason)
    {
        if (Finished)
            return;
        Finished = true;
        Error = reason;
        try
        {
            _steps.Dispose();
        }
        catch (Exception e)
        {
            Error = $"{reason}, cleaning up failed: {e}";
        }
    }

    public void Update(float now)
    {
        if (Finished || now < _nextCheck)
            return;
        _nextCheck = now + CheckEvery;
        try
        {
            if (_step != null && !_step.Done())
            {
                if (now < _stepEnd)
                    return;
                if (_step.Failure != null)
                    throw new CommandFailed(_step.Failure);
            }

            if (_steps.MoveNext())
            {
                _step = _steps.Current;
                _stepEnd = now + _step.Seconds;
                return;
            }
        }
        catch (CommandFailed e)
        {
            Error = e.Message;
        }
        catch (Exception e)
        {
            Error = e.ToString();
        }

        Finished = true;
        _steps.Dispose();
    }
}
