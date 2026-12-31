using RedLoader.Utils;
using SonsSdk;
using SonsSdk.Attributes;
using UnityEngine;

namespace ExpandedTestConsole;

/// <summary>Takes commands from console.ps1 one after another and writes one PASS or FAIL line for each.</summary>
public sealed class ConsoleMod : SonsMod, IOnUpdateReceiver
{
    private const float LookEvery = 0.1f, AskEvery = 0.5f;

    private Inbox _inbox;
    private string _allowFile;
    private float _nextLook;
    private Job _job;
    private string _line;

    protected override void OnSdkInitialized()
    {
        var folder = Path.Combine(LoaderEnvironment.UserDataDirectory, "ExpandedTestConsole");
        Directory.CreateDirectory(folder);
        ConsoleLog.Open(Path.Combine(folder, "console.log"));
        Goggles.Init(folder);
        try
        {
            _allowFile = Path.Combine(LoaderEnvironment.UserDataDirectory, "ExpandedProof", "allow.txt");
            _inbox = new Inbox(Path.Combine(folder, "commands"));
            ConsoleLog.Pass($"loaded: Expanded Test Console {Manifest?.Version}");
        }
        catch (Exception e)
        {
            ConsoleLog.Fail($"start: {e}");
            return;
        }

        try
        {
            HarmonyInstance.PatchAll(typeof(ConsoleMod).Assembly);
            Invites.Ready = true;
        }
        catch (Exception e)
        {
            // Only the commands guest and clicks need this.
            ConsoleLog.Fail($"start, patches: {e}");
        }
    }

    public void OnUpdate()
    {
        if (_inbox == null)
            return;
        Clicks.Update();
        Hold.Update();
        Tracker.Update();
        Frames.Update();
        var now = Time.realtimeSinceStartup;
        if (_job == null)
        {
            if (now < _nextLook)
                return;
            _nextLook = now + LookEvery;
            TakeCommand();
            return;
        }

        if (now >= _nextLook)
        {
            _nextLook = now + AskEvery;
            if (_inbox.IsAbandoned(ConsoleLog.CommandId, DateTime.UtcNow))
                _job.Cancel("cancelled, console.ps1 stopped waiting for it");
        }

        _job.Update(now);
        if (_job.Finished)
        {
            Finish(_job.Error);
            _nextLook = 0f;
        }
    }

    private void TakeCommand()
    {
        string id;
        bool expired;
        try
        {
            if (!_inbox.TryTake(DateTime.UtcNow, out id, out _line, out expired))
                return;
        }
        catch (IOException)
        {
            return; // Still being written: next time.
        }

        ConsoleLog.CommandId = id;
        if (expired)
        {
            Finish("older than 15 minutes, not run");
            return;
        }

        ConsoleLog.Info($"start: {_line}");
        try
        {
            SaveGuard.Require();
            _job = new Job(Commands.Create(_line, _allowFile));
        }
        catch (Exception e)
        {
            Finish(e is CommandFailed ? e.Message : e.ToString());
        }
    }

    private void Finish(string error)
    {
        if (error == null)
        {
            ConsoleLog.Pass(_line);
        }
        else
        {
            ConsoleLog.Info(DescribeScreen());
            ConsoleLog.Fail($"{_line}: {error}");
        }

        ConsoleLog.CommandId = null;
        _job = null;
    }

    private static string DescribeScreen()
    {
        try
        {
            return World.Status();
        }
        catch (Exception e)
        {
            return $"the state could not be read: {e.Message}";
        }
    }
}
