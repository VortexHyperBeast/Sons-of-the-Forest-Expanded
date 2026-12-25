using Sons.Gameplay.GameSetup;
using Sons.Gui;
using Sons.Gui.Multiplayer;
using Sons.Multiplayer;
using Sons.Save;
using Steamworks;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedTestConsole;

/// <summary>
/// From the main menu to a private test game for two, on both PCs, without clicking.
/// The host always makes a new world, and nobody but the partner account is invited or followed.
/// </summary>
internal static class FastJoin
{
    /// <summary>Instead of a partner: the host starts alone and invites nobody. "invite" can still bring the partner in later.</summary>
    public const ulong Nobody = 0;

    private const float MenuTime = 60f;
    private const float StartTime = 600f; // The first start with the loader takes minutes.
    private const float PartnerTime = 900f;
    private const float InviteEvery = 15f;
    private const float WorldTime = 600f;
    private const float ReadyTime = 60f;
    private const float MissedStartAfter = 15f;

    public static IEnumerable<Step> Host(ulong partner, Mode mode)
    {
        RequireMenu();
        yield return Step.Until("the main menu", StartTime, () => Menu.CanPress("MultiplayerButton"));
        yield return Step.Wait(2f);
        Menu.Press("MultiplayerButton");
        yield return Step.Until("the Host button", MenuTime, () => Menu.CanPress("HostButton"));
        yield return Step.Wait(1f);
        Menu.Press("HostButton");
        yield return Step.Until("the New Game button", MenuTime, () => Menu.CanPress("NewGameButton"));
        yield return Step.Wait(1f);
        GameSetupManager.SetSaveGameType(SaveGameType.Multiplayer);
        RequireNewWorld();
        Menu.Press("NewGameButton");
        var modeButton = $"{mode}Button";
        yield return Step.Until($"the {modeButton}", MenuTime, () => Menu.CanPress(modeButton));
        yield return Step.Wait(1f);
        Menu.Press(modeButton);
        yield return Step.Until("the host settings", MenuTime, () => Menu.CanPress("StartHostButton"));
        yield return Step.Wait(1f);
        if (GameSetupManager.GetMode(Mode.Custom) != mode)
            GameSetupManager.SetMode(mode);
        RequireNewWorld();
        MakePrivate();

        var started = false;
        try
        {
            // This opens the lobby, the game itself starts with the next button.
            Menu.Press("StartHostButton");
            yield return Step.Until("the Steam lobby", MenuTime,
                () => CoopLobbyManager.ActiveIsValid() && CoopLobbyManager.ActiveIsOwner());
            LockLobby();
            Lobby.RequireNoStrangers(partner);
            ConsoleLog.Info($"host: private lobby for {Lobby.Players} is open, new world, {mode}");

            if (partner == Nobody)
            {
                ConsoleLog.Info("host: alone, nobody is invited");
            }
            else
            {
                foreach (var step in WaitForPartner(partner))
                    yield return step;
            }

            yield return Step.Until("the Start button", MenuTime, () => Menu.CanPress("StartGameButton"));
            yield return Step.Wait(2f);
            Lobby.RequireNoStrangers(partner);
            RequireNewWorld();
            LockLobby();
            Menu.Press("StartGameButton");
            started = true;
        }
        finally
        {
            // A half-made lobby must not stay open.
            if (!started && Dialog() != null)
                Dialog().StopAllAndLeaveLobby(true);
            else if (!started && CoopLobbyManager.IsInLobby())
                CoopLobbyManager.LeaveActive();
        }

        foreach (var step in EnterWorld())
            yield return step;
        if (CoopLobbyManager.ActiveIsValid())
            LockLobby();
        if (partner == Nobody)
        {
            if (World.ConnectedGuests() > 0)
                throw new CommandFailed("somebody is connected, but nobody was invited");
            yield break;
        }

        yield return Step.Until("the partner in the game", WorldTime, () => World.ConnectedGuests() == 1);
        ConsoleLog.Info("host: the partner is connected");
    }

