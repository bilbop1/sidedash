using NAudio.CoreAudioApi;

namespace Sidedash.App.Controls;

/// <summary>Mute state of the default capture endpoint (the one Windows calls "default" for apps).</summary>
internal static class MicMute
{
    public static bool IsMuted()
    {
        using var e = new MMDeviceEnumerator();
        using var mic = e.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console);
        return mic.AudioEndpointVolume.Mute;
    }

    /// <summary>Flips the mute and returns the new state.</summary>
    public static bool Toggle()
    {
        using var e = new MMDeviceEnumerator();
        using var mic = e.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console);
        var muted = !mic.AudioEndpointVolume.Mute;
        mic.AudioEndpointVolume.Mute = muted;
        return muted;
    }
}
