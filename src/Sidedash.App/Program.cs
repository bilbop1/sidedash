using Sidedash.Core.Storage;

namespace Sidedash.App;

internal static class Program
{
    /// <summary>
    /// Flags (diagnostics only):
    /// <c>--monitor NAME</c> overrides the configured EDID monitor name;
    /// <c>--layer=bottom</c> skips the WorkerW attach and uses the HWND_BOTTOM fallback;
    /// <c>--toggle-startup</c> flips "Start with Windows" exactly like the tray item, then exits.
    /// </summary>
    [STAThread]
    private static int Main(string[] args)
    {
        var dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sidedash");
        Log.Init(dataDir);

        if (args.Contains("--toggle-startup"))
        {
            StartupRegistration.Toggle();
            return 0;
        }

        using var single = new Mutex(initiallyOwned: true, @"Local\Sidedash.App.SingleInstance", out var first);
        if (!first)
        {
            Log.Info("another instance is running; exiting");
            return 0;
        }

        ApplicationConfiguration.Initialize();
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        Application.ThreadException += (_, e) => Log.Error("UI thread exception", e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Log.Error("unhandled exception", e.ExceptionObject as Exception);

        var config = ConfigStore.Load(dataDir);
        var monitor = ArgValue(args, "--monitor") ?? config.MonitorName;
        var webDir = Path.Combine(AppContext.BaseDirectory, "web");
        Log.Info($"start: pid {Environment.ProcessId}, monitor '{monitor}', web '{webDir}'");

        using var host = new TrayHost(new HostOptions(dataDir, webDir, monitor, AllowWorkerW: !args.Contains("--layer=bottom")));
        using var sources = new Sources.SourceHost(host, dataDir, config);
        Application.Run(host);
        return 0;
    }

    private static string? ArgValue(string[] args, string name)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }
}
