using System.Globalization;

namespace ExpandedTestConsole;

/// <summary>One look at a character. Text the PC does not know is "?", a number it does not know is -1.</summary>
/// <param name="Pose">The animation, the only thing a guest knows of an action.</param>
/// <param name="Players">Metres to each player, in the order of <see cref="Trail.PlayerNames"/>; -1 when he is not here.</param>
public sealed record Sight(float Time, float X, float Y, float Z, float[] Players, string State, string Action, string Target, float Fear, float Anger, float Health, string Order, string Pose = "?");

/// <summary>
/// What one character did, look by look, and whether that fits what a test expects. Needs nothing of the game.
/// Everything is judged by where he really was, never by what he was told.
/// </summary>
public sealed class Trail
{
    public const float LineEvery = 5f;
    /// <summary>Slower than this is standing: small steps to the side are no going away.</summary>
    public const float Walks = 0.6f;
    /// <summary>So far he may go back for a moment without it being another direction.</summary>
    private const float Wobble = 1.5f;
    /// <summary>Longer without a look, and nothing is known about the time between.</summary>
    private const float Blind = 1.5f;
    private const float FeelingStep = 10f;
    /// <summary>Metres per second, two who run towards each other.</summary>
    private const float Fastest = 20f;
    private const int MostLooks = 12000;

    private readonly List<Sight> _looks = new();
    private int _from;
    private Sight _told;

    public Trail(string name, params string[] players) => (Name, PlayerNames) = (name, players);

    public string Name { get; }
    public string[] PlayerNames { get; }
    /// <summary>Null while he is here, else since when he is not.</summary>
    public float? Lost { get; private set; }
    public bool Died { get; private set; }
    public Sight Last => _looks.Count == 0 ? null : _looks[^1];
    private IReadOnlyList<Sight> Since => _looks.Skip(_from).ToList();

    /// <summary>What happened before does not count for the checks any more.</summary>
    public void Mark() => _from = Math.Max(0, _looks.Count - 1);

    /// <returns>A line for the log when something is new or it is time again, else null.</returns>
    public string Add(Sight sight)
    {
        var before = Last;
        if (_looks.Count >= MostLooks)
        {
            _looks.RemoveRange(0, MostLooks / 2);
            _from = Math.Max(0, _from - MostLooks / 2);
        }

        _looks.Add(sight);
        var back = Lost != null;
        Lost = null;
        var news = new List<string>();
        if (_told == null)
            news.Add("first look");
        else if (back)
            news.Add("back");
        if (before != null)
        {
            void Changed(string what, string old, string now)
            {
                if (old != now)
                    news.Add($"{what} {old} -> {now}");
            }

            Changed("state", before.State, sight.State);
            Changed("action", before.Action, sight.Action);
            Changed("target", before.Target, sight.Target);
            if (before.Order != sight.Order)
                news.Add($"mod told: {sight.Order}");
            // -1 is "not known", no change.
            bool Moved(float old, float now, float step) => old >= 0f && now >= 0f && Math.Abs(old - now) >= step;
            if (Moved(before.Health, sight.Health, 1f))
                news.Add($"health {N(before.Health)} -> {N(sight.Health)}");
            if (Moved(_told.Fear, sight.Fear, FeelingStep))
                news.Add($"fear {N(_told.Fear)} -> {N(sight.Fear)}");
            if (Moved(_told.Anger, sight.Anger, FeelingStep))
                news.Add($"anger {N(_told.Anger)} -> {N(sight.Anger)}");
        }

        if (news.Count == 0 && sight.Time - _told.Time < LineEvery)
            return null;
        _told = sight;
        return $"{Name}: {Describe(sight)}{(news.Count == 0 ? "" : $" | {string.Join(", ", news)}")}";
    }

    /// <returns>A line for the log the first time, else null.</returns>
    public string Gone(float time, bool died)
    {
        if (Lost != null && (Died || !died))
            return null;
        Lost ??= time;
        Died |= died;
        return $"{Name}: {(died ? "is dead" : "is not here any more")}";
    }

