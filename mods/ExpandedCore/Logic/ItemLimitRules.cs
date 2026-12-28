namespace ExpandedCore;

/// <summary>How many loose items of a kind the game may keep, from the host's choice.</summary>
public static class ItemLimitRules
{
    /// <summary>In the order of the game's own kinds (SpawnedObjectTag.TagType). Salmon is the fish.</summary>
    public static readonly string[] Kinds = { "logs", "sticks", "rocks", "fish", "bones" };

    public static readonly string[] Choices = { "Game", "1.5x", "2x", "3x", "5x" };
    public const string Default = "2x";

    /// <summary>Never more than this of one kind, whatever the game's own limit is.</summary>
    public const int Most = 1000;

    public static float Factor(string choice) => choice switch
    {
        "1.5x" => 1.5f,
        "2x" => 2f,
        "3x" => 3f,
        "5x" => 5f,
        _ => 1f,
    };

    /// <summary>Never less than the game's own limit.</summary>
    public static int Limit(int game, string choice) =>
        game <= 0 ? game : Math.Max(game, Math.Min((int)Math.Round(game * Factor(choice)), Most));
}
