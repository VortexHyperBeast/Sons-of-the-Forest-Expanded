using System.Text.Json;
using Xunit;

namespace ExpandedCore.Tests;

public class TeamTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory().FullName;

    public void Dispose() => Directory.Delete(_root, true);

    private static Mate Somebody(MateState state = MateState.Up, int health = 80) => new("Ann", "1a2b", health, 60, 60, state, 0, 100, 20, -300);

    [Fact]
    public void A_mate_comes_back_from_the_network_as_he_was()
    {
        var mate = Somebody(MateState.Down, 0) with { Left = 90 };
        Assert.Equal(mate, Mate.Read(mate.ToString()));
        Assert.Equal("down, 80 s", mate.Status(10.4f));
        Assert.Equal("hungry", (Somebody() with { Food = 10 }).Status(0f));
        Assert.Equal("", Somebody().Status(0f));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1;2;3")]
    [InlineData("80;60;60;9;0;0;0;0;1a;x")]
    [InlineData("80;60;60;0;0;0;0;0;../x;x")]
    [InlineData("80;60;60;0;0;0;0;x;1a;x")]
    public void A_bad_mate_is_refused(string text) => Assert.Null(Mate.Read(text));

    [Fact]
    public void Numbers_of_a_mate_stay_in_their_limits()
    {
        var mate = Mate.Read("900;-5;60;0;99999;999999;0;-999999;1a;x");
        Assert.Equal((100, 0, 3600, Mark.Edge, -Mark.Edge), (mate.Health, mate.Food, mate.Left, mate.X, mate.Z));
    }

    [Fact]
    public void Only_what_matters_is_told_at_once()
    {
        var mate = Somebody();
        Assert.True(Mate.IsNews(null, mate, 0f));
        Assert.False(Mate.IsNews(mate, mate, 100f));
        Assert.True(Mate.IsNews(mate, mate with { State = MateState.Down }, 1f));
        Assert.True(Mate.IsNews(mate, mate with { Health = 70 }, 1f));
        Assert.False(Mate.IsNews(mate, mate with { X = 150 }, 2f));
        Assert.True(Mate.IsNews(mate, mate with { X = 150 }, 5f));
    }

    [Theory]
    [InlineData(0, 100, "100 m north")]
    [InlineData(100, 100, "140 m north-east")]
    [InlineData(50, 0, "50 m east")]
    [InlineData(0, -1500, "1.5 km south")]
    [InlineData(-300, 1, "300 m west")]
    [InlineData(-10, 100, "100 m north")]
    [InlineData(3, 3, "right here")]
    public void Words_for_a_direction(float x, float z, string words) => Assert.Equal(words, Bearing.Words(0f, 0f, x, z));

    [Fact]
    public void Pings_are_one_per_player_and_end()
    {
        var book = new PingBook();
        var ping = new Ping(PingKind.Come, 5, -7, 0, "Ann");
        Assert.Equal(ping, Ping.Read(ping.ToString()));
        var first = book.Add("a", ping, 10f);
        Assert.Equal(1, first.Number);
        Assert.Null(book.Add("a", ping, 11f));
        Assert.Equal(2, book.Add("b", ping, 11f).Number);
        Assert.Equal(3, book.Add("a", ping, 12f).Number);
        Assert.Equal(2, book.Count);
        Assert.Empty(book.Over(70f));
        Assert.Equal(new[] { "b" }, book.Over(71.5f));
        Assert.Equal(new[] { "a" }, book.Over(72.5f));
        Assert.Null(book.Add("a", null, 80f));
    }

    [Theory]
    [InlineData("")]
    [InlineData("7;0;0;0;x")]
    [InlineData("0;999999;0;0;x")]
    [InlineData("0;0;0;x")]
    public void A_bad_ping_is_refused(string text) => Assert.Null(Ping.Read(text));

    [Fact]
    public void Every_ping_has_a_mark_that_the_map_can_show()
    {
        foreach (var kind in Enum.GetValues<PingKind>())
        {
            var mark = new Ping(kind, 1, 2, 3, "Ann").OnMap();
            Assert.True(mark.Shape >= 0);
            Assert.InRange(mark.Color, 0, Mark.Colors - 1);
        }

        Assert.True(Symbols.Find("bag") >= 0);
    }

    [Fact]
    public void More_materials_but_never_ammunition()
    {
        Assert.Equal(40, CarryRules.Limit(Sort.Material, 20, 2));
        Assert.Equal(40, CarryRules.Limit(Sort.Material | Sort.Weapon | Sort.Equippable, 20, 2));
        Assert.Equal(16, CarryRules.Limit(Sort.Edible | Sort.Equippable, 8, 2));
        Assert.Equal(20, CarryRules.Limit(Sort.Ammo, 20, 3));
        Assert.Equal(20, CarryRules.Limit(Sort.Ammo | Sort.Material, 20, 3));
        Assert.Equal(6, CarryRules.Limit(Sort.Projectile | Sort.Equippable, 6, 3));
        Assert.Equal(1, CarryRules.Limit(Sort.Material, 1, 3));
        Assert.Equal(60, CarryRules.Limit(Sort.Material, 20, 99));
        Assert.Equal(20, CarryRules.Limit(Sort.Material, 20, 0));
    }

    [Fact]
    public void Tools_stay_with_the_dead_and_food_does_not()
    {
        Assert.False(DeathRules.StaysBehind(true, Sort.Weapon | Sort.Axe | Sort.Equippable, 1, DeathLoss.KeepTools));
        Assert.False(DeathRules.StaysBehind(true, Sort.Clothing, 1, DeathLoss.KeepTools));
        Assert.True(DeathRules.StaysBehind(true, Sort.Edible | Sort.Equippable, 5, DeathLoss.KeepTools));
        Assert.True(DeathRules.StaysBehind(true, Sort.Material | Sort.Weapon, 20, DeathLoss.KeepTools));
        Assert.True(DeathRules.StaysBehind(true, Sort.Ammo, 50, DeathLoss.KeepTools));
        Assert.False(DeathRules.StaysBehind(true, Sort.Ammo, 50, DeathLoss.KeepEverything));
        Assert.True(DeathRules.StaysBehind(true, Sort.Weapon, 1, DeathLoss.AsInTheGame));
        // What the game leaves with the player always stays with the player.
        Assert.False(DeathRules.StaysBehind(false, Sort.Edible, 5, DeathLoss.AsInTheGame));
    }

    [Fact]
    public void The_kit_grows_with_the_days()
    {
        Assert.Empty(CatchUpRules.Kit(2));
        var (early, late) = (CatchUpRules.Kit(3), CatchUpRules.Kit(30));
        Assert.NotEmpty(early);
        Assert.True(late.Count > early.Count);
        Assert.Equal(late.Count, late.Select(t => t.Item).Distinct().Count());
        Assert.Equal(8, late.Single(t => t.Item == 494).Count);
        Assert.Equal(10, CatchUpRules.Strength(1, 20));
        Assert.Equal(15, CatchUpRules.Strength(15, 20));
        Assert.True(CatchUpRules.IsNew(1, 0));
        Assert.False(CatchUpRules.IsNew(1, 1));
        Assert.False(CatchUpRules.IsNew(9, 0));
    }

    [Fact]
    public void Found_places_as_a_short_text()
    {
        var found = Enumerable.Range(0, 61).Select(i => i % 7 == 0 || i == 60).ToList();
        var text = CatchUpRules.Pack(found);
        Assert.Equal(16, text.Length);
        Assert.Equal(found, CatchUpRules.Unpack(text, 61));
        Assert.Null(CatchUpRules.Unpack(text, 70));
        Assert.Null(CatchUpRules.Unpack(null, 61));
        Assert.Null(CatchUpRules.Unpack(new string('g', 16), 61));
    }

    [Fact]
    public void A_server_joins_found_places_without_knowing_them()
    {
        Assert.Equal("5", CatchUpRules.Join(null, "5"));
        Assert.Equal("7f", CatchUpRules.Join("5a", "25"));
        Assert.Equal("123", CatchUpRules.Join("5a", "123")); // The game has more places now.
        Assert.Null(CatchUpRules.Join("5a", ""));
        Assert.Null(CatchUpRules.Join("5a", "x1"));
        Assert.Null(CatchUpRules.Join("5a", null));
    }

    [Fact]
    public void One_copy_of_each_day_stays()
    {
        var copies = new[] { "20260101-100000", "20260101-120000", "20260102-100000", "20260103-100000", "20260103-110000", "20260103-120000", "20260103-130000" };
        Assert.Equal(new[] { "20260101-100000", "20260103-100000" }, Backups.TooMany(copies, 3));
        var days = Enumerable.Range(1, 12).Select(d => $"202601{d:00}-100000").ToList();
        Assert.Equal(days.Take(5), Backups.TooMany(days, 3));
        Assert.Empty(Backups.TooMany(Array.Empty<string>(), 3));
    }

    [Fact]
    public void A_copy_comes_back_only_as_a_new_save()
    {
        var save = Directory.CreateDirectory(Path.Combine(_root, "Saves", "Multiplayer", "42")).FullName;
        // As the game writes it: text inside text.
        var state = JsonSerializer.Serialize(new { GameName = "My island", GameDays = 12 });
        File.WriteAllText(Path.Combine(save, "GameStateSaveData.json"), JsonSerializer.Serialize(new { Version = "0.0.0", Data = new { GameState = state } }));
        var backups = new Backups(Path.Combine(_root, "backups"));
        backups.Make(save, new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc));
        var copy = Assert.Single(backups.All());
        Assert.Equal(("Multiplayer", "42"), (copy.Kind, copy.World));
        Assert.Equal(("My island", 12), Backups.Look(copy.Folder));
        Assert.ThrowsAny<IOException>(() => Backups.BringBack(copy, save));
        var fresh = Path.Combine(_root, "Saves", "Multiplayer", "43");
        Backups.BringBack(copy, fresh);
        Assert.Equal(File.ReadAllText(Path.Combine(save, "GameStateSaveData.json")), File.ReadAllText(Path.Combine(fresh, "GameStateSaveData.json")));
        Assert.Equal(("", -1), Backups.Look(Path.Combine(_root, "nothing here")));
        // The game does not write zeros.
        var first = Path.Combine(_root, "first day");
        Directory.CreateDirectory(first);
        File.WriteAllText(Path.Combine(first, "GameStateSaveData.json"), JsonSerializer.Serialize(new { GameName = "New island" }));
        Assert.Equal(("New island", 0), Backups.Look(first));
    }

    [Fact]
    public void Half_a_copy_is_cleaned_up()
    {
        var save = Directory.CreateDirectory(Path.Combine(_root, "Saves", "Multiplayer", "7")).FullName;
        File.WriteAllText(Path.Combine(save, "a.txt"), "1");
        var half = Directory.CreateDirectory(Path.Combine(_root, "backups", "Multiplayer-7", "20260101-100000.part")).FullName;
        var other = Directory.CreateDirectory(Path.Combine(_root, "backups", "Multiplayer-7", "mine.part")).FullName;
        Assert.NotNull(new Backups(Path.Combine(_root, "backups")).Make(save, new DateTime(2026, 1, 2, 12, 0, 0, DateTimeKind.Utc)));
        Assert.False(Directory.Exists(half));
        Assert.True(Directory.Exists(other));
    }
}
