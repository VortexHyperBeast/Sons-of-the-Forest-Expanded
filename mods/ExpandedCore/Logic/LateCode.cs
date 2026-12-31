using System.Diagnostics.Tracing;

namespace ExpandedCore;

/// <summary>
/// Notes which methods .NET compiles while the game runs, so that a test round names what <see cref="IlCalls"/> missed.
/// Only for tests: `core costreset` begins it, a player's game never does.
/// </summary>
public sealed class LateCode : EventListener
{
    private const string Runtime = "Microsoft-Windows-DotNETRuntime";
    private const EventKeywords Compiling = (EventKeywords)0x10;
    private const int Most = 400;

    private readonly long _thread;
    private readonly List<string> _names = new();

    /// <param name="thread">The number Windows gives the thread to look at, 0 = all of them.</param>
    public LateCode(long thread = 0)
    {
        _thread = thread;
        // The base class tells about the sources before this constructor runs, so the number was not known then.
        foreach (var source in EventSource.GetSources())
            Watch(source);
    }

    protected override void OnEventSourceCreated(EventSource source) => Watch(source);

    private void Watch(EventSource source)
    {
        if (source.Name == Runtime)
            EnableEvents(source, EventLevel.Verbose, Compiling);
    }

    protected override void OnEventWritten(EventWrittenEventArgs written)
    {
        // Comes some 0.1 s later and on another thread.
        if (_names == null || written.EventName?.StartsWith("MethodLoadVerbose") != true || (_thread != 0 && written.OSThreadId != _thread) || written.Payload is not { Count: >= 9 } values)
            return;
        // Compiled again in the background, because it is used often.
        if (Convert.ToUInt32(values[5]) >> 7 is var kind && (kind & 7) is 4 or 5)
            return;
        lock (_names)
        {
            if (_names.Count < Most)
                _names.Add($"{Short($"{values[6]}")}.{values[7]}");
        }
    }

    /// <summary>What was compiled since the last call.</summary>
    public List<string> Take()
    {
        lock (_names)
        {
            var names = _names.ToList();
            _names.Clear();
            return names;
        }
    }

    /// <summary>"System.Linq.Enumerable" as "Enumerable", also within a list of types.</summary>
    private static string Short(string type) => System.Text.RegularExpressions.Regex.Replace(type, @"[\w]+\.", "");
}
