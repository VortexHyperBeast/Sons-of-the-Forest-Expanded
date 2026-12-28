namespace ExpandedCore;

/// <summary>What the game says a thing is. The same numbers as its own type for it.</summary>
[Flags]
public enum Sort
{
    Equippable = 1,
    Clothing = 2,
    Material = 4,
    Edible = 8,
    Ammo = 32,
    Projectile = 64,
    Special = 128,
    RangedWeapon = 512,
    Unique = 1024,
    Weapon = 4096,
    Armor = 16384,
    Axe = 32768,
}

/// <summary>How many of a thing fit into the bag.</summary>
public static class CarryRules
{
    public const int Most = 3, Usual = 2;

    /// <summary>
    /// Never ammunition, and nothing that is thrown or fired: more of it would make fights easy. Never what exists once.
    /// Sticks and stones are weapons too for the game, but first of all they are materials.
    /// </summary>
    public static bool Grows(Sort sort, int most)
    {
        if (most <= 1 || (sort & (Sort.Ammo | Sort.Unique)) != 0)
            return false;
        return (sort & Sort.Material) != 0 || (sort & (Sort.Projectile | Sort.RangedWeapon | Sort.Weapon | Sort.Axe | Sort.Equippable)) == 0 || (sort & Sort.Edible) != 0;
    }

    public static int Limit(Sort sort, int most, int times) => Grows(sort, most) ? most * Math.Clamp(times, 1, Most) : most;
}

/// <summary>What stays with a player who dies.</summary>
public enum DeathLoss
{
    AsInTheGame,
    KeepTools,
    KeepEverything,
}

public static class DeathRules
{
    public const int UsualTime = 2, MostTime = 4;

    /// <summary>Things in the hand and on the body: weapons, tools, clothes. Not what is used up.</summary>
    public static bool IsTool(Sort sort, int most)
    {
        if ((sort & (Sort.Edible | Sort.Ammo | Sort.Projectile | Sort.Armor)) != 0 || ((sort & Sort.Material) != 0 && most != 1))
            return false;
        return (sort & (Sort.Equippable | Sort.Clothing | Sort.Special | Sort.RangedWeapon | Sort.Unique | Sort.Weapon | Sort.Axe)) != 0;
    }

    /// <param name="game">Does it stay behind in the game?</param>
    public static bool StaysBehind(bool game, Sort sort, int most, DeathLoss loss) => game && loss switch
    {
        DeathLoss.KeepEverything => false,
        DeathLoss.KeepTools => !IsTool(sort, most),
        _ => true,
    };
}
