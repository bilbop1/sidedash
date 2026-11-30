using System.Runtime.InteropServices;
using Sidedash.Core.Shortcuts;

namespace Sidedash.App.Controls;

/// <summary>Sends a hotkey chord with SendInput: modifiers down, key down and up, modifiers up.</summary>
internal static class KeySender
{
    private const uint INPUT_KEYBOARD = 1;
    private const uint KEYEVENTF_KEYUP = 0x0002;
    private const ushort VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_MENU = 0x12, VK_LWIN = 0x5B;

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx, dy;
        public uint mouseData, dwFlags, time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk, wScan;
        public uint dwFlags, time;
        public IntPtr dwExtraInfo;
    }

    /// <summary>The union is sized by its largest member (MOUSEINPUT), which is what the native struct size depends on.</summary>
    [StructLayout(LayoutKind.Explicit)]
    private struct INPUT
    {
        [FieldOffset(0)] public uint type;
        [FieldOffset(8)] public MOUSEINPUT mi;
        [FieldOffset(8)] public KEYBDINPUT ki;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, INPUT[] inputs, int size);

    public static void Send(Hotkey key)
    {
        var mods = new List<ushort>();
        if (key.Ctrl) mods.Add(VK_CONTROL);
        if (key.Alt) mods.Add(VK_MENU);
        if (key.Shift) mods.Add(VK_SHIFT);
        if (key.Win) mods.Add(VK_LWIN);

        var inputs = new List<INPUT>();
        foreach (var m in mods) inputs.Add(Key(m, up: false));
        inputs.Add(Key(key.VirtualKey, up: false));
        inputs.Add(Key(key.VirtualKey, up: true));
        for (var i = mods.Count - 1; i >= 0; i--) inputs.Add(Key(mods[i], up: true));

        var sent = SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<INPUT>());
        if (sent != inputs.Count) Log.Info($"key sender: sent {sent} of {inputs.Count} events");
    }

    private static INPUT Key(ushort vk, bool up) => new()
    {
        type = INPUT_KEYBOARD,
        ki = new KEYBDINPUT { wVk = vk, dwFlags = up ? KEYEVENTF_KEYUP : 0 },
    };
}
