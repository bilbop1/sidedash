using System.Management;
using System.Runtime.InteropServices;

namespace Sidedash.App;

/// <summary>Finds a monitor by its EDID friendly name, never by display index.</summary>
internal static class MonitorLocator
{
    private const uint QDC_ONLY_ACTIVE_PATHS = 2;
    private const int DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME = 1;
    private const int DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct LUID { public uint LowPart; public int HighPart; }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_PATH_SOURCE_INFO
    {
        public LUID adapterId; public uint id; public uint modeInfoIdx; public uint statusFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_RATIONAL { public uint Numerator; public uint Denominator; }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_PATH_TARGET_INFO
    {
        public LUID adapterId; public uint id; public uint modeInfoIdx; public uint outputTechnology;
        public uint rotation; public uint scaling; public DISPLAYCONFIG_RATIONAL refreshRate;
        public uint scanLineOrdering; [MarshalAs(UnmanagedType.Bool)] public bool targetAvailable; public uint statusFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_PATH_INFO
    {
        public DISPLAYCONFIG_PATH_SOURCE_INFO sourceInfo;
        public DISPLAYCONFIG_PATH_TARGET_INFO targetInfo;
        public uint flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_MODE_INFO
    {
        public uint infoType; public uint id; public LUID adapterId;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 48)] public byte[] padding;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_DEVICE_INFO_HEADER
    {
        public int type; public uint size; public LUID adapterId; public uint id;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DISPLAYCONFIG_SOURCE_DEVICE_NAME
    {
        public DISPLAYCONFIG_DEVICE_INFO_HEADER header;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string viewGdiDeviceName;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DISPLAYCONFIG_TARGET_DEVICE_NAME
    {
        public DISPLAYCONFIG_DEVICE_INFO_HEADER header;
        public uint flags; public uint outputTechnology; public ushort edidManufactureId; public ushort edidProductCodeId;
        public uint connectorInstance;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string monitorFriendlyDeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string monitorDevicePath;
    }

    [DllImport("user32.dll")]
    private static extern int GetDisplayConfigBufferSizes(uint flags, out uint numPathArrayElements, out uint numModeInfoArrayElements);

    [DllImport("user32.dll")]
    private static extern int QueryDisplayConfig(uint flags, ref uint numPathArrayElements, [Out] DISPLAYCONFIG_PATH_INFO[] pathArray,
        ref uint numModeInfoArrayElements, [Out] DISPLAYCONFIG_MODE_INFO[] modeInfoArray, IntPtr currentTopologyId);

    [DllImport("user32.dll")]
    private static extern int DisplayConfigGetDeviceInfo(ref DISPLAYCONFIG_SOURCE_DEVICE_NAME requestPacket);

    [DllImport("user32.dll")]
    private static extern int DisplayConfigGetDeviceInfo(ref DISPLAYCONFIG_TARGET_DEVICE_NAME requestPacket);

    /// <summary>
    /// Bounds (physical pixels, virtual-screen coordinates) of the active monitor whose EDID
    /// <c>UserFriendlyName</c> equals <paramref name="monitorName"/>, or null when it is not connected and enabled.
    /// Never falls back to another monitor.
    /// </summary>
    public static Rectangle? Find(string monitorName)
    {
        if (string.IsNullOrWhiteSpace(monitorName)) return null;

        // Primary: Win32 CCD (QueryDisplayConfig) reads EDID friendly names straight from the display driver
        // with zero WMI dependency (immune to WmiMonitorID ManagementException: Not supported).
        var ccd = FindViaDisplayConfig(monitorName);
        if (ccd is not null) return ccd;

        var instances = FindInstances(monitorName);
        if (instances.Count == 0) return null;

        // Interface names look like \\?\DISPLAY#CYS0091#5&34fc8149&0&UID4357#{e6f07b5f-...}.
        var outputs = Screen.AllScreens
            .SelectMany(s => MonitorInterfaces(s.DeviceName).Select(i => (Screen: s, Interface: i)))
            .ToList();

        // Exact instance first (tells two identical panels apart), then the PnP code the brief keys on.
        // Use WorkingArea so a vertical/docked taskbar on the side monitor never clips the edge.
        foreach (var (_, path) in instances)
            foreach (var o in outputs)
                if (o.Interface.Contains(path, StringComparison.OrdinalIgnoreCase)) return o.Screen.WorkingArea;

        foreach (var (code, _) in instances)
            foreach (var o in outputs)
                if (o.Interface.Contains($"#{code}#", StringComparison.OrdinalIgnoreCase)) return o.Screen.WorkingArea;

        return null;
    }

    private static Rectangle? FindViaDisplayConfig(string monitorName)
    {
        try
        {
            if (GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out var pathCount, out var modeCount) != 0 || pathCount == 0)
                return null;

            var paths = new DISPLAYCONFIG_PATH_INFO[pathCount];
            var modes = new DISPLAYCONFIG_MODE_INFO[modeCount];
            if (QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero) != 0)
                return null;

            var screens = Screen.AllScreens;
            for (var i = 0; i < pathCount; i++)
            {
                var target = new DISPLAYCONFIG_TARGET_DEVICE_NAME
                {
                    header = new DISPLAYCONFIG_DEVICE_INFO_HEADER
                    {
                        type = DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME,
                        size = (uint)Marshal.SizeOf<DISPLAYCONFIG_TARGET_DEVICE_NAME>(),
                        adapterId = paths[i].targetInfo.adapterId,
                        id = paths[i].targetInfo.id,
                    }
                };
                if (DisplayConfigGetDeviceInfo(ref target) != 0) continue;

                var friendly = (target.monitorFriendlyDeviceName ?? "").Trim();
                if (!string.Equals(friendly, monitorName, StringComparison.OrdinalIgnoreCase)) continue;

                var source = new DISPLAYCONFIG_SOURCE_DEVICE_NAME
                {
                    header = new DISPLAYCONFIG_DEVICE_INFO_HEADER
                    {
                        type = DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME,
                        size = (uint)Marshal.SizeOf<DISPLAYCONFIG_SOURCE_DEVICE_NAME>(),
                        adapterId = paths[i].sourceInfo.adapterId,
                        id = paths[i].sourceInfo.id,
                    }
                };
                if (DisplayConfigGetDeviceInfo(ref source) != 0) continue;

                var gdi = (source.viewGdiDeviceName ?? "").Trim();
                foreach (var s in screens)
                {
                    if (string.Equals(s.DeviceName, gdi, StringComparison.OrdinalIgnoreCase))
                        return s.WorkingArea;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error("QueryDisplayConfig monitor lookup failed", ex);
        }
        return null;
    }

    /// <summary>
    /// WMI monitors with the given friendly name, as (PnP code, interface-style instance path).
    /// InstanceName looks like <c>DISPLAY\CYS0091\5&amp;34fc8149&amp;0&amp;UID4357_0</c>.
    /// </summary>
    private static List<(string PnpCode, string InstancePath)> FindInstances(string monitorName)
    {
        var found = new List<(string, string)>();
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\wmi", "SELECT InstanceName, UserFriendlyName FROM WmiMonitorID");
            using var results = searcher.Get();
            foreach (var mo in results)
            {
                using (mo)
                {
                    var name = DecodeEdidString(mo["UserFriendlyName"]);
                    if (!string.Equals(name, monitorName, StringComparison.OrdinalIgnoreCase)) continue;
                    if (mo["InstanceName"] is not string instance) continue;

                    var parts = instance.Split('\\');
                    if (parts.Length < 3 || parts[1].Length == 0) continue;
                    var tail = parts[2];
                    var underscore = tail.LastIndexOf('_');
                    if (underscore > 0) tail = tail[..underscore];
                    found.Add((parts[1], $"{parts[0]}#{parts[1]}#{tail}#"));
                }
            }
        }
        catch (ManagementException ex)
        {
            Log.Error("WmiMonitorID query failed", ex);
        }
        catch (System.Runtime.InteropServices.COMException ex)
        {
            Log.Error("WmiMonitorID query failed", ex);
        }
        return found;
    }

    private static string DecodeEdidString(object? value) => value switch
    {
        ushort[] chars => new string(chars.TakeWhile(c => c != 0).Select(c => (char)c).ToArray()).Trim(),
        string s => s.Trim(),
        _ => "",
    };

    /// <summary>Device interface names of the active monitors attached to an adapter output like <c>\\.\DISPLAY3</c>.</summary>
    private static IEnumerable<string> MonitorInterfaces(string adapterDeviceName)
    {
        for (uint i = 0; ; i++)
        {
            var dd = new Native.DISPLAY_DEVICE { cb = System.Runtime.InteropServices.Marshal.SizeOf<Native.DISPLAY_DEVICE>() };
            if (!Native.EnumDisplayDevices(adapterDeviceName, i, ref dd, Native.EDD_GET_DEVICE_INTERFACE_NAME)) yield break;
            if ((dd.StateFlags & Native.DISPLAY_DEVICE_ACTIVE) != 0 && !string.IsNullOrEmpty(dd.DeviceID))
                yield return dd.DeviceID;
        }
    }
}
