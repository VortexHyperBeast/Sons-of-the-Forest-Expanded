namespace ExpandedCore;

/// <summary>A wooden crate made of boards. Metres, x to the side, y up from its floor, z along.</summary>
public static class CrateShape
{
    /// <summary>Building steps per crate: each needs one stick.</summary>
    public const int Pieces = 8;

    private const float Thick = 0.03f;
    private const float Gap = 0.02f;

    public readonly record struct Board(float X, float Y, float Z, float Wide, float High, float Long);

    /// <summary>The boards, step by step: every step adds one half of a wall, the first ones bring the floor and the last ones the lid.</summary>
    public static IReadOnlyList<IReadOnlyList<Board>> Build(float wide, float high, float length)
    {
        var steps = Enumerable.Range(0, Pieces).Select(_ => new List<Board>()).ToList();
        var half = high / 2f;
        for (var step = 0; step < Pieces; step++)
        {
            var (wall, upper) = (step % 4, step >= 4);
            var y = (upper ? half : 0f) + half / 2f;
            var side = wall % 2 == 0 ? -1f : 1f;
            steps[step].Add(wall < 2
                ? new Board(side * (wide - Thick) / 2f, y, 0f, Thick, half - Gap, length)
                : new Board(0f, y, side * (length - Thick) / 2f, wide - 2f * Thick, half - Gap, Thick));
            // Posts in the corners, outside, so that it does not look like a plain box.
            if (!upper)
                steps[step].Add(new Board((wall < 2 ? -1f : 1f) * wide / 2f, high / 2f, side * (length / 2f - 0.05f), Thick, high, 0.08f));
        }

        for (var i = 0; i < 4; i++)
        {
            var x = (i - 1.5f) * wide / 4f;
            steps[i].Add(new Board(x, Thick / 2f, 0f, wide / 4f - Gap, Thick, length - 2f * Thick));
            steps[4 + i].Add(new Board(x, high + Thick / 2f, 0f, wide / 4f - Gap, Thick, length + 0.04f));
        }

        return steps;
    }

    public static IEnumerable<Board> All(float wide, float high, float length) => Build(wide, high, length).SelectMany(s => s);

    /// <summary>Where a log of a stack lies: rows one on top of the other, every second one moved by half a log.</summary>
    public static (float X, float Y) LogAt(int number, int perRow, float thick)
    {
        var row = 0;
        var inRow = perRow;
        while (number >= inRow)
        {
            number -= inRow;
            row++;
            inRow = Math.Max(1, perRow - row);
        }

        return ((number - (inRow - 1) / 2f) * thick, (row * 0.87f + 0.5f) * thick);
    }
}
