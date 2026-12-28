namespace ExpandedCore;

public enum SaveState
{
    /// <summary>Asked, no answer yet.</summary>
    Asked,

    /// <summary>Cannot save this moment, <see cref="SaveMember.Why"/> says what it is waiting for.</summary>
    Waiting,
    Saved,
    Failed,
}

public sealed class SaveMember
{
    public string Who = "", Name = "", Why = "";
    public SaveState State;
    public int Asked;
    public float Since;
}

/// <summary>
/// One save for everybody, as the host sees it: who was asked, who is done, and who has to be asked again. Times are in seconds.
/// </summary>
public sealed class SaveRound
{
    /// <summary>Longer than a guest waits for a good moment and tries by itself.</summary>
    public const float LongestAnswer = 90f;
    public const float AskAgainAfter = 15f;
    public const float TellAfter = 6f;
    public const int MostAsks = 2;
    public const int LongestName = 24;

    private readonly List<SaveMember> _members = new();
    private readonly float _begun;
    private bool _toldWaiting;

    public SaveRound(int number, float now)
    {
        Number = number;
        _begun = now;
    }

    public int Number { get; }
    public IReadOnlyList<SaveMember> Members => _members;
    public int SavedCount => _members.Count(m => m.State == SaveState.Saved);

    /// <summary>Everybody saved, or was asked often enough.</summary>
    public bool Done => _members.All(m => m.State == SaveState.Saved || m.State == SaveState.Failed && m.Asked >= MostAsks);

    public void Add(string who, string name, float now, SaveState state = SaveState.Asked) =>
        _members.Add(new SaveMember { Who = who, Name = CleanName(name), State = state, Asked = 1, Since = now });

    /// <summary>False when the answer changes nothing, such as one that comes twice.</summary>
    public bool Hear(string who, SaveState state, string why, float now)
    {
        var member = _members.FirstOrDefault(m => m.Who == who);
        if (member == null || member.State == SaveState.Saved || state == SaveState.Asked)
            return false;
        if (state == SaveState.Waiting && member.State != SaveState.Asked && member.State != SaveState.Waiting)
            return false;
        (member.State, member.Why, member.Since) = (state, CleanWhy(why), now);
        return true;
    }

    /// <summary>Whoever leaves in the middle of it was not saved by this round. The others go on.</summary>
    public void Left(string who, float now)
    {
        var member = _members.FirstOrDefault(m => m.Who == who);
        if (member == null || member.State == SaveState.Saved)
            return;
        (member.State, member.Why, member.Asked, member.Since) = (SaveState.Failed, "left the game", MostAsks, now);
    }

    /// <summary>Those who have to be asked again now.</summary>
    public List<string> Update(float now)
    {
        var again = new List<string>();
        foreach (var member in _members)
        {
            if (member.State is SaveState.Asked or SaveState.Waiting && now - member.Since >= LongestAnswer)
                (member.State, member.Why, member.Since) = (SaveState.Failed, "no answer", now);
            if (member.State != SaveState.Failed || member.Asked >= MostAsks || now - member.Since < AskAgainAfter)
                continue;
            member.Asked++;
            (member.State, member.Since) = (SaveState.Asked, now);
            again.Add(member.Who);
        }

        return again;
    }

    /// <summary>Once, when it takes so long that players wonder.</summary>
    public bool TellWaiting(float now)
    {
        if (_toldWaiting || Done || now - _begun < TellAfter)
            return false;
        return _toldWaiting = true;
    }

    /// <summary>"3/3 saved", or who is missing and why.</summary>
    public string Text()
    {
        var text = $"{SavedCount}/{_members.Count} saved";
        var waiting = _members.Where(m => m.State is SaveState.Asked or SaveState.Waiting || m.State == SaveState.Failed && m.Asked < MostAsks).ToList();
        var failed = _members.Where(m => m.State == SaveState.Failed && m.Asked >= MostAsks).ToList();
        if (waiting.Count > 0)
            text += $". Waiting for {Names(waiting)}";
        if (failed.Count > 0)
            text += $". NOT saved: {Names(failed)}";
        return text;
    }

    private static string Names(IEnumerable<SaveMember> members) => string.Join(", ", members.Select(m => m.Why == "" ? m.Name : $"{m.Name} ({m.Why})"));

    /// <summary>For the log: no names of players.</summary>
    public string Describe() => string.Join(", ", _members.Select(m => $"{m.Who} {m.State}{(m.Why == "" ? "" : $" ({m.Why})")}, asked {m.Asked}x"));

    /// <summary>Names come from other players: no signs that would change how the text looks, and not too long.</summary>
    public static string CleanName(string name)
    {
        var clean = Clean(name, LongestName);
        return clean == "" ? "a player" : clean;
    }

    private static string CleanWhy(string why) => Clean(why, 60);

    private static string Clean(string text, int most)
    {
        var clean = new string((text ?? "").Where(c => !char.IsControl(c) && c is not ('<' or '>' or '|')).ToArray()).Trim();
        return clean.Length <= most ? clean : clean[..most].TrimEnd();
    }
}

/// <summary>What host and guests say to each other about saving, as text.</summary>
public static class SaveTalk
{
    public static string Go(int number) => $"go|{number}";
    public static string Answer(int number, SaveState state, string why) => $"answer|{number}|{(int)state}|{(why ?? "").Replace('|', '/')}";
    public static string Name(string name) => $"name|{SaveRound.CleanName(name)}";
    public const string Wish = "wish";

    /// <summary>The number of the round, null when it is something else.</summary>
    public static int? Asked(string text) => text.Split('|') is ["go", var number] && int.TryParse(number, out var n) ? n : null;

    public static (int Number, SaveState State, string Why)? Answered(string text) =>
        text.Split('|') is ["answer", var number, var state, var why] && int.TryParse(number, out var n) && int.TryParse(state, out var s) && Enum.IsDefined((SaveState)s)
            ? (n, (SaveState)s, why)
            : null;

    public static string Named(string text) => text.StartsWith("name|") ? SaveRound.CleanName(text[5..]) : null;
}

/// <summary>
/// Which save slot belongs to which world for saves that a guest asked for. They have a slot of their own: the host's own saves are never written over.
/// </summary>
public sealed class SharedSlots
{
    private readonly string _file;
    private readonly Dictionary<string, int> _slots = new();

    public SharedSlots(string file)
    {
        _file = file;
        if (!File.Exists(file))
            return;
        foreach (var line in File.ReadAllLines(file))
        {
            if (line.Split(' ', StringSplitOptions.RemoveEmptyEntries) is [var world, var slot] && int.TryParse(slot, out var id) && id > 0)
                _slots[world] = id;
        }
    }

    /// <summary>0 when there is none.</summary>
    public int Of(string world) => _slots.GetValueOrDefault(world ?? "");

    public void Set(string world, int slot)
    {
        if (string.IsNullOrWhiteSpace(world) || world.Any(char.IsWhiteSpace))
            throw new ArgumentException("a world needs a name of one word");
        _slots[world] = slot;
        File.WriteAllLines(_file, _slots.Select(s => $"{s.Key} {s.Value}"));
    }

    public const string Mark = " (shared)";

    public static string NameFor(string own) => own.EndsWith(Mark) ? own : own + Mark;
}