    private static IEnumerable<Step> WaitForPartner(ulong partner)
    {
        var end = Time.realtimeSinceStartup + PartnerTime;
        while (!Lobby.Members().Contains(partner))
        {
            Lobby.RequireNoStrangers(partner);
            if (Time.realtimeSinceStartup > end)
                throw new CommandFailed($"the partner did not join within {PartnerTime:0} s");
            if (!SteamMatchmaking.InviteUserToLobby(Lobby.Id, Lobby.ToSteamId(partner)))
                throw new CommandFailed("Steam did not send the invite");
            yield return Step.WaitUpTo(InviteEvery, () => Lobby.Members().Contains(partner));
        }

        // Being a member is too early: the guest's lobby window must be open to hear that the game starts.
        ConsoleLog.Info("host: the partner is in the lobby");
        yield return Step.WaitUpTo(ReadyTime, () => Lobby.IsReady(partner));
        ConsoleLog.Info(Lobby.IsReady(partner) ? "host: the partner is ready" : $"host: the partner did not say it is ready within {ReadyTime:0} s, starting anyway");
    }

    /// <summary>Lets the partner come (back) into the game that is running.</summary>
    public static IEnumerable<Step> Invite(ulong partner)
    {
        if (!BoltNetwork.isRunning || !BoltNetwork.isServer || !CoopLobbyManager.ActiveIsValid())
            throw new CommandFailed("only the host can do this, in a running game");
        if (World.ConnectedGuests() > 0)
            throw new CommandFailed("somebody is connected already");
        Lobby.RequireNoStrangers(partner);
        var end = Time.realtimeSinceStartup + PartnerTime;
        while (World.ConnectedGuests() == 0)
        {
            if (Time.realtimeSinceStartup > end)
                throw new CommandFailed($"the partner did not join within {PartnerTime:0} s");
            if (!SteamMatchmaking.InviteUserToLobby(Lobby.Id, Lobby.ToSteamId(partner)))
                throw new CommandFailed("Steam did not send the invite");
            yield return Step.WaitUpTo(InviteEvery, () => World.ConnectedGuests() > 0);
        }

        Lobby.RequireNoStrangers(partner);
        ConsoleLog.Info("host: the partner is connected");
    }

    public static IEnumerable<Step> Guest(ulong partner)
    {
        RequireMenu();
        CoreCommands.ForgetRefusal();
        Invites.WaitFor(partner);
        try
        {
            yield return Step.Until("the main menu", StartTime, () => Menu.CanPress("MultiplayerButton"));
            ConsoleLog.Info("guest: ready, waiting for the invite");
            yield return Step.Until("the partner's invite", PartnerTime, () => Invites.LobbyId != 0);
        }
        finally
        {
            Invites.Stop();
        }

        var lobby = Lobby.ToSteamId(Invites.LobbyId);
        CoopSteamManager.ShowLobbyInviteDialog(ModalDialogManager.Dialog.LobbyInvite, lobby);
        yield return Step.Until("the invite window", MenuTime, () => InviteDialog() != null);
        yield return Step.Wait(1f);
        Accept(InviteDialog());
        yield return Step.Until("the host's lobby", MenuTime, () => Lobby.Joined(lobby));
        if (CoopLobbyManager.ActiveOwnerSteamId().m_SteamID != partner)
        {
            CoopLobbyManager.LeaveActive();
            throw new CommandFailed("the lobby belongs to another account, left it");
        }

        ConsoleLog.Info("guest: in the host's lobby");
        foreach (var step in WaitForStart())
            yield return step;
        foreach (var step in EnterWorld())
            yield return step;
    }

    /// <summary>
    /// Steam says only once that the game starts, and only menus that are open by then hear it.
    /// When it was missed, the game's own message is sent again: the menus then do what they would have done.
    /// </summary>
    private static IEnumerable<Step> WaitForStart()
    {
        bool Starting() => BoltNetwork.isRunning || LocalPlayer._instance != null || CoreCommands.Refusal() != null;
        yield return Step.WaitUpTo(MenuTime, () => (Dialog() != null && CoopLobbyManager.OnActiveGameStarted != null) || Starting());
        if (!Starting())
        {
            yield return Step.WaitUpTo(2f, Starting);
            Lobby.SayReady();
            ConsoleLog.Info($"guest: ready in the lobby, window {(Dialog() == null ? "NOT " : "")}open");
        }

        var end = Time.realtimeSinceStartup + PartnerTime;
        while (!Starting())
        {
            if (Time.realtimeSinceStartup > end)
                throw new CommandFailed($"the host did not start the game within {PartnerTime:0} s");
            if (!CoopLobbyManager.IsInLobby())
                throw new CommandFailed("the lobby was closed");
            if (!CoopLobbyManager.ActiveServerId().IsValid())
            {
                yield return Step.WaitUpTo(InviteEvery, () => Starting() || CoopLobbyManager.ActiveServerId().IsValid());
                continue;
            }

            yield return Step.WaitUpTo(MissedStartAfter, Starting);
            if (Starting())
                continue;
            var listeners = CoopLobbyManager.OnActiveGameStarted;
            ConsoleLog.Info($"guest: the host's game runs but this PC did not notice, {(listeners == null ? "and no menu listens" : "telling the menus again")}");
            listeners?.Invoke();
            yield return Step.WaitUpTo(MissedStartAfter, Starting);
        }
    }

