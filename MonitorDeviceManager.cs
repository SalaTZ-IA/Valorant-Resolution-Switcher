using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace ResolucaoValorant;

public sealed record MonitorDevice(string InstanceId, string FriendlyName);

public sealed record DeviceOperationResult(string InstanceId, bool Succeeded, string Message);

public sealed class MonitorDeviceManager
{
    private static readonly Guid MonitorClassGuid =
        new("4d36e96e-e325-11ce-bfc1-08002be10318");

    private const uint DigcfPresent = 0x00000002;
    private const uint SpdrpDeviceDesc = 0x00000000;
    private const uint SpdrpFriendlyName = 0x0000000C;
    private const int ErrorNoMoreItems = 259;

    public IReadOnlyList<MonitorDevice> GetPresentMonitors()
    {
        var devices = new List<MonitorDevice>();
        var monitorClassGuid = MonitorClassGuid;
        var deviceInfoSet = SetupDiGetClassDevs(ref monitorClassGuid, IntPtr.Zero,
            IntPtr.Zero, DigcfPresent);
        if (deviceInfoSet == new IntPtr(-1))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(),
                "Não foi possível consultar os dispositivos de monitor.");
        }

        try
        {
            for (var index = 0; ; index++)
            {
                var deviceInfo = new SpDevInfoData
                {
                    Size = Marshal.SizeOf<SpDevInfoData>()
                };
                if (!SetupDiEnumDeviceInfo(deviceInfoSet, index, ref deviceInfo))
                {
                    var error = Marshal.GetLastWin32Error();
                    if (error == ErrorNoMoreItems)
                    {
                        break;
                    }

                    throw new Win32Exception(error, "Falha ao enumerar dispositivos de monitor.");
                }

                var instanceId = new StringBuilder(512);
                if (!SetupDiGetDeviceInstanceId(deviceInfoSet, ref deviceInfo,
                        instanceId, instanceId.Capacity, out _))
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error(),
                        "Não foi possível ler o identificador de um monitor.");
                }

                var friendlyName = GetDeviceProperty(deviceInfoSet, ref deviceInfo, SpdrpFriendlyName)
                                   ?? GetDeviceProperty(deviceInfoSet, ref deviceInfo, SpdrpDeviceDesc)
                                   ?? instanceId.ToString();
                devices.Add(new MonitorDevice(instanceId.ToString(), friendlyName));
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(deviceInfoSet);
        }

        return devices;
    }

    public async Task<IReadOnlyList<DeviceOperationResult>> SetDevicesEnabledAsync(
        IReadOnlyCollection<MonitorDevice> devices, bool enabled)
    {
        ArgumentNullException.ThrowIfNull(devices);
        if (devices.Count == 0)
        {
            return Array.Empty<DeviceOperationResult>();
        }

        var resultPath = Path.Combine(Path.GetTempPath(),
            $"ResolucaoValorant-{Guid.NewGuid():N}.json");
        try
        {
            var ids = string.Join(",",
                devices.Select(device => $"'{EscapePowerShellString(device.InstanceId)}'"));
            var action = enabled ? "enable" : "disable";
            var escapedResultPath = EscapePowerShellString(resultPath);
            var script = string.Join(Environment.NewLine,
                "$ErrorActionPreference = 'Stop'",
                $"$pnputil = Join-Path $env:SystemRoot 'System32\\pnputil.exe'",
                $"$resultPath = '{escapedResultPath}'",
                $"$ids = @({ids})",
                "$results = @()",
                "foreach ($id in $ids) {",
                $"  $output = (& $pnputil /{action}-device $id 2>&1 | Out-String).Trim()",
                "  $exitCode = $LASTEXITCODE",
                "  $results += [pscustomobject]@{ InstanceId = $id; Succeeded = ($exitCode -eq 0); Message = $output }",
                "}",
                "[System.IO.File]::WriteAllText($resultPath, (ConvertTo-Json -InputObject @($results) -Compress))",
                "if (@($results | Where-Object { -not $_.Succeeded }).Count -gt 0) { exit 1 }",
                "exit 0");

            var encodedScript = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
            var powerShellPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.System),
                "WindowsPowerShell", "v1.0", "powershell.exe");
            var startInfo = new ProcessStartInfo
            {
                FileName = powerShellPath,
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -EncodedCommand {encodedScript}",
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden
            };

            using var process = Process.Start(startInfo)
                                ?? throw new InvalidOperationException(
                                    "Não foi possível iniciar a operação administrativa.");
            await process.WaitForExitAsync();

            if (!File.Exists(resultPath))
            {
                throw new InvalidOperationException(
                    $"A ferramenta do Windows não retornou o resultado (código {process.ExitCode}).");
            }

            var json = await File.ReadAllTextAsync(resultPath);
            return JsonSerializer.Deserialize<List<DeviceOperationResult>>(json)
                   ?? throw new JsonException("O resultado da operação de dispositivos está inválido.");
        }
        finally
        {
            if (File.Exists(resultPath))
            {
                File.Delete(resultPath);
            }
        }
    }

    private static string? GetDeviceProperty(
        IntPtr deviceInfoSet, ref SpDevInfoData deviceInfo, uint property)
    {
        var buffer = new StringBuilder(1024);
        if (!SetupDiGetDeviceRegistryProperty(deviceInfoSet, ref deviceInfo, property,
                out _, buffer, (uint)(buffer.Capacity * sizeof(char)), out _))
        {
            return null;
        }

        return buffer.ToString();
    }

    private static string EscapePowerShellString(string value) => value.Replace("'", "''");

    [StructLayout(LayoutKind.Sequential)]
    private struct SpDevInfoData
    {
        public int Size;
        public Guid ClassGuid;
        public int DevInst;
        public UIntPtr Reserved;
    }

    [DllImport("setupapi.dll", EntryPoint = "SetupDiGetClassDevsW", SetLastError = true)]
    private static extern IntPtr SetupDiGetClassDevs(
        ref Guid classGuid, IntPtr enumerator, IntPtr parent, uint flags);

    [DllImport("setupapi.dll", EntryPoint = "SetupDiEnumDeviceInfo", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiEnumDeviceInfo(
        IntPtr deviceInfoSet, int memberIndex, ref SpDevInfoData deviceInfo);

    [DllImport("setupapi.dll", EntryPoint = "SetupDiGetDeviceInstanceIdW",
        CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiGetDeviceInstanceId(
        IntPtr deviceInfoSet, ref SpDevInfoData deviceInfo, StringBuilder instanceId,
        int instanceIdSize, out int requiredSize);

    [DllImport("setupapi.dll", EntryPoint = "SetupDiGetDeviceRegistryPropertyW",
        CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiGetDeviceRegistryProperty(
        IntPtr deviceInfoSet, ref SpDevInfoData deviceInfo, uint property,
        out uint propertyRegDataType, StringBuilder propertyBuffer, uint propertyBufferSize,
        out uint requiredSize);

    [DllImport("setupapi.dll", EntryPoint = "SetupDiDestroyDeviceInfoList", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);
}

public sealed class MonitorDeviceStateStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _statePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ResolucaoValorant", "disabled-monitor-devices.json");

    public List<MonitorDevice> Load()
    {
        if (!File.Exists(_statePath))
        {
            return new List<MonitorDevice>();
        }

        var json = File.ReadAllText(_statePath);
        return JsonSerializer.Deserialize<List<MonitorDevice>>(json, JsonOptions)
               ?? throw new JsonException("O arquivo de estado dos monitores está inválido.");
    }

    public void Save(IReadOnlyCollection<MonitorDevice> devices)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_statePath)!);
        var json = JsonSerializer.Serialize(devices, JsonOptions);
        var temporaryPath = $"{_statePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(temporaryPath, json);
            File.Move(temporaryPath, _statePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }
}
