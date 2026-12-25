using Sons.Multiplayer;
using Steamworks;

namespace ExpandedTestConsole;

/// <summary>The Steam lobby both PCs meet in.</summary>
internal static class Lobby
{
    public const int Players = 2;

    public static CSteamID Id => CoopLobbyManager.ActiveLobbyId();

    public static bool Joined(CSteamID lobby) => lobby.IsValid() && CoopLobbyManager.IsInLobby(lobby);

    public static List<ulong> Members()
    {
        var lobby = Id;
        return Enumerable.Range(0, SteamMatchmaking.GetNumLobbyMembers(lobby))
            .Select(i => SteamMatchmaking.GetLobbyMemberByIndex(lobby, i).m_SteamID).ToList();
    }

    /// <summary>Only the two test accounts may ever be together in a lobby.</summary>
    public static void RequireNoStrangers(ulong partner)
    {
        var me = SteamUser.GetSteamID().m_SteamID;
        if (Members().Any(id => id != me && id != partner))
            throw new CommandFailed("somebody else is in the lobby, the test game was not started");
    }

    public static CSteamID ToSteamId(ulong id)
    {
        var steamId = new CSteamID();
        steamId.m_SteamID = id;
        return steamId;
    }
}
