using System.Diagnostics;
using System.Globalization;
using System.Text;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Sidedash.App.Sources;

/// <summary>
/// Captures live desktop audio via system-wide WASAPI loopback, runs a 1024-point Hann-windowed FFT,
/// and streams 16 logarithmic frequency bands (~30 Hz to ~16 kHz) at ~60 fps to the page
/// for the Petru-style rainbow LED visualizer.
/// Automatically follows default audio output device changes, drains cleanly on mute/silence
/// (e.g. Wispr Flow / audio ducking), and goes idle when silent.
/// </summary>
internal sealed class SpectrumSource : IDisposable
{
    private const int FftSize = 2048;
    private const int BandCount = 56;
    private const int FrameMs = 16; // ~60 fps for snappy zero-lag beat response
    private const int DeviceCheckMs = 3000;
    private const int StallTimeoutMs = 120; // drop to idle quickly when audio stops/mutes
    private const float SilenceThreshold = 0.00025f;

    private static readonly float[] Hann = BuildHann(FftSize);

    private readonly Bridge _bridge;
    private readonly object _lock = new();
    private readonly SemaphoreSlim _captureGate = new(1, 1);
    private readonly float[] _ring = new float[FftSize];
    private readonly float[] _re = new float[FftSize];
    private readonly float[] _im = new float[FftSize];
    private readonly float[] _bands = new float[BandCount];
    private readonly StringBuilder _sb = new(768);
    private readonly System.Threading.Timer _timer;
    private readonly System.Threading.Timer _deviceWatch;
    private readonly CaptureDataAvailableHandler _dataHandler;

    private WasapiRecorder? _recorder;
    private string? _deviceId;
    private int _ringPos;
    private int _sampleRate = 48000;
    private float _agcPeak = 0.24f;
    private long _lastSoundTicks;
    private long _lastPacketTicks;
    private int _inTick;
    private bool _wasActive;
    private bool _pausedForGame;
    private bool _loggedFirstSignal;
    private bool _disposed;

    public SpectrumSource(Bridge bridge)
    {
        _bridge = bridge;
        _dataHandler = (buffer, flags, _, _) => OnAudioData(buffer, flags);
        _timer = new System.Threading.Timer(_ => OnTick());
        _deviceWatch = new System.Threading.Timer(_ => _ = CheckDeviceAsync());
    }

    public void Start()
    {
        if (_disposed) return;
        if (IsCs2Running())
        {
            _pausedForGame = true;
            Log.Info("spectrum: paused at startup (cs2 running)");
        }
        else
        {
            _ = StartCaptureAsync();
            _timer.Change(FrameMs, FrameMs);
        }
        _deviceWatch.Change(DeviceCheckMs, DeviceCheckMs);
    }

    private static bool IsCs2Running()
    {
        Process[] procs;
        try { procs = Process.GetProcessesByName("cs2"); }
        catch { return false; }
        var running = procs.Length > 0;
        foreach (var p in procs) p.Dispose();
        return running;
    }

