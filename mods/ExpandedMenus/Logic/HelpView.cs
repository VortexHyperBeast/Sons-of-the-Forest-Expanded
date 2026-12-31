namespace ExpandedMenus;

/// <summary>The rows of Expanded Core ("group" name / "entry" title, text / "button" what, key, gamepad), sorted for the page.</summary>
public sealed class HelpView
{
    public sealed record Button(string What, string Key, string Pad);

    public sealed class Entry
    {
        public string Title, Text;
        public readonly List<Button> Buttons = new();
    }

    public sealed class Group
    {
        public string Name;
        /// <summary>Without a title: only a list of buttons.</summary>
        public readonly List<Entry> Entries = new();
    }

    public List<Group> Groups { get; } = new();

    public static HelpView Read(IEnumerable<string[]> rows)
    {
        var view = new HelpView();
        foreach (var row in rows)
        {
            switch (row[0])
            {
                case "group":
                    view.Groups.Add(new Group { Name = row[1] });
                    break;
                case "entry" when view.Groups.Count > 0:
                    view.Groups[^1].Entries.Add(new Entry { Title = row[1], Text = row[2] });
                    break;
                case "button" when view.Groups.Count > 0:
                    var entries = view.Groups[^1].Entries;
                    if (entries.Count == 0)
                        entries.Add(new Entry());
                    entries[^1].Buttons.Add(new Button(row[1], row[2], row[3]));
                    break;
            }
        }

        return view;
    }

    /// <summary>The group chosen after stepping, round and round.</summary>
    public int Step(int from, int by) => Groups.Count == 0 ? 0 : ((from + by) % Groups.Count + Groups.Count) % Groups.Count;
}

/// <summary>How far the text is scrolled, in units of the screen, following its goal softly.</summary>
public sealed class Scrolling
{
    public float At { get; private set; }
    public float Goal { get; private set; }
    public float Most { get; private set; }

    public void Fit(float content, float view)
    {
        Most = Math.Max(0f, content - view);
        Goal = Math.Clamp(Goal, 0f, Most);
        At = Math.Clamp(At, 0f, Most);
    }

    public void By(float distance) => Goal = Math.Clamp(Goal + distance, 0f, Most);

    public void ToTop() => At = Goal = 0f;

    /// <returns>False once it stands still.</returns>
    public bool Move(float seconds)
    {
        if (At == Goal)
            return false;
        At += (Goal - At) * (1f - (float)Math.Exp(-18f * Math.Min(seconds, 0.1f)));
        if (Math.Abs(Goal - At) < 0.3f)
            At = Goal;
        return true;
    }
}
