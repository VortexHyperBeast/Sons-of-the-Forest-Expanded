using System.Numerics;

namespace ExpandedCore;

/// <summary>For tests: says in numbers whether a bear moves smoothly, from where it and its paws were in every frame.</summary>
public static class BearFilm
{
    public struct Shot
    {
        public float Seconds; // Since the one before.
        public Vector3 Place;
        public Vector3[] Paws;
        public string Does;
    }

    private const float Moves = 0.5f; // m/s, slower ones stand or turn round.

    public static (bool Good, string Text) Judge(IReadOnlyList<Shot> shots)
    {
        var (speeds, slides) = (new List<float>(), new List<float>());
        var (jerks, changes, longest) = (0, 0, 0f);
        for (var i = 1; i < shots.Count; i++)
        {
            var (now, before) = (shots[i], shots[i - 1]);
            if (now.Seconds <= 0f)
                continue;
            longest = Math.Max(longest, now.Seconds);
            changes += now.Does == before.Does ? 0 : 1;
            var speed = Flat(now.Place - before.Place) / now.Seconds;
            if (speed < Moves)
                continue;
            speeds.Add(speed);
            // A frame in which it hardly moves or leaps between two in which it walks.
            if (i > 1 && shots[i - 1].Seconds > 0f && Flat(before.Place - shots[i - 2].Place) / before.Seconds is var last && last > Moves && Math.Abs(speed - last) > 0.35f * Math.Max(speed, last))
                jerks++;
            var lowest = 0;
            for (var p = 1; p < now.Paws.Length; p++)
            {
                if (now.Paws[p].Y < now.Paws[lowest].Y)
                    lowest = p;
            }

            slides.Add(Flat(now.Paws[lowest] - before.Paws[lowest]) / now.Seconds);
        }

        if (speeds.Count < 60)
            return (false, $"it moved in only {speeds.Count} of {shots.Count} frames");
        var (middle, slide, part) = (Middle(speeds), Middle(slides), jerks / (float)speeds.Count);
        var good = slide < 0.35f * middle && part < 0.05f;
        return (good, FormattableString.Invariant($"{speeds.Count} frames at {middle:0.0} m/s, the paw on the ground slides {slide:0.00} m/s, uneven frames {part * 100f:0.0} %, {changes} changes of movement, longest frame {longest * 1000f:0} ms, {string.Join(" ", shots.Select(s => s.Does).Distinct().Take(8))}"));
    }

    private static float Flat(Vector3 way) => new Vector2(way.X, way.Z).Length();

    private static float Middle(List<float> numbers) => numbers.OrderBy(n => n).ElementAt(numbers.Count / 2);
}