    private static string? GetDefaultRenderDeviceId()
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using var dev = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            return dev.ID;
        }
        catch
        {
            return null;
        }
    }

    private async Task CheckDeviceAsync()
    {
        if (_disposed) return;

        var cs2Running = IsCs2Running();
        if (cs2Running)
        {
            if (!_pausedForGame)
            {
                await _captureGate.WaitAsync().ConfigureAwait(false);
                try
                {
                    if (_disposed || _pausedForGame) return;
                    _pausedForGame = true;
                    _timer.Change(Timeout.Infinite, Timeout.Infinite);
                    StopCapture();
                    ClearRing();
                    _wasActive = false;
                    _bridge.PostRaw("{\"type\":\"spectrum\",\"active\":false,\"bands\":[]}");
                    Log.Info("spectrum: paused (cs2 running)");
                }
                finally
                {
                    _captureGate.Release();
                }
            }
            return;
        }

        if (_pausedForGame)
        {
            _pausedForGame = false;
            Log.Info("spectrum: resuming (cs2 closed)");
            await StartCaptureAsync().ConfigureAwait(false);
            if (!_disposed && !_pausedForGame) _timer.Change(FrameMs, FrameMs);
            return;
        }

        var currentDefault = GetDefaultRenderDeviceId();
        var rec = _recorder;
        var needsRestart = rec is null
            || rec.CaptureState != CaptureState.Capturing
            || (currentDefault is not null && !string.Equals(currentDefault, _deviceId, StringComparison.OrdinalIgnoreCase));

        if (needsRestart)
        {
            if (currentDefault is not null && !string.Equals(currentDefault, _deviceId, StringComparison.OrdinalIgnoreCase))
                Log.Info("spectrum: default audio output device changed; rebinding loopback");
            await StartCaptureAsync().ConfigureAwait(false);
        }
    }

    private async Task StartCaptureAsync()
    {
        if (_disposed) return;
        await _captureGate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed) return;
            StopCapture();
            _loggedFirstSignal = false;
            ClearRing();

            var defaultId = GetDefaultRenderDeviceId();
            var recorder = await new WasapiRecorderBuilder()
                .WithLoopbackCapture()
                .WithBufferLength(20)
                .BuildAsync()
                .ConfigureAwait(false);

            if (_disposed)
            {
                try { recorder.Dispose(); } catch { }
                return;
            }

            _deviceId = defaultId;
            _sampleRate = recorder.WaveFormat.SampleRate > 0 ? recorder.WaveFormat.SampleRate : 48000;
            recorder.DataAvailable += _dataHandler;
            recorder.RecordingStopped += OnRecordingStopped;
            recorder.StartRecording();
            _recorder = recorder;
            Log.Info($"spectrum: system loopback started ({_sampleRate} Hz, {recorder.WaveFormat.Channels} ch, 20ms buf)");
        }
        catch (Exception ex)
        {
            Log.Error("spectrum: capture start failed", ex);
        }
        finally
        {
            _captureGate.Release();
        }
    }

    private void ClearRing()
    {
        lock (_lock)
        {
            Array.Clear(_ring);
            _ringPos = 0;
        }
    }

    private void StopCapture()
    {
        if (_recorder is not { } rec) return;
        _recorder = null;
        rec.DataAvailable -= _dataHandler;
        rec.RecordingStopped -= OnRecordingStopped;
        try { rec.StopRecording(); } catch { }
        try { rec.Dispose(); } catch { }
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        if (_disposed || _pausedForGame) return;
        if (e.Exception is not null)
            Log.Error("spectrum: loopback stopped with error; will retry", e.Exception);
        _ = Task.Delay(1500).ContinueWith(_ =>
        {
            if (!_disposed && !_pausedForGame) return StartCaptureAsync();
            return Task.CompletedTask;
        }, TaskScheduler.Default).Unwrap();
    }

    private void OnAudioData(ReadOnlySpan<byte> buffer, AudioClientBufferFlags flags)
    {
        if (_disposed || buffer.Length <= 0 || _recorder is null) return;

        var fmt = _recorder.WaveFormat;
        var channels = Math.Max(1, fmt.Channels);
        var bytesPerSample = fmt.BitsPerSample / 8;
        if (bytesPerSample <= 0) return;

        var frameBytes = bytesPerSample * channels;
        var frames = buffer.Length / frameBytes;
        if (frames <= 0) return;

        Volatile.Write(ref _lastPacketTicks, Environment.TickCount64);

        // When WASAPI flags Silent (e.g. system mute / Wispr Flow ducking), feed zeros into the ring
        // buffer so the FFT drains cleanly in ~21ms instead of freezing on stale samples.
        if ((flags & AudioClientBufferFlags.Silent) != 0)
        {
            lock (_lock)
            {
                int count = Math.Min(frames, FftSize);
                for (int f = 0; f < count; f++)
                {
                    _ring[_ringPos] = 0f;
                    _ringPos = (_ringPos + 1) & (FftSize - 1);
                }
            }
            return;
        }

        var isFloat = fmt.Encoding == WaveFormatEncoding.IeeeFloat || fmt.BitsPerSample == 32;
        float peakAbs = 0f;

        lock (_lock)
        {
            for (int f = 0; f < frames; f++)
            {
                float sum = 0f;
                int baseOff = f * frameBytes;
                for (int c = 0; c < channels; c++)
                {
                    int off = baseOff + c * bytesPerSample;
                    float s = isFloat
                        ? BitConverter.ToSingle(buffer.Slice(off, 4))
                        : BitConverter.ToInt16(buffer.Slice(off, 2)) / 32768f;
                    sum += s;
                }
                float mono = sum / channels;
                float a = MathF.Abs(mono);
                if (a > peakAbs) peakAbs = a;
                _ring[_ringPos] = mono;
                _ringPos = (_ringPos + 1) & (FftSize - 1);
            }
        }

        if (peakAbs > SilenceThreshold)
        {
            Volatile.Write(ref _lastSoundTicks, Environment.TickCount64);
            if (!_loggedFirstSignal)
            {
                _loggedFirstSignal = true;
                Log.Info($"spectrum: receiving live audio (peak={peakAbs:0.0000})");
            }
        }
    }

    private void OnTick()
    {
        if (_disposed || Interlocked.Exchange(ref _inTick, 1) == 1) return;
        try
        {
            OnTickCore();
        }
        catch (Exception ex)
        {
            Log.Error("spectrum: tick failed", ex);
        }
        finally
        {
            Volatile.Write(ref _inTick, 0);
        }
    }

    private void OnTickCore()
    {
        if (_disposed) return;

        var now = Environment.TickCount64;
        var lastSound = Volatile.Read(ref _lastSoundTicks);
        var lastPacket = Volatile.Read(ref _lastPacketTicks);
        // Active only while fresh audio packets are arriving AND non-silent audio occurred recently.
        var active = lastSound > 0
            && lastPacket > 0
            && (now - lastPacket) < StallTimeoutMs
            && (now - lastSound) < StallTimeoutMs;

        if (!active)
        {
            if (_wasActive)
            {
                _wasActive = false;
                ClearRing();
                _bridge.PostRaw("{\"type\":\"spectrum\",\"active\":false,\"bands\":[]}");
            }
            return;
        }

        _wasActive = true;

        // Copy ring buffer in chronological order and apply Hann window.
        lock (_lock)
        {
            int pos = _ringPos;
            for (int i = 0; i < FftSize; i++)
            {
                _re[i] = _ring[(pos + i) & (FftSize - 1)] * Hann[i];
                _im[i] = 0f;
            }
        }

        Fft(_re, _im);

        // 56 distinct bands starting from 0 Hz up to ~10 kHz (4096-pt FFT = 11.7 Hz/bin) with fractional-bin interpolation
        // so every bar is independent and never collapses onto duplicate bins.
        float maxHz = MathF.Min(10000f, _sampleRate * 0.42f);
        float binHz = (float)_sampleRate / FftSize;
        int half = FftSize / 2;
        const float curveK = 28f;
        float curveDenom = MathF.Pow(1f + curveK, 1.85f) - 1f;

        float frameMax = 0f;
        for (int b = 0; b < BandCount; b++)
        {
            float t = (float)b / (BandCount - 1);
            float u0 = (float)b / BandCount;
            float u1 = (float)(b + 1) / BandCount;
            float f0 = maxHz * (MathF.Pow(1f + curveK * u0, 1.85f) - 1f) / curveDenom;
            float f1 = maxHz * (MathF.Pow(1f + curveK * u1, 1.85f) - 1f) / curveDenom;
            float fi0 = f0 / binHz;
            float fi1 = f1 / binHz;

            float mag;
            if (fi1 - fi0 < 1.25f)
            {
                // Sub-bin width: linearly interpolate at the band center so every bar is unique.
                float fc = Math.Clamp((fi0 + fi1) * 0.5f, 1f, half - 1.001f);
                int k0 = (int)fc;
                float frac = fc - k0;
                float m0 = MathF.Sqrt(_re[k0] * _re[k0] + _im[k0] * _im[k0]);
                float m1 = MathF.Sqrt(_re[k0 + 1] * _re[k0 + 1] + _im[k0 + 1] * _im[k0 + 1]);
                mag = (m0 * (1f - frac) + m1 * frac) / (FftSize * 0.24f);
            }
            else
            {
                int i0 = Math.Clamp((int)MathF.Floor(fi0), 1, half - 1);
                int i1 = Math.Clamp((int)MathF.Ceiling(fi1), i0 + 1, half);
                float sumSq = 0f;
                float binPeak = 0f;
                for (int i = i0; i < i1; i++)
                {
                    float m2 = _re[i] * _re[i] + _im[i] * _im[i];
                    sumSq += m2;
                    if (m2 > binPeak) binPeak = m2;
                }
                float rms = MathF.Sqrt(sumSq / (i1 - i0));
                mag = (MathF.Sqrt(binPeak) * 0.72f + rms * 0.28f) / (FftSize * 0.24f);
            }

            float db = 20f * MathF.Log10(mag + 1e-6f) + 12f * t;
            float val = Math.Clamp((db + 54f) / 38f, 0f, 1f);
            _bands[b] = val;
            if (val > frameMax) frameMax = val;
        }

        // Fast-enough AGC to keep every track punchy without flattening dynamics.
        if (frameMax > _agcPeak) _agcPeak = _agcPeak * 0.75f + frameMax * 0.25f;
        else _agcPeak = MathF.Max(0.45f, _agcPeak * 0.996f);

        _sb.Clear();
        _sb.Append("{\"type\":\"spectrum\",\"active\":true,\"bands\":[");
        for (int b = 0; b < BandCount; b++)
        {
            if (b > 0) _sb.Append(',');
            float norm = Math.Clamp(_bands[b] / _agcPeak, 0f, 1f);
            norm = MathF.Pow(norm, 1.22f);
            _sb.Append(norm.ToString("0.###", CultureInfo.InvariantCulture));
        }
        _sb.Append("]}");

        _bridge.PostRaw(_sb.ToString());
    }

    private static float[] BuildHann(int n)
    {
        var w = new float[n];
        for (int i = 0; i < n; i++)
            w[i] = 0.5f * (1f - MathF.Cos(2f * MathF.PI * i / (n - 1)));
        return w;
    }

    /// <summary>In-place iterative Radix-2 Cooley-Tukey FFT.</summary>
    private static void Fft(float[] re, float[] im)
    {
        int n = re.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j)
            {
                (re[i], re[j]) = (re[j], re[i]);
                (im[i], im[j]) = (im[j], im[i]);
            }
        }

        for (int len = 2; len <= n; len <<= 1)
        {
            float ang = -2f * MathF.PI / len;
            float wLenRe = MathF.Cos(ang);
            float wLenIm = MathF.Sin(ang);
            int half = len >> 1;

            for (int i = 0; i < n; i += len)
            {
                float wRe = 1f, wIm = 0f;
                for (int j = 0; j < half; j++)
                {
                    int u = i + j;
                    int v = u + half;
                    float tRe = re[v] * wRe - im[v] * wIm;
                    float tIm = re[v] * wIm + im[v] * wRe;
                    re[v] = re[u] - tRe;
                    im[v] = im[u] - tIm;
                    re[u] += tRe;
                    im[u] += tIm;
                    float nextRe = wRe * wLenRe - wIm * wLenIm;
                    wIm = wRe * wLenIm + wIm * wLenRe;
                    wRe = nextRe;
                }
            }
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _timer.Dispose();
        _deviceWatch.Dispose();
        StopCapture();
        _captureGate.Dispose();
    }
}
