namespace ExpandedProof;

/// <summary>Sends numbered messages one by one and repeats each until the other side confirms it.</summary>
public sealed class Delivery
{
    public const int Total = 20;
    private const float RetryAfter = 1f;
    private const int MaxTries = 60;

    private readonly Action<int> _send;
    private float _nextSend;
    private int _tries;

    public Delivery(Action<int> send) => _send = send;

    public int Confirmed { get; private set; }
    public int Repeats { get; private set; }
    public bool Done => Confirmed == Total;
    public bool Failed { get; private set; }

    public void Update(float now)
    {
        if (Done || Failed || now < _nextSend)
            return;
        if (_tries == MaxTries)
        {
            Failed = true;
            return;
        }

        if (_tries++ > 0)
            Repeats++;
        _nextSend = now + RetryAfter;
        _send(Confirmed + 1);
    }

    /// <summary>True if this was the message being waited for; late doubles are ignored.</summary>
    public bool Confirm(int number)
    {
        if (Done || Failed || _tries == 0 || number != Confirmed + 1)
            return false;
        Confirmed++;
        _tries = 0;
        _nextSend = 0;
        return true;
    }
}
