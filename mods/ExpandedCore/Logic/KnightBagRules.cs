namespace ExpandedCore;

/// <summary>When the Knight V in the hand may go into the inventory, and where it finds room there.</summary>
public static class KnightBagRules
{
    public const int Most = 1;

    /// <summary>The key press that picked it up must not store it at once.</summary>
    public const float HeldFor = 0.6f;

    /// <summary>The key also takes and opens things: the offer has to stand for a moment before a press counts.</summary>
    public const float OfferedFor = 0.2f;

    public enum Answer
    {
        Hidden,
        Full,
        Offer,
    }

    public readonly record struct Hands(bool On, bool Shown, bool Holding, float HeldSeconds, bool Riding, bool Busy, bool OtherPrompt, int Stored);

    public static Answer Ask(Hands hands)
    {
        // Without a place where it can be clicked nobody would get it out again.
        if (!hands.On || !hands.Shown || !hands.Holding || hands.HeldSeconds < HeldFor || hands.Riding || hands.Busy || hands.OtherPrompt)
            return Answer.Hidden;
        return hands.Stored >= Most ? Answer.Full : Answer.Offer;
    }

    /// <summary>It lies in the inventory but may not, or cannot be seen there: the player gets it into the hands.</summary>
    public static bool GiveBack(bool on, bool shown, int stored) => stored > 0 && (!on || !shown);

    public enum Sight
    {
        Wait,
        Seen,
        Missing,
    }

    /// <summary>The game puts the thing there at once, but may load its model only then.</summary>
    public static Sight Look(bool seen, bool there, float seconds) =>
        seen ? Sight.Seen : seconds < (there ? 3f : 0.5f) ? Sight.Wait : Sight.Missing;

    /// <summary>
    /// Where it lies in the picture of the opened inventory (0 to 1 from the bottom left): on the ground left below the bag if nothing else is there,
    /// else where the most room is, away from the edges and from health and stamina at the bottom right. Room is in heights of the picture.
    /// </summary>
    public static (float X, float Y, float Room) SpotInView(IReadOnlyList<(float X, float Y)> things, float wide)
    {
        const float step = 0.04f;
        const float enough = 0.16f;
        var best = (X: 0.13f, Y: 0.14f, Room: RoomAt(0.13f, 0.14f));
        if (best.Room >= enough)
            return best;
        for (var y = 0.12f; y <= 0.8f; y += step)
        for (var x = 0.1f; x <= 0.9f; x += step)
        {
            if (x > 0.78f && y < 0.35f)
                continue;
            var room = RoomAt(x, y);
            if (room > best.Room + 0.001f)
                best = (x, y, room);
        }

        return best;

        float RoomAt(float x, float y)
        {
            var room = 1f;
            foreach (var thing in things)
                room = MathF.Min(room, Distance((thing.X - x) * wide, thing.Y - y));
            return room;
        }
    }

    /// <summary>How much smaller it is shown: about a quarter of the picture from corner to corner.</summary>
    public static float Scale(float size, float pictureHigh) => size <= 0f ? 1f : Math.Clamp(pictureHigh * 0.27f / size, 0.2f, 1f);

    private static float Distance(float x, float z) => MathF.Sqrt(x * x + z * z);
}
