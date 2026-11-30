using System.Diagnostics;
using System.Text;

namespace Sidedash.App.Sources;

/// <summary>Runs a console tool hidden and returns its stdout, or null if it failed, is missing or timed out.</summary>
internal static class ProcessRunner
{
    public static async Task<string?> Run(string file, IEnumerable<string> args, int timeoutMs = 5000, CancellationToken ct = default)
    {
        var psi = new ProcessStartInfo(file)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        psi.Environment["GIT_OPTIONAL_LOCKS"] = "0"; // status must not take index.lock in the user's repos

        Process? p;
        try { p = Process.Start(psi); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { return null; }
        if (p is null) return null;

        using (p)
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(timeoutMs);
            try
            {
                var err = p.StandardError.ReadToEndAsync(cts.Token); // drained so a chatty tool can't block on a full pipe
                var output = await p.StandardOutput.ReadToEndAsync(cts.Token);
                await p.WaitForExitAsync(cts.Token);
                _ = err;
                return p.ExitCode == 0 ? output : null;
            }
            catch (OperationCanceledException)
            {
                try { p.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                ct.ThrowIfCancellationRequested();
                return null;
            }
        }
    }
}
