using HarmonyLib;
using Sons.Multiplayer;
using Steamworks;

namespace ExpandedTestConsole;

/// <summary>While the guest command waits, only the partner's invite counts. Otherwise the game handles invites itself.</summary>
internal static class Invites
{
    private static ulong _partner;

    /// <summary>False when the game's invite handling could not be patched.</summary>
    public static bool Ready { get; set; }

    public static ulong LobbyId { get; private set; }

    public static void WaitFor(ulong partner)
    {
        if (!Ready)
            throw new CommandFailed("invites cannot be read, see the FAIL line at the start of the log");
        _partner = partner;
        LobbyId = 0;
    }

    public static void Stop() => _partner = 0;

    private static bool Handle(ulong from, ulong lobby)
    {
        if (_partner == 0)
            return true;
        if (from != _partner)
            ConsoleLog.Info("guest: ignored an invite from another account");
        else if (LobbyId == 0)
            LobbyId = lobby;
        return false;
    }

    [HarmonyPatch(typeof(CoopSteamManager), nameof(CoopSteamManager.LobbyInvite))]
    internal static class LobbyInvitePatch
    {
        private static bool Prefix(LobbyInvite_t param) => Handle(param.m_ulSteamIDUser, param.m_ulSteamIDLobby);
    }
}
