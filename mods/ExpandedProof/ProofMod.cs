using RedLoader.Utils;
using Sons.Gui;
using SonsSdk;
using SonsSdk.Attributes;
using SotfExpanded.Shared;
using UnityEngine;

namespace ExpandedProof;

public sealed class ProofMod : SonsMod, IOnUpdateReceiver
{
    private const float CommandEvery = 1f;

    private string _commandFile;
    private float _nextCommand;
    private bool _ready;
    private string _lastError;

    protected override void OnSdkInitialized()
    {
        try
        {
            var folder = Path.Combine(LoaderEnvironment.UserDataDirectory, "ExpandedProof");
            Directory.CreateDirectory(folder);
            _commandFile = Path.Combine(folder, "command.txt");
            ProofLog.Open(Path.Combine(folder, "proof.log"));

            Saves.Init(folder);
            HarmonyInstance.PatchAll(typeof(ProofMod).Assembly);
            Network.Init(folder);
            _ready = true;
            ProofLog.Pass($"loaded: Expanded Proof {Manifest?.Version}, save lock on");
        }
        catch (Exception e)
        {
            // Without the save lock the game must not run: a real save could be opened.
            ProofLog.Fail($"start, the game closes now: {e}");
            Application.Quit();
        }
    }

    protected override void OnSonsSceneInitialized(ESonsScene sonsScene)
    {
        if (!_ready || sonsScene != ESonsScene.Title)
            return;
        BlockedLoad.AtTitle();
        Network.Reset();
        Saves.Reset();
    }

    public void OnUpdate()
    {
        if (!_ready)
            return;
        try
        {
            BlockedLoad.Update();
            Box.Update();
            Network.Update();
            Saves.Update();
            RunCommand();
        }
        catch (Exception e)
        {
            // The same error every frame would fill the disk.
            if (_lastError != e.Message)
                ProofLog.Fail($"update: {e}");
            _lastError = e.Message;
        }
    }

    /// <summary>Test scripts write "save" or "title" into command.txt; it is removed when it was read.</summary>
    private void RunCommand()
    {
        if (Time.realtimeSinceStartup < _nextCommand)
            return;
        _nextCommand = Time.realtimeSinceStartup + CommandEvery;
        if (!File.Exists(_commandFile))
            return;

        string command;
        try
        {
            command = File.ReadAllText(_commandFile).Trim();
            File.Delete(_commandFile);
        }
        catch (IOException)
        {
            return; // Still being written.
        }

        ProofLog.Info($"command: {command}");
        switch (command)
        {
            case "save":
                Saves.SaveNow();
                break;
            case "title":
                PauseMenu.QuitToTitleSkipConfirm();
                break;
            default:
                ProofLog.Fail($"unknown command: {command}");
                break;
        }
    }
}
