using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Threading;

namespace ResolucaoValorant;

public sealed class ValorantMonitor : IDisposable
{
    private const string ProcessName = "VALORANT-Win64-Shipping";
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly DisplayResolutionStateStore _resolutionStateStore = new();
    private AppSettings? _settings;
    private Process? _gameProcess;
    private DisplayResolution? _originalResolution;
    private DisplayResolution? _startupResolution;
    private bool _gameDetected;
    private bool _checkInProgress;

    public event Action<string>? StatusChanged;
    public event Action<string, Exception>? ErrorOccurred;
    public event Action<DisplayResolution>? OriginalResolutionCaptured;

    public ValorantMonitor()
    {
        _timer.Tick += CheckGameProcess;
    }

    public void Start(AppSettings settings, DisplayResolution? startupResolution = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (_timer.IsEnabled)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(settings.DeviceName))
        {
            throw new ArgumentException("Selecione um monitor antes de iniciar.", nameof(settings));
        }

        if (_resolutionStateStore.Load() is not null)
        {
            throw new InvalidOperationException(
                "Há uma resolução pendente de recuperação. Feche e abra o aplicativo novamente antes de iniciar.");
        }

        _settings = settings;
        _startupResolution = startupResolution;
        _gameDetected = false;
        _originalResolution = null;
        _timer.Start();
        StatusChanged?.Invoke("Aguardando Valorant");
        CheckGameProcess(this, EventArgs.Empty);
    }

    public void Stop()
    {
        _timer.Stop();
        ReleaseGameProcess();
        _ = RestoreOriginalResolutionAsync();
        _settings = null;
    }

    public void Dispose()
    {
        _timer.Stop();
        ReleaseGameProcess();
        RestoreOriginalResolution();
        _timer.Tick -= CheckGameProcess;
    }

    private async void CheckGameProcess(object? sender, EventArgs e)
    {
        if (_checkInProgress)
        {
            return;
        }

        _checkInProgress = true;
        try
        {
            if (_gameProcess is { } trackedProcess)
            {
                if (!trackedProcess.HasExited)
                {
                    return;
                }

                await HandleGameProcessExitedAsync(trackedProcess);
                return;
            }

            var processes = await Task.Run(() => Process.GetProcessesByName(ProcessName));
            if (processes.Length == 0)
            {
                return;
            }

            var process = processes[0];
            for (var index = 1; index < processes.Length; index++)
            {
                processes[index].Dispose();
            }

            _gameProcess = process;
            if (process.HasExited)
            {
                await HandleGameProcessExitedAsync(process);
                return;
            }

            await ApplyGameResolutionAsync();
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception
                                          or IOException or UnauthorizedAccessException)
        {
            _timer.Stop();
            ReleaseGameProcess();
            _settings = null;
            ErrorOccurred?.Invoke("O monitoramento foi interrompido devido a um erro ao acessar o Valorant.", exception);
        }
        finally
        {
            _checkInProgress = false;
        }
    }

    private async Task HandleGameProcessExitedAsync(Process process)
    {
        if (!ReferenceEquals(_gameProcess, process))
        {
            return;
        }

        ReleaseGameProcess();
        if (_settings is not null)
        {
            await RestoreOriginalResolutionAsync();
        }

        if (_settings is not null)
        {
            StatusChanged?.Invoke("Aguardando Valorant");
        }
    }

    private void ReleaseGameProcess()
    {
        var process = _gameProcess;
        _gameProcess = null;
        if (process is null)
        {
            return;
        }

        process.Dispose();
    }

    private async Task ApplyGameResolutionAsync()
    {
        var settings = _settings;
        if (settings is null)
        {
            return;
        }

        if (!_gameDetected || _originalResolution is null)
        {
            var originalResolution = _startupResolution
                                     ?? await Task.Run(
                                         () => DisplayManager.GetResolution(settings.DeviceName));
            _resolutionStateStore.Save(new PendingDisplayResolution(
                settings.DeviceName, originalResolution.Width, originalResolution.Height));
            _originalResolution = originalResolution;
            OriginalResolutionCaptured?.Invoke(originalResolution);
            _gameDetected = true;
        }

        StatusChanged?.Invoke("Valorant Detectado");
        try
        {
            StatusChanged?.Invoke("Aplicando Resolução");
            await Task.Run(() =>
                DisplayManager.SetResolution(settings.DeviceName, settings.Width, settings.Height));
            StatusChanged?.Invoke("Jogo em Execução");
        }
        catch (Exception exception) when (exception is InvalidOperationException
                                          or IOException or UnauthorizedAccessException)
        {
            ErrorOccurred?.Invoke("A resolução configurada não pôde ser aplicada com segurança.", exception);
        }
    }

    private void RestoreOriginalResolution()
    {
        _ = RestoreOriginalResolutionAsync();
    }

    private async Task RestoreOriginalResolutionAsync()
    {
        if (!_gameDetected || _settings is null || _originalResolution is null)
        {
            return;
        }

        var deviceName = _settings.DeviceName;
        var original = _originalResolution;

        try
        {
            StatusChanged?.Invoke("Restaurando Configurações");
            await Task.Run(() =>
                DisplayManager.SetResolution(deviceName, original.Width, original.Height));
            _resolutionStateStore.Clear();
            _gameDetected = false;
            _originalResolution = null;
            StatusChanged?.Invoke("Concluído");
        }
        catch (Exception exception) when (exception is InvalidOperationException
                                          or IOException or UnauthorizedAccessException)
        {
            ErrorOccurred?.Invoke("Não foi possível restaurar a resolução original.", exception);
        }
    }
}