    public static IEnumerable<Step> ToTitle()
    {
        if (LocalPlayer._instance != null)
            PauseMenu.QuitToTitleSkipConfirm();
        yield return Step.Until("the main menu", WorldTime, () => Menu.CanPress("MultiplayerButton") && !BoltNetwork.isRunning);
    }

    /// <summary>
    /// The window offers "option 2" only when this PC has a save for the host's world, and that option erases it.
    /// A new world has none, so then something is wrong and nothing is pressed.
    /// </summary>
    private static void Accept(LobbyInviteDialogController dialog)
    {
        ConsoleLog.Info($"guest: invite window, options 1 {dialog.Option1Enabled}, 2 {dialog.Option2Enabled}, 3 {dialog.Option3Enabled}");
        if (dialog.Option2Enabled)
        {
            dialog.OnBack();
            throw new CommandFailed("this PC already has a save for the host's world, did not join");
        }

        if (dialog.Option3Enabled)
            dialog.OnOption3();
        else
            dialog.OnOption1();
    }

    private static IEnumerable<Step> EnterWorld()
    {
        yield return Step.Until("the world", PartnerTime, () => LocalPlayer._instance != null || CoreCommands.Refusal() != null);
        if (CoreCommands.Refusal() != null)
            throw new CommandFailed($"refused: {CoreCommands.Refusal()}");
        ConsoleLog.Info("world loaded, skipping the intro");
        foreach (var step in Intro.Skip())
            yield return step;
    }

    private static void RequireMenu()
    {
        if (BoltNetwork.isRunning || LocalPlayer._instance != null)
            throw new CommandFailed("a game is already running: use \"title\" first, or go on testing in it");
        if (CoopLobbyManager.IsInLobby())
            throw new CommandFailed("already in a lobby");
    }

    /// <summary>A slot that is still selected from an earlier game would mean a saved world.</summary>
    private static void RequireNewWorld()
    {
        if (GameSetupManager.GetSelectedSaveId() != 0 || GameSetupManager.GameLoadedFromSave())
        {
            ConsoleLog.Info("host: a save slot was selected, cleared it");
            GameSetupManager.ClearSelectedLoadSlot();
        }

        if (GameSetupManager.GetSelectedSaveId() != 0 || GameSetupManager.GameLoadedFromSave())
            throw new CommandFailed("the menu has a saved world selected, only a new world is allowed");
    }

    private static void MakePrivate()
    {
        MultiplayerUtilities.SetServerIsPrivate(true);
        MultiplayerUtilities.SetServerClientCount(Lobby.Players);
        MultiplayerUtilities.ClearServerPassword();
        if (!MultiplayerUtilities.GetServerIsPrivate() || MultiplayerUtilities.GetServerClientCount() != Lobby.Players)
            throw new CommandFailed("the game would not be private for two players");
    }

    /// <summary>The game's "Friends Only" still lets friends in. Steam's "private" needs an invite.</summary>
    private static void LockLobby()
    {
        MakePrivate();
        if (!SteamMatchmaking.SetLobbyType(Lobby.Id, ELobbyType.k_ELobbyTypePrivate) ||
            !SteamMatchmaking.SetLobbyMemberLimit(Lobby.Id, Lobby.Players))
            throw new CommandFailed("Steam did not make the lobby private");
    }

    private static CoopLobbyDialogGui Dialog() => Menu.FindActive<CoopLobbyDialogGui>();

    private static LobbyInviteDialogController InviteDialog()
    {
        var dialog = Menu.Dialog();
        return dialog == null ? null : dialog.TryCast<LobbyInviteDialogController>();
    }
}
