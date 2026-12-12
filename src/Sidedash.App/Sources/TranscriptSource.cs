using System.Diagnostics;
using System.Text.Json;
using Sidedash.Core.Common;
using Sidedash.Core.Lifecycle;

namespace Sidedash.App.Sources;

/// <summary>Optional local audio history controls. Polling never starts capture.</summary>
internal sealed class TranscriptSource
{
    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeskTranscript");
    private static readonly string Launcher = Path.Combine(Folder, "DeskTranscript.exe");
    private static readonly string Status = Path.Combine(Folder, "status.json");
    private readonly SourceEnv _env;
    private long _nextStart;
    private long _nextCopy;
    public Poller<TranscriptStatus> Poller { get; }

    public TranscriptSource(SourceEnv env, CommandRouter router)
    {
        _env = env;
        // Keep Stop usable even if the optional deck HTTP bridge is offline.
        Poller = new Poller<TranscriptStatus>("transcript", TimeSpan.FromSeconds(5),
            _ => Task.FromResult(Read()), env.Bridge, env.Time);
        router.Register("transcript.control", Dispatch);
    }

    private TranscriptStatus Read()
    {
        if (!File.Exists(Launcher)) return TranscriptStatus.Off(false);
        if (!File.Exists(Status)) return TranscriptStatus.Off(true);
        try
        {
            using var stream = File.Open(Status, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length > 8192) return TranscriptStatus.Off(false);
            return TranscriptStatus.Read(stream, _env.Time.GetUtcNow());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return TranscriptStatus.Off(false);
        }
    }

    private void Dispatch(JsonElement args)
    {
        if (!_env.Config().DeckTranscriptEnabled) return;
        var snapshot = Read();
        if (!snapshot.Available) { Reject("Transcript worker unavailable"); return; }
        var argv = snapshot.Arguments(args);
        if (argv is null) { Reject("Transcript not ready"); return; }
        var now = Environment.TickCount64;
        if (argv[0] == "start" && now < _nextStart) { Reject("Already starting"); return; }
        if (argv[0] == "copy" && now < _nextCopy) { Reject("Already copying"); return; }

        var start = new ProcessStartInfo(Launcher)
        {
            WorkingDirectory = Folder,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
        };
        foreach (var arg in argv) start.ArgumentList.Add(arg);
        try
        {
            using var process = Process.Start(start);
            if (process is null) { Reject("Worker launch failed"); return; }
            if (argv[0] == "start") _nextStart = now + 8000;
            if (argv[0] == "copy") _nextCopy = now + 1500;
            Poller.KickAfter(TimeSpan.FromMilliseconds(500));
            Poller.KickAfter(TimeSpan.FromSeconds(2));
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            Reject("Worker launch failed");
        }
    }

    private void Reject(string notice)
    {
        _env.Bridge.PostTransient(new CardMessage("transcriptIssue", new { notice }, _env.Time.GetUtcNow(), false, null));
        Poller.Kick();
    }
}
