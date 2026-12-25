namespace ExpandedCore;

/// <summary>Switches a feature off when it keeps failing, so that one bug does not ruin the game.</summary>
public sealed class SafeMode
{
    public const int MaxErrors = 5;
    private const float Within = 60f;

    private readonly Queue<float> _errors = new();

    public bool Off { get; private set; }

    /// <summary>True if this error was the one too many.</summary>
    public bool Error(float now)
    {
        _errors.Enqueue(now);
        while (now - _errors.Peek() > Within)
            _errors.Dequeue();
        if (Off || _errors.Count < MaxErrors)
            return false;
        return Off = true;
    }

    public void Reset()
    {
        Off = false;
        _errors.Clear();
    }
}
