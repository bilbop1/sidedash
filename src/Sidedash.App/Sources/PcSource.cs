using Windows.Networking.Connectivity;
using System.Runtime.InteropServices;
using Sidedash.Core.Common;

namespace Sidedash.App.Sources;

/// <summary>CPU % from GetSystemTimes deltas between polls, GPU temperature from nvidia-smi (null when absent), free space on C:, network up/down.</summary>
internal sealed class PcSource
{
    [StructLayout(LayoutKind.Sequential)]
    private struct FILETIME
    {
        public uint Low, High;
        public readonly ulong Value => ((ulong)High << 32) | Low;
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemTimes(out FILETIME idle, out FILETIME kernel, out FILETIME user);

    private ulong _idle, _total;
    private bool _haveBaseline;

    public Poller<PcCard> Poller { get; }

    public PcSource(SourceEnv env)
    {
        Poller = new Poller<PcCard>("pc", TimeSpan.FromSeconds(env.Config().PcIntervalSec), Fetch, env.Bridge, env.Time);
    }

    private async Task<PcCard> Fetch(CancellationToken ct)
    {
        var cpu = SampleCpu();
        var gpu = await GpuTemp(ct);
        var free = 0;
        try { free = (int)(new DriveInfo("C").AvailableFreeSpace / (1024L * 1024 * 1024)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        return new PcCard(cpu, gpu, free, HasInternet());
    }

    /// <summary>True only when Windows reports real internet access (a link with no route out is "offline").</summary>
    private static bool HasInternet()
    {
        try
        {
            return NetworkInformation.GetInternetConnectionProfile()?.GetNetworkConnectivityLevel()
                == NetworkConnectivityLevel.InternetAccess;
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException)
        {
            return false;
        }
    }

    private int SampleCpu()
    {
        if (!GetSystemTimes(out var idle, out var kernel, out var user)) return 0;
        var idleNow = idle.Value;
        var totalNow = kernel.Value + user.Value; // kernel time already includes idle time
        var pct = 0;
        if (_haveBaseline && totalNow > _total)
        {
            var dTotal = totalNow - _total;
            var dIdle = idleNow - _idle;
            pct = (int)Math.Round(100.0 * (dTotal - Math.Min(dIdle, dTotal)) / dTotal);
        }
        (_idle, _total, _haveBaseline) = (idleNow, totalNow, true);
        return Math.Clamp(pct, 0, 100);
    }

    private static async Task<int?> GpuTemp(CancellationToken ct)
    {
        var o = await ProcessRunner.Run("nvidia-smi",
            ["--query-gpu=temperature.gpu", "--format=csv,noheader,nounits"], 5000, ct);
        var first = o?.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim();
        return int.TryParse(first, out var t) ? t : null;
    }
}
