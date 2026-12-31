namespace ExpandedCore;

/// <summary>How close a tribe is to the players. The whole group shares it.</summary>
public enum Bond
{
    /// <summary>As in the game.</summary>
    Hostile,
    /// <summary>They warn before they attack.</summary>
    Wary,
    /// <summary>They leave players alone who leave them alone.</summary>
    Tolerated,
    /// <summary>No raids, now and then a gift.</summary>
    Friendly,
    /// <summary>They fight beside the players. Only one tribe at a time.</summary>
    Allied,
}

/// <summary>What the players did to a tribe, or for it.</summary>
public enum Deed
{
    /// <summary>Beat one of them and let him live.</summary>
    Spared,
    /// <summary>Was attacked and hurt nobody.</summary>
    BackedOff,
    Food,
    /// <summary>Killed a mutant that was close to them.</summary>
    Saved,
    /// <summary>Killed somebody of their rivals before their eyes.</summary>
    FoughtRival,
    /// <summary>A fair deal, once a day.</summary>
    Traded,
    /// <summary>Beat those who attacked the ally's camp.</summary>
    Helped,
    /// <summary>Did not come when the ally asked for help.</summary>
    Ignored,
    /// <summary>Brought what the tribe asked for.</summary>
    Granted,
    /// <summary>The ally asked for something and did not get it.</summary>
    Refused,
    /// <summary>Hit Kelvin or Virginia before their eyes.</summary>
    HitCompanion,
    /// <summary>Hit a friend again after the warning.</summary>
    HitFriend,
    Killed,
    /// <summary>Killed several, or somebody who fled, or in their village.</summary>
    Slaughter,
    /// <summary>Killed one of those who had made peace.</summary>
    Betrayed,
}

/// <summary>How respect grows and falls, and what each step means. Respect is 0 to 100, times are hours of the game.</summary>
public static class PeaceRules
{
    public const float WaryFrom = 20f;
    public const float ToleratedFrom = 40f;
    public const float FriendlyFrom = 60f;
    public const float OffersFrom = 80f;
    /// <summary>Being left alone is worth this much a day, and never makes friends.</summary>
    public const float QuietPerDay = 4f;
    public const float QuietEnds = 45f;
    /// <summary>A gift of food makes the time shorter in which they want nothing to do with the players.</summary>
    public const float FoodShortens = 8f;
    /// <summary>What an ally thinks after the players chose another tribe.</summary>
    public const float LeftAlly = 50f;
    public const float RivalLoses = 30f;
    public const float GiftEvery = 48f;
    public const float GuardsEvery = 72f;
    public const float GuardsStay = 24f;
    public const int Guards = 3;
    /// <summary>Hours between two calls of the players, and how many come.</summary>
    public const float CallsEvery = 72f;
    public const float PartyStays = 12f;
    public const int Party = 4;
    /// <summary>How far allies come to help, in metres. They see the cloth of a player from further away.</summary>
    public const float HelpsWithin = 45f, HelpsClothWithin = 65f;
    /// <summary>The rivals of the ally attack a player who wears the cloth as soon as they are this close.</summary>
    public const float RivalSees = 30f;
    public const int MostHelpers = 4;
    /// <summary>Hits this close together are one blow.</summary>
    public const float OneBlow = 3f;
    public const float ForgetsHits = 24f;
    /// <summary>Seconds a wary one only shows off while a player stands close.</summary>
    public const float WarnsFor = 6f;
    public const float TooClose = 7f;
    /// <summary>Seconds without a look at the player before a warning counts as over.</summary>
    public const float Hesitates = 4f;
    private const float KeepsDistance = 25f;
    /// <summary>So many dead of one tribe are remembered, the others stay gone.</summary>
    public const int MostFallen = 10;
    /// <summary>No camp gets more people than the largest one of the game has.</summary>
    public const int MostInCamp = 12;
    /// <summary>Metres to every player when somebody new appears in a camp.</summary>
    public const float JoinsAway = 130f;

    /// <summary>Hours until somebody new comes for one who died, and between two of them.</summary>
    public static float JoinsAfter(Bond bond) => bond switch { Bond.Allied => 24f, Bond.Friendly => 48f, _ => float.PositiveInfinity };

