namespace ExpandedCore;

/// <summary>What a text means, worked out only when it is another text than last time. For settings that are asked in every frame.</summary>
public sealed class Remembered<T>
{
    private readonly Func<string, T> _read;
    private string _text;
    private T _value;
    private bool _known;

    public Remembered(Func<string, T> read) => _read = read;

    public T Of(string text)
    {
        if (_known && _text == text)
            return _value;
        (_value, _text, _known) = (_read(text), text, true);
        return _value;
    }
}
