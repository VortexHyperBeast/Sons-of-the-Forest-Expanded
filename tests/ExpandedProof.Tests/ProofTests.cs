using Xunit;

namespace ExpandedProof.Tests;

public sealed class ProofTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("proof").FullName;

    public void Dispose() => Directory.Delete(_root, true);

    private string World(string name, bool withFile)
    {
        var dir = Path.Combine(_root, "Saves", "Multiplayer", name);
        if (withFile)
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "SaveData.zip"), "x");
        }

        return dir;
    }

    private SaveLock NewLock() => new(Path.Combine(_root, "testworlds.txt"));

    [Fact]
    public void RealWorldIsNeverTouched()
    {
        var dir = World("111", true);
        var saveLock = NewLock();
        Assert.False(saveLock.MayWrite(dir));
        Assert.False(saveLock.MayTouch(dir));
        Assert.False(saveLock.MayWrite(dir + "/"));
        Assert.False(saveLock.MayWrite(dir + "/../111"));
    }

    [Fact]
    public void NewWorldStaysUsableAfterARestart()
    {
        var dir = World("222", false);
        Assert.True(NewLock().MayWrite(dir));
        World("222", true);
        var restarted = NewLock();
        Assert.True(restarted.MayWrite(dir));
        Assert.True(restarted.MayTouch(dir));
    }

    [Fact]
    public void AskingToLoadDoesNotMakeAWorldATestWorld()
    {
        var dir = World("333", false);
        var saveLock = NewLock();
        Assert.True(saveLock.MayTouch(dir));
        World("333", true);
        Assert.False(saveLock.MayTouch(dir));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Multiplayer/1")]
    public void UnclearPlacesAreRefused(string dir)
    {
        Assert.False(NewLock().MayWrite(dir));
        Assert.False(NewLock().MayTouch(dir));
    }

    [Fact]
    public void AllowlistRefusesWhenUnsure()
    {
        var file = Path.Combine(_root, "allow.txt");
        var list = new Allowlist(file);
        list.Refresh();
        Assert.False(list.Allows(76561190000000001));

        File.WriteAllText(file, "76561190000000001 # friend\nnonsense\n0\n");
        Assert.True(list.Refresh());
        Assert.False(list.Refresh());
        Assert.True(list.Allows(76561190000000001));
        Assert.False(list.Allows(76561190000000002));
        Assert.False(list.Allows(0));

        File.Delete(file);
        Assert.True(list.Refresh());
        Assert.False(list.Allows(76561190000000001));
    }

    [Fact]
    public void LostMessagesAreSentAgainInOrder()
    {
        var sent = new List<int>();
        var delivery = new Delivery(sent.Add);
        delivery.Update(0);
        delivery.Update(0.5f);
        Assert.Equal(new[] { 1 }, sent);
        delivery.Update(1.1f);
        Assert.Equal(new[] { 1, 1 }, sent);
        Assert.False(delivery.Confirm(2));
        Assert.True(delivery.Confirm(1));
        Assert.False(delivery.Confirm(1));

        for (var time = 2f; !delivery.Done; time += 0.1f)
        {
            delivery.Update(time);
            delivery.Confirm(sent[^1]);
        }

        Assert.Equal(Delivery.Total, delivery.Confirmed);
        Assert.Equal(1, delivery.Repeats);
    }

    [Fact]
    public void GivesUpWhenNobodyAnswers()
    {
        var sent = 0;
        var delivery = new Delivery(_ => sent++);
        for (var time = 0f; time < 100; time += 0.5f)
            delivery.Update(time);
        Assert.True(delivery.Failed);
        Assert.Equal(60, sent);
    }
}
