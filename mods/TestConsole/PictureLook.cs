namespace ExpandedTestConsole;

/// <summary>What a picture through the goggles shows, by its colors: a PASS that somebody was marked says nothing about what the player sees.</summary>
public sealed class PictureLook
{
    // Without the dark edge and the game's own signs in the corners.
    private const float From = 0.15f;
    private const float To = 0.85f;
    private const int Bright = 185;
    private const int Same = 6;

    public int Points { get; private set; }
    public int Orange { get; private set; }
    public int Blue { get; private set; }
    public int Yellow { get; private set; }

    /// <summary>How much of it is one and the same bright color, 0 to 1: more than half, and nothing can be seen any more.</summary>
    public float WashedOut { get; private set; }

    /// <param name="at">The color of a point, 0 to 255 each.</param>
    public static PictureLook Of(int width, int height, Func<int, int, (int Red, int Green, int Blue)> at)
    {
        var look = new PictureLook();
        var greens = new int[256];
        for (var y = (int)(height * From); y < height * To; y += 2)
        for (var x = (int)(width * From); x < width * To; x += 2)
        {
            var (red, green, blue) = at(x, y);
            look.Points++;
            greens[green]++;
            if (red >= 110 && red > green + 30 && red > blue + 50)
                look.Orange++;
            else if (blue >= 90 && blue > red + 40 && blue > green + 12)
                look.Blue++;
            else if (red >= 80 && red > blue + 40 && Math.Abs(red - green) <= 30)
                look.Yellow++;
        }

        for (var green = Bright; green <= 255 - Same; green++)
            look.WashedOut = Math.Max(look.WashedOut, greens.Skip(green).Take(Same).Sum() / (float)Math.Max(1, look.Points));
        return look;
    }

    public int Count(string who) => who switch { "enemy" => Orange, "friend" => Blue, "animal" => Yellow, _ => throw new CommandFailed("enemy, friend, animal or nobody") };

    public override string ToString() => FormattableString.Invariant($"{Orange} orange, {Blue} blue, {Yellow} yellow of {Points} points, {WashedOut * 100:0} % one bright area");
}