    public string Describe(Sight s) =>
        $"at {N(s.X)} {N(s.Y)} {N(s.Z)}, {string.Join(", ", PlayerNames.Select((p, i) => $"{p} {Metres(s.Players[i])}"))}, {s.State}, does \"{s.Action}\", looks like \"{s.Pose}\", target {s.Target}, " +
        $"fear {Known(s.Fear)}, anger {Known(s.Anger)}, health {Known(s.Health)}, last told: {s.Order}";

    // ---- the summary ----

    public string Summary()
    {
        var looks = Since;
        if (looks.Count == 0)
            return $"{Name}: never seen";
        var (first, last) = (looks[0], looks[^1]);
        var way = 0f;
        for (var i = 1; i < looks.Count; i++)
            way += Apart(looks[i - 1], looks[i]);
        var players = PlayerNames.Select((name, i) =>
        {
            var known = looks.Where(l => l.Players[i] >= 0f).Select(l => l.Players[i]).ToList();
            if (known.Count == 0)
                return $"{name} not here";
            var change = known[^1] - known[0];
            return $"{(Math.Abs(change) < Wobble ? "as far as before from" : change > 0f ? "away from" : "towards")} {name} ({N(known[0])} -> {N(known[^1])} m, nearest {N(known.Min())}, furthest {N(known.Max())})";
        });
        return $"{Name}: {N(last.Time - first.Time)} s, walked {N(way)} m, ended {N(Apart(first, last))} m from the start, {string.Join(", ", players)}; " +
               $"states: {InOrder(looks, l => l.State)}; actions: {InOrder(looks, l => l.Action)}; looked like: {InOrder(looks, l => l.Pose)}; told: {InOrder(looks, l => l.Order)}{(Died ? "; died" : Lost != null ? "; not here any more" : "")}";
    }

    private static string InOrder(IReadOnlyList<Sight> looks, Func<Sight, string> what)
    {
        const int most = 30;
        var parts = new List<(string Text, float From, float To)>();
        foreach (var look in looks)
        {
            if (parts.Count > 0 && parts[^1].Text == what(look))
            {
                parts[^1] = (parts[^1].Text, parts[^1].From, look.Time);
                continue;
            }

            if (parts.Count > 0)
                parts[^1] = (parts[^1].Text, parts[^1].From, look.Time);
            parts.Add((what(look), look.Time, look.Time));
        }

        var shown = parts.TakeLast(most).Select(p => $"{p.Text} {N(p.To - p.From)} s");
        return (parts.Count > most ? $"({parts.Count - most} before) " : "") + string.Join(" > ", shown);
    }

    /// <summary>How often he began an action with this in its name since the mark, and in how many seconds.</summary>
    public (int Times, float Seconds) Began(string action)
    {
        var looks = Since;
        if (looks.Count < 2)
            return (0, 0f);
        bool Fits(Sight look) => look.Action.Contains(action, StringComparison.OrdinalIgnoreCase);
        var times = 0;
        for (var i = 1; i < looks.Count; i++)
        {
            if (Fits(looks[i]) && looks[i].Action != looks[i - 1].Action)
                times++;
        }

        return (times, looks[^1].Time - looks[0].Time);
    }

    // ---- the checks ----

    /// <summary>Did it happen since the mark? The answer says what was seen, also when it is no.</summary>
    /// <param name="other">Another tracked character, when the check is about one.</param>
    public (bool Good, string Why) Check(Expectation want, Trail other = null)
    {
        var looks = Since;
        if (want.Kind == Expect.Dead)
            return (Died, Died ? "died" : "lives or was never seen dead");
        if (looks.Count == 0)
            return (false, "never seen");
        switch (want.Kind)
        {
            case Expect.Did:
                return Named(looks, l => l.Action, want.Text, "did");
            case Expect.Pose:
                return Named(looks, l => l.Pose, want.Text, "looked like");
            case Expect.State:
                return Named(looks, l => l.State, want.Text, "was in state");
            case Expect.Told:
                return Named(looks, l => l.Order, want.Text, "was told");
            case Expect.Goes:
                return Named(looks, l => l.Target, want.Text, "had the target");
            case Expect.Alive:
                return (Lost == null && !Died, Died ? "died" : Lost == null ? "lives" : "is not here any more");
        }

        var ways = Ways(looks, want, other);
        if (ways.Count == 0)
            return (false, $"the distance to {want.Whom} is not known");
        var best = -1f;
        var note = "";
        foreach (var (time, metres) in Pieces(ways).SelectMany(p => Runs(p, want)))
        {
            if (time > best)
                (best, note) = (time, metres);
        }

        var text = $"{want.Describe()}: {(best < 0f ? "never" : $"longest {N(best)} s ({note})")}, now {N(ways[^1].Metres)} m";
        return (best >= want.Seconds, text);
    }