    /// <summary>The camp where somebody new lives: the nearest to where the other one died that has room and that no player is close to.</summary>
    /// <param name="camps">Metres to where he died, people who live there, metres to the nearest player.</param>
    /// <returns>Which one, -1 when a player is too close right now, null when there is no room anywhere.</returns>
    public static int? HomeForNew(IReadOnlyList<(float Away, int People, float Player)> camps)
    {
        int? found = null;
        for (var i = 0; i < camps.Count; i++)
        {
            if (camps[i].People >= MostInCamp)
                continue;
            found ??= -1;
            if (camps[i].Player >= JoinsAway && (found < 0 || camps[i].Away < camps[found.Value].Away))
                found = i;
        }

        return found;
    }

    public static Bond Of(float respect) => respect >= FriendlyFrom ? Bond.Friendly : respect >= ToleratedFrom ? Bond.Tolerated : respect >= WaryFrom ? Bond.Wary : Bond.Hostile;

    public static float Worth(Deed deed) => deed switch
    {
        Deed.Spared => 14f,
        Deed.BackedOff => 5f,
        Deed.Food => 8f,
        Deed.Saved => 12f,
        Deed.FoughtRival => 6f,
        Deed.Traded => 4f,
        Deed.Helped => 15f,
        Deed.Ignored => -10f,
        Deed.Granted => 14f,
        Deed.Refused => -5f,
        Deed.HitCompanion => -8f,
        Deed.HitFriend => -20f,
        Deed.Killed => -25f,
        Deed.Slaughter => -60f,
        Deed.Betrayed => -100f,
        _ => 0f,
    };

    /// <summary>How long nothing good counts after this.</summary>
    public static float Closes(Deed deed) => deed switch { Deed.Killed => 36f, Deed.Slaughter => 96f, Deed.Betrayed => 120f, _ => 0f };

    /// <summary>What a story that came home means.</summary>
    public static Deed? Of(Story story) => story.Kills <= 0 ? null : story.Kills >= 3 || story.Cruel > 0 || story.AtHome > 0 ? Deed.Slaughter : Deed.Killed;

    public static int Forgives(Bond bond) => bond switch { Bond.Allied => 2, Bond.Tolerated or Bond.Friendly => 1, _ => 0 };

    /// <summary>May somebody do this to a player? Being hit and falling never come here.</summary>
    /// <param name="warned">A player stood close to him for too long, or somebody hit him.</param>
    public static bool MayDo(Bond bond, Move move, bool warned) => bond == Bond.Hostile || warned || move switch
    {
        Move.Attack or Move.Charge or Move.Flank => false,
        Move.Taunt or Move.Closer or Move.Notice => bond == Bond.Wary,
        _ => true,
    };

    /// <summary>How likely a raid of this tribe stays at home because of peace, 0 to 1.</summary>
    public static float StaysHome(Bond bond) => bond switch { Bond.Allied or Bond.Friendly => 1f, Bond.Tolerated => 0.6f, Bond.Wary => 0.2f, _ => 0f };

    /// <summary>What he thinks of the players right now, whatever his tribe thinks.</summary>
    /// <param name="attacks">He attacks a camp of the ally.</param>
    /// <param name="cloth">Metres to the nearest player who wears the cloth of his rivals.</param>
    public static Bond Of(Bond tribe, bool attacks, float cloth) => tribe <= Bond.Wary && (attacks || cloth < RivalSees) ? Bond.Hostile : tribe;

    /// <summary>How likely the rivals of a friendly tribe come instead, so that peace does not end all raids.</summary>
    public const float RivalComes = 0.4f;

    /// <summary>More than half of the players have to be there.</summary>
    public static bool Agrees(int there, int players) => players > 0 && there * 2 > players;

    /// <summary>Was he really beaten and let go?</summary>
    /// <param name="health">The least he had, 0 to 1.</param>
    /// <param name="quiet">Seconds since a player hit him last.</param>
    /// <param name="sinceKill">Seconds since a player killed somebody of his tribe.</param>
    public static bool IsSpared(float health, float quiet, float sinceKill, float distance) => health < 0.7f && sinceKill > 120f && quiet > (distance > KeepsDistance ? 15f : 40f);

    /// <param name="lasted">Seconds that somebody wanted to attack.</param>
    /// <param name="over">Seconds since then.</param>
    public static bool IsBackedOff(float lasted, float over, bool hurtAny) => !hurtAny && lasted >= 6f && over >= 20f;
}
