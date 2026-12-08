using System.Runtime.InteropServices;

namespace ResolucaoValorant;

public sealed record DisplayInfo(
    string DeviceName, string DisplayLabel, int Width, int Height, int RefreshRate);

public static class DisplayManager
{
    private const int EnumCurrentSettings = -1;
    private const int DisplayChangeSuccessful = 0;
    private const int CdsTest = 2;
    private const uint DmPelsWidth = 0x00080000;
    private const uint DmPelsHeight = 0x00100000;
    private const uint MonitorInfofPrimary = 1;

    public static IReadOnlyList<DisplayInfo> GetDisplays()
    {
        var displays = new List<DisplayInfo>();
        Exception? enumerationError = null;
        MonitorEnumProc callback = (monitor, _, _, _) =>
        {
            var info = new MonitorInfoEx { Size = Marshal.SizeOf<MonitorInfoEx>() };
            if (!GetMonitorInfo(monitor, ref info))
            {
                enumerationError = new InvalidOperationException(
                    "Não foi possível obter as informações de um monitor.");
                return false;
            }

            DevMode mode;
            try
            {
                mode = GetCurrentMode(info.DeviceName);
            }
            catch (InvalidOperationException exception)
            {
                enumerationError = exception;
                return false;
            }

            var primary = (info.Flags & MonitorInfofPrimary) != 0;
            var index = info.DeviceName.Replace(@"\\.\DISPLAY", string.Empty, StringComparison.Ordinal);
            var monitorName = primary ? "Monitor principal" : $"Monitor {index}";
            var refreshRate = mode.DisplayFrequency > 0
                ? $" @ {mode.DisplayFrequency} Hz"
                : string.Empty;
            var label = $"{monitorName}  ·  {mode.PelsWidth}x{mode.PelsHeight}{refreshRate}";
            displays.Add(new DisplayInfo(info.DeviceName, label, (int)mode.PelsWidth,
                (int)mode.PelsHeight, (int)mode.DisplayFrequency));
            return true;
        };

        var enumerationSucceeded = EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, callback, IntPtr.Zero);
        if (enumerationError is not null)
        {
            throw enumerationError;
        }

        if (!enumerationSucceeded || displays.Count == 0)
        {
            throw new InvalidOperationException("Nenhum monitor disponível foi encontrado.");
        }

        return displays;
    }

    public static DisplayResolution GetResolution(string deviceName)
    {
        var mode = GetCurrentMode(deviceName);
        return new DisplayResolution((int)mode.PelsWidth, (int)mode.PelsHeight);
    }

    public static void SetResolution(string deviceName, int width, int height)
    {
        if (width <= 0 || height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "A resolução deve ter valores positivos.");
        }

        var currentMode = GetCurrentMode(deviceName);
        if (currentMode.PelsWidth == (uint)width &&
            currentMode.PelsHeight == (uint)height)
        {
            return;
        }

        var testMode = GetCurrentMode(deviceName);
        SetDimensions(ref testMode, width, height);
        var testResult = ChangeDisplaySettingsEx(deviceName, ref testMode, IntPtr.Zero,
            CdsTest, IntPtr.Zero);
        if (testResult != DisplayChangeSuccessful)
        {
            throw new InvalidOperationException(
                $"O monitor não aceita a resolução {width}x{height} (código {testResult}).");
        }

        var mode = GetCurrentMode(deviceName);
        SetDimensions(ref mode, width, height);
        var result = ChangeDisplaySettingsEx(deviceName, ref mode, IntPtr.Zero, 0, IntPtr.Zero);
        if (result != DisplayChangeSuccessful)
        {
            throw new InvalidOperationException(
                $"Não foi possível aplicar a resolução {width}x{height} (código {result}).");
        }
    }

    private static void SetDimensions(ref DevMode mode, int width, int height)
    {
        mode.PelsWidth = (uint)width;
        mode.PelsHeight = (uint)height;
        mode.Fields = DmPelsWidth | DmPelsHeight;
    }

    private static DevMode GetCurrentMode(string deviceName)
    {
        var mode = DevMode.Create();
        if (!EnumDisplaySettings(deviceName, EnumCurrentSettings, ref mode))
        {
            throw new InvalidOperationException($"Não foi possível consultar a resolução de {deviceName}.");
        }

        return mode;
    }

    private delegate bool MonitorEnumProc(IntPtr monitor, IntPtr hdc, IntPtr rect, IntPtr data);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfoEx
    {
        public int Size;
        public NativeRect Monitor;
        public NativeRect Work;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string DeviceName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DevMode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string DeviceName;
        public ushort SpecVersion;
        public ushort DriverVersion;
        public ushort Size;
        public ushort DriverExtra;
        public uint Fields;
        public int PositionX;
        public int PositionY;
        public uint DisplayOrientation;
        public uint DisplayFixedOutput;
        public short Color;
        public short Duplex;
        public short YResolution;
        public short TTOption;
        public short Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string FormName;
        public ushort LogPixels;
        public uint BitsPerPel;
        public uint PelsWidth;
        public uint PelsHeight;
        public uint DisplayFlags;
        public uint DisplayFrequency;
        public uint ICMMethod;
        public uint ICMIntent;
        public uint MediaType;
        public uint DitherType;
        public uint Reserved1;
        public uint Reserved2;
        public uint PanningWidth;
        public uint PanningHeight;

        public static DevMode Create() => new()
        {
            Size = (ushort)Marshal.SizeOf<DevMode>(),
            DeviceName = string.Empty,
            FormName = string.Empty
        };
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clipRect,
        MonitorEnumProc callback, IntPtr data);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfoEx info);

    [DllImport("user32.dll", EntryPoint = "EnumDisplaySettingsW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplaySettings(string deviceName, int modeNumber, ref DevMode mode);

    [DllImport("user32.dll", EntryPoint = "ChangeDisplaySettingsExW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int ChangeDisplaySettingsEx(string deviceName, ref DevMode mode,
        IntPtr window, int flags, IntPtr parameter);
}

public sealed record DisplayResolution(int Width, int Height);