    private static (bool, string) Named(IReadOnlyList<Sight> looks, Func<Sight, string> what, string text, string did)
    {
        var hit = looks.FirstOrDefault(l => what(l).Contains(text, StringComparison.OrdinalIgnoreCase));
        return hit != null
            ? (true, $"{did} \"{what(hit)}\" {N(hit.Time - looks[0].Time)} s after the mark")
            : (false, $"{did} only {string.Join(", ", looks.Select(what).Distinct().TakeLast(8).Select(a => $"\"{a}\""))}");
    }

    /// <summary>One look of a check: the distance it is about, and where he was himself.</summary>
    private readonly record struct Way(float Time, float Metres, Sight At);

    private List<Way> Ways(IReadOnlyList<Sight> looks, Expectation want, Trail other)
    {
        if (want.Whom == Expectation.Start)
            return looks.Select(l => new Way(l.Time, Apart(looks[0], l), l)).ToList();
        if (other != null)
        {
            var result = new List<Way>();
            var at = 0;
            foreach (var look in looks)
            {
                while (at + 1 < other._looks.Count && other._looks[at + 1].Time <= look.Time)
                    at++;
                if (at < other._looks.Count && Math.Abs(other._looks[at].Time - look.Time) < Blind)
                    result.Add(new Way(look.Time, Apart(look, other._looks[at]), look));
            }

            return result;
        }

        if (want.Whom == Expectation.AnyPlayer)
            return looks.Where(l => l.Players.Any(p => p >= 0f)).Select(l => new Way(l.Time, l.Players.Where(p => p >= 0f).Min(), l)).ToList();
        var player = Array.IndexOf(PlayerNames, want.Whom);
        return player < 0 ? new() : looks.Where(l => l.Players[player] >= 0f).Select(l => new Way(l.Time, l.Players[player], l)).ToList();
    }

    /// <summary>Cut where he was not seen for a while, and where he or the other one was put somewhere else: nobody walks that fast.</summary>
    private static List<List<Way>> Pieces(List<Way> ways)
    {
        var pieces = new List<List<Way>>();
        for (var i = 0; i < ways.Count; i++)
        {
            var time = i == 0 ? 0f : ways[i].Time - ways[i - 1].Time;
            if (i == 0 || time > Blind || Math.Abs(ways[i].Metres - ways[i - 1].Metres) > 2f + Fastest * time)
                pieces.Add(new());
            pieces[^1].Add(ways[i]);
        }

        return pieces;
    }

    /// <summary>Every stretch in which it was true: how long, and what the distance did.</summary>
    private static IEnumerable<(float Time, string Metres)> Runs(List<Way> piece, Expectation want)
    {
        string Text(int from, int to) => $"{N(piece[from].Metres)} -> {N(piece[to].Metres)} m";
        if (want.Kind is Expect.Within or Expect.Beyond)
        {
            var from = -1;
            for (var i = 0; i < piece.Count; i++)
            {
                var good = want.Kind == Expect.Within ? piece[i].Metres <= want.Metres : piece[i].Metres >= want.Metres;
                from = !good ? -1 : from < 0 ? i : from;
                if (from >= 0)
                    yield return (piece[i].Time - piece[from].Time, Text(from, i));
            }

            yield break;
        }

        var sign = want.Kind == Expect.Closer ? -1f : 1f;
        for (var from = 0; from < piece.Count; from++)
        {
            var furthest = piece[from].Metres * sign;
            var end = -1;
            for (var i = from + 1; i < piece.Count; i++)
            {
                var now = piece[i].Metres * sign;
                if (now < furthest - Wobble)
                    break;
                furthest = Math.Max(furthest, now);
                // Fast enough on average, and still at it: who stood still for the last seconds stopped before.
                var time = piece[i].Time - piece[from].Time;
                if (now - piece[from].Metres * sign >= Walks * time && Gained(piece, i, sign) > 0f &&
                    // The player may be the one who runs.
                    Apart(piece[from].At, piece[i].At) >= (now - piece[from].Metres * sign) / 2f)
                    end = i;
                if (time > want.Seconds + 1f && end >= 0)
                    break;
            }

            if (end < 0)
                continue;
            yield return (piece[end].Time - piece[from].Time, Text(from, end));
            if (piece[end].Time - piece[from].Time >= want.Seconds)
                yield break;
        }
    }

    /// <summary>In the last second and a half.</summary>
    private static float Gained(List<Way> piece, int at, float sign)
    {
        var before = at;
        while (before > 0 && piece[at].Time - piece[before].Time < 1.5f)
            before--;
        return (piece[at].Metres - piece[before].Metres) * sign;
    }

    private static float Apart(Sight a, Sight b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y) + (a.Z - b.Z) * (a.Z - b.Z));

    internal static string N(float value) => value.ToString("0.#", CultureInfo.InvariantCulture);
    private static string Known(float value) => value < 0f ? "?" : N(value);
    private static string Metres(float value) => value < 0f ? "not here" : $"{N(value)} m";
}

