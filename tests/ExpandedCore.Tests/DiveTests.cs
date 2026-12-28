using ExpandedCore;
using Xunit;

public class DiveTests
{
    [Fact]
    public void DressesAfterAMomentAndUndressesLater()
    {
        var timer = new DiveTimer();
        Assert.Equal(DiveStep.None, timer.Step(0f, true, false));
        Assert.Equal(DiveStep.Dress, timer.Step(0.6f, true, false));
        Assert.Equal(DiveStep.None, timer.Step(1f, false, false));
        Assert.Equal(DiveStep.None, timer.Step(2f, true, false));
        Assert.Equal(DiveStep.None, timer.Step(5f, false, false));
        Assert.Equal(DiveStep.Undress, timer.Step(8.1f, false, false));
    }

    [Fact]
    public void AHopIntoTheWaterChangesNothing()
    {
        var timer = new DiveTimer();
        timer.Step(0f, true, false);
        Assert.Equal(DiveStep.None, timer.Step(0.3f, false, false));
        Assert.Equal(DiveStep.None, timer.Step(0.6f, true, false));
    }

    [Fact]
    public void KnockedDownUndressesAtOnce()
    {
        var timer = new DiveTimer();
        timer.Step(0f, true, false);
        timer.Step(1f, true, false);
        Assert.Equal(DiveStep.Undress, timer.Step(1.1f, true, true));
        Assert.Equal(DiveStep.None, timer.Step(1.2f, true, true));
    }

    // Slots: 1 and 2 are the top, 3 and 4 the legs, 5 a hat. 9 is the suit, in the top's place.
    private static int Slot(int id) => id switch { 1 or 2 or 9 => 0, 3 or 4 => 1, _ => 2 };

    [Fact]
    public void TheOwnClothesComeBack()
    {
        var change = Outfit.Restore(new[] { 1, 3, 5 }, new[] { 9, 5 }, new[] { 9, 5 }, 9, Slot).Value;
        Assert.Equal(new[] { 9 }, change.Remove);
        Assert.Equal(new[] { 1, 3 }, change.Wear);
    }

    [Fact]
    public void WhatThePlayerChangedStays()
    {
        // Took the hat off and put on other trousers while swimming.
        var change = Outfit.Restore(new[] { 1, 3, 5 }, new[] { 9, 5 }, new[] { 9, 4 }, 9, Slot).Value;
        Assert.Equal(new[] { 9 }, change.Remove);
        Assert.Equal(new[] { 1 }, change.Wear);
        Assert.Null(Outfit.Restore(new[] { 1 }, new[] { 9 }, new[] { 2 }, 9, Slot));
    }
}
