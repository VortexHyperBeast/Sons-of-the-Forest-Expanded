namespace ExpandedMenus;

/// <summary>What the picture of a character is put together from: the game's own parts, by the numbers it loads them with itself.</summary>
public static class Bodies
{
    /// <summary>The jacket everybody starts with (clothing piece TacticalJacket).</summary>
    public const string Jacket = "c84bc6d4586c5f04b9eabc8d26ad54fe";

    /// <summary>The heads in the order of the game's own list (PlayerRace.Race), as in its eight PlayerRace files.</summary>
    private static readonly string[] Heads =
    {
        "c6b5d71936b7773418409c28fbedc0a4", "091aa8cb2ce206441b1ff4d1a3c02ab9", "c60e9927531d33745b61950677621768", "a90a307a8c0607c40b68d376074715df",
        "ff992ec27e7740142a305730e65ec46a", "c67c50b0bbf49e244bb0d2ac839d9b69", "2a66a9d5f2b53cc4185d37f4b8a59b37", "65c86538006018140835657ca528e0c1",
    };

    public static int Count => Heads.Length;

    public static string Head(int number) => number >= 0 && number < Heads.Length ? Heads[number] : null;

    /// <summary>More light for dark skin, as a photographer does, else nothing of the face is to be seen in the dark cave.</summary>
    public static float Light(int number) => Looks.Name(number).StartsWith("Black", StringComparison.Ordinal) ? 1.8f : 1;

    /// <summary>The nearest bone above this one ("Hips/Spine/Neck") that is there too, null for none.</summary>
    public static string Above(string path, ICollection<string> there)
    {
        for (var at = path.LastIndexOf('/'); at > 0; at = path.LastIndexOf('/', at - 1))
        {
            if (there.Contains(path[..at]))
                return path[..at];
        }

        return null;
    }

    public static string Name(string path) => path[(path.LastIndexOf('/') + 1)..];

    /// <summary>An eye lies where its upper eyelid is: ".../LeftEye_Asian" gives ".../LeftEyelidUp1_". Null for any other bone.</summary>
    public static string Lid(string path)
    {
        var name = Name(path);
        var side = name.StartsWith("LeftEye_", StringComparison.Ordinal) ? "Left" : name.StartsWith("RightEye_", StringComparison.Ordinal) ? "Right" : null;
        return side == null ? null : $"{path[..^name.Length]}{side}EyelidUp1_";
    }
}
