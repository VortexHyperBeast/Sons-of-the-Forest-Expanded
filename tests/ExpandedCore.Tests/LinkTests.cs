using System.Text;
using Xunit;

namespace ExpandedCore.Tests;

public class LinkTests
{
    /// <summary>Two links with a line between them that loses, doubles and mixes up packets.</summary>
    private sealed class Pair
    {
        private readonly Random _random;
        private readonly double _loss;
        private readonly List<(Link To, Frame Frame)> _line = new();
        public readonly List<string> AtHost = new();
        public readonly List<string> AtGuest = new();
        public readonly List<byte[]> RawAtGuest = new();
        public readonly Link Host;
        public readonly Link Guest;
        public float Now = 1f;

        public Pair(int seed, double loss)
        {
            (_random, _loss) = (new Random(seed), loss);
            Host = new Link(7, f => Put(Guest, f), (t, d) => AtHost.Add($"{t}:{Encoding.UTF8.GetString(d)}"));
            Guest = new Link(7, f => Put(Host, f), (t, d) =>
            {
                RawAtGuest.Add(d);
                AtGuest.Add($"{t}:{Encoding.UTF8.GetString(d)}");
            });
        }

        private void Put(Link to, Frame frame)
        {
            Assert.True(frame.Data.Length <= Link.MaxPiece);
            if (_random.NextDouble() < _loss)
                return;
            _line.Add((to, frame));
            if (_random.NextDouble() < _loss)
                _line.Add((to, frame));
        }

        public void Run(float seconds)
        {
            for (var end = Now + seconds; Now < end && !(Host.Idle && Guest.Idle && _line.Count == 0); Now += 0.05f)
            {
                Host.Update(Now);
                Guest.Update(Now);
                var arriving = _line.OrderBy(_ => _random.Next()).ToList();
                _line.Clear(); // Answers go on the line while these arrive.
                foreach (var (to, frame) in arriving)
                    to.Receive(frame);
            }
        }
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(2, 0.3)]
    [InlineData(3, 0.7)]
    public void Everything_arrives_once_and_in_order(int seed, double loss)
    {
        var pair = new Pair(seed, loss);
        var big = new string('x', 20_000);
        var fromHost = Enumerable.Range(0, 40).Select(i => i % 10 == 3 ? big + i : $"message {i}").ToList();
        foreach (var text in fromHost)
            pair.Host.Send(5, Encoding.UTF8.GetBytes(text));
        pair.Guest.Send(1, Encoding.UTF8.GetBytes("hello"));
        pair.Guest.Send(2, Array.Empty<byte>());
        pair.Run(3000);
        Assert.Equal(fromHost.Select(t => $"5:{t}"), pair.AtGuest);
        Assert.Equal(new[] { "1:hello", "2:" }, pair.AtHost);
        Assert.True(pair.Host.Idle && pair.Guest.Idle);
    }

    [Fact]
    public void Works_after_the_other_side_was_silent_for_minutes()
    {
        var sent = new List<Frame>();
        var link = new Link(1, sent.Add, (_, _) => { });
        link.Send(1, new byte[] { 1 });
        for (var now = 1f; now < 300; now += 0.1f)
            link.Update(now);
        Assert.InRange(sent.Count, 60, 100); // Repeats slow down, but never stop.
        link.Receive(new Frame(true, 1, 1, 0, false, Array.Empty<byte>()));
        Assert.True(link.Idle);
    }

    [Fact]
    public void Ignores_an_older_visit_and_nonsense()
    {
        var got = 0;
        var link = new Link(2, _ => { }, (_, _) => got++);
        link.Receive(new Frame(false, 1, 0, 1, true, new byte[1]));
        link.Receive(new Frame(false, 2, 500, 1, true, new byte[1]));
        link.Receive(new Frame(false, 2, 0, 1, true, new byte[Link.MaxPiece + 1]));
        link.Receive(new Frame(false, 2, -4, 1, true, new byte[1]));
        Assert.Equal(0, got);
    }

    [Fact]
    public void Who_joins_late_gets_the_whole_state_and_then_the_changes()
    {
        var pair = new Pair(4, 0.4);
        var host = new SharedState();
        host.Set("settings", "a=1");
        host.Set("tribes", new string('t', 5000));
        // The guest joins now.
        foreach (var (name, value) in host.Values)
            pair.Host.Send(3, SharedState.Pack(name, value));
        host.Published += (name, value) => pair.Host.Send(3, SharedState.Pack(name, value));
        host.Set("settings", "a=2");
        host.Set("settings", "a=2");
        pair.Run(500);
        Assert.Equal(3, pair.RawAtGuest.Count);

        var guest = new SharedState();
        foreach (var data in pair.RawAtGuest)
        {
            var parts = SharedState.Unpack(data, 2);
            guest.Apply(parts[0], parts[1]);
        }

        Assert.Equal(host.Values, guest.Values);
        Assert.Equal("a=2", guest.Get("settings"));
    }
}
