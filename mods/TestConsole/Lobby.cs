using Sons.Multiplayer;
using Steamworks;

namespace ExpandedTestConsole;

/// <summary>The Steam lobby both PCs meet in.</summary>
internal static class Lobby
{
    public const int Players = 2;
    private const string ReadyKey = "expanded_test_ready";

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

    /// <summary>The guest tells the host through Steam that it can hear the start of the game.</summary>
    public static void SayReady() => SteamMatchmaking.SetLobbyMemberData(Id, ReadyKey, "1");

    public static bool IsReady(ulong member) => SteamMatchmaking.GetLobbyMemberData(Id, ToSteamId(member), ReadyKey) == "1";

    public static CSteamID ToSteamId(ulong id)
    {
        var steamId = new CSteamID();
        steamId.m_SteamID = id;
        return steamId;
    }
}