public enum Expect
{
    Away,
    Closer,
    Within,
    Beyond,
    Did,
    Pose,
    State,
    Told,
    Goes,
    Dead,
    Alive,
}

/// <summary>"away me for 5 in 30": what must have happened since the mark, and how long the check waits for it.</summary>
/// <param name="Whom">A player, "player" for the nearest one, "start" or the name of a tracked character.</param>
public sealed record Expectation(Expect Kind, string Whom, float Metres, string Text, float Seconds, float Wait)
{
    public const string AnyPlayer = "player";
    public const string Start = "start";
    public const string Help = "track check NAME away me for 5, closer partner for 3, within 10 start for 10, beyond 30 player, did flee, pose run, state combat, told flee, goes me, dead or alive; NAME also any or all; \"in 30\" behind it waits longer";

    public static Expectation Parse(string[] words)
    {
        var rest = words.ToList();
        var wait = Take(rest, "in", 20f);
        var seconds = Take(rest, "for", 0f);
        if (rest.Count == 0 || !Enum.TryParse<Expect>(rest[0], true, out var kind) || !Enum.IsDefined(kind) || char.IsDigit(rest[0][0]))
            throw new CommandFailed(Help);
        rest.RemoveAt(0);
        switch (kind)
        {
            case Expect.Dead or Expect.Alive when rest.Count == 0:
                return new(kind, "", 0f, "", 0f, wait);
            case Expect.Away or Expect.Closer when rest.Count == 1:
                return new(kind, rest[0], 0f, "", seconds > 0f ? seconds : 3f, wait);
            case Expect.Within or Expect.Beyond when rest.Count == 2 && Number(rest[0], out var metres) && metres > 0f:
                return new(kind, rest[1], metres, "", seconds, wait);
            case Expect.Did or Expect.Pose or Expect.State or Expect.Told or Expect.Goes when rest.Count > 0:
                return new(kind, "", 0f, string.Join(' ', rest), 0f, wait);
            default:
                throw new CommandFailed(Help);
        }
    }

    public string Describe() => $"{Kind.ToString().ToLowerInvariant()} {(Metres > 0f ? $"{Trail.N(Metres)} m of " : "")}{Whom} for {Trail.N(Seconds)} s";

    private static float Take(List<string> words, string word, float otherwise)
    {
        var at = words.Count - 2;
        if (at < 0 || !words[at].Equals(word, StringComparison.OrdinalIgnoreCase) || !Number(words[at + 1], out var value) || value is < 0f or > 600f)
            return otherwise;
        words.RemoveRange(at, 2);
        return value;
    }

    private static bool Number(string text, out float value) => float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
}
