namespace ExpandedCore;

/// <summary>
/// Ground that is connected has the same number. This chooses the ground on which somebody who is stuck must be put:
/// the thing he wants may itself lie on a rock or in a closed place that nobody can walk to or from.
/// </summary>
public static class WayOut
{
    /// <param name="own">Where he stands.</param>
    /// <param name="goal">Where he wants to go, null when unknown.</param>
    /// <param name="player">Where the nearest player stands, null when there is none in the same part of the world.</param>
    public static uint? Ground(uint? own, uint? goal, uint? player)
    {
        if (goal == null)
            return player ?? own;
        // He can already walk there, or he stands where the players are and the goal is what is closed off.
        return own == goal || own == player ? own : goal;
    }

    /// <summary>Whoever is put next to this goal would be shut in.</summary>
    public static bool Closed(uint? goal, uint? player) => goal != null && player != null && goal != player;
}
