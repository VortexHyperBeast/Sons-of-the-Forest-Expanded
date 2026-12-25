namespace ExpandedCore;

/// <summary>One packet on the wire. Data has a piece of a message, Ack says which piece is wanted next.</summary>
public readonly record struct Frame(bool IsAck, int Session, int Number, byte Topic, bool Last, byte[] Data);

/// <summary>
/// Messages of any size over packets that may get lost, doubled or mixed up: everything arrives once and in order.
/// One Link per connection on each side. The guest picks the session number, so packets of an older visit are ignored.
/// </summary>
public sealed class Link
{
    /// <summary>The game drops packets over 2400 bytes without a word, and small ones get lost less.</summary>
    public const int MaxPiece = 900;
    public const int MaxMessage = 256 * 1024;
    private const int Window = 8;
    private const float FirstRetry = 0.5f;
    private const float SlowestRetry = 4f; // A guest who is loading the world does not answer for a while.

    private sealed class Piece
    {
        public Frame Frame;
        public float NextSend;
        public float Wait = FirstRetry;
    }

    private readonly Action<Frame> _send;
    private readonly Action<byte, byte[]> _deliver;
    private readonly Queue<Piece> _waiting = new();
    private readonly List<Piece> _sent = new();
    private readonly Dictionary<int, Frame> _early = new();
    private readonly MemoryStream _message = new();
    private int _nextNumber;
    private int _expected;

    public Link(int session, Action<Frame> send, Action<byte, byte[]> deliver)
    {
        Session = session;
        _send = send;
        _deliver = deliver;
    }

    public int Session { get; }

    /// <summary>Nothing left to send, and the other side has everything.</summary>
    public bool Idle => _sent.Count == 0 && _waiting.Count == 0;

    public int Repeats { get; private set; }

    public void Send(byte topic, byte[] data)
    {
        if (data.Length > MaxMessage)
            throw new ArgumentException($"message of {data.Length} bytes is too big");
        var from = 0;
        do
        {
            var size = Math.Min(MaxPiece, data.Length - from);
            var last = from + size == data.Length;
            _waiting.Enqueue(new Piece { Frame = new Frame(false, Session, _nextNumber++, topic, last, data.AsSpan(from, size).ToArray()) });
            from += size;
        } while (from < data.Length);
    }

    public void Update(float now)
    {
        while (_sent.Count < Window && _waiting.Count > 0)
            _sent.Add(_waiting.Dequeue());

        foreach (var piece in _sent)
        {
            if (now < piece.NextSend)
                continue;
            if (piece.NextSend > 0)
            {
                Repeats++;
                piece.Wait = Math.Min(piece.Wait * 2, SlowestRetry);
            }

            piece.NextSend = now + piece.Wait;
            _send(piece.Frame);
        }
    }

    public void Receive(Frame frame)
    {
        if (frame.Session != Session)
            return;
        if (frame.IsAck)
        {
            _sent.RemoveAll(p => p.Frame.Number < frame.Number);
            return;
        }

        // Too far ahead cannot happen with an honest sender.
        if (frame.Number >= _expected + Window || frame.Data.Length > MaxPiece)
            return;
        if (frame.Number >= _expected)
            _early[frame.Number] = frame;

        while (_early.Remove(_expected, out var next))
        {
            _expected++;
            Take(next);
        }

        // Also for doubles: the first answer may have been lost.
        _send(new Frame(true, Session, _expected, 0, false, Array.Empty<byte>()));
    }

    private void Take(Frame frame)
    {
        if (_message.Length + frame.Data.Length <= MaxMessage)
            _message.Write(frame.Data);
        if (!frame.Last)
            return;
        var data = _message.ToArray();
        _message.SetLength(0);
        _deliver(frame.Topic, data);
    }
}
