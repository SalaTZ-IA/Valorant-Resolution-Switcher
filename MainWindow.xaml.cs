using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.ComponentModel;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using MediaColor = System.Windows.Media.Color;
using MessageBox = System.Windows.MessageBox;

namespace ResolucaoValorant;

public partial class MainWindow : Window
{
    private readonly SettingsStore _settingsStore = new();
    private readonly ValorantMonitor _valorantMonitor = new();
    private readonly MonitorDeviceManager _monitorDeviceManager = new();
    private readonly MonitorDeviceStateStore _monitorDeviceStateStore = new();
    private readonly DisplayResolutionStateStore _displayResolutionStateStore = new();
    private readonly Stopwatch _monitoringStopwatch = new();
    private readonly Dictionary<string, DisplayResolution> _startupDisplayResolutions =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly DispatcherTimer _statisticsTimer = new()
    {
        Interval = TimeSpan.FromSeconds(1)
    };
    private readonly DispatcherTimer _pixCopyToastTimer = new()
    {
        Interval = TimeSpan.FromSeconds(2.6)
    };
    private readonly Stream _trayIconStream;
    private readonly System.Drawing.Icon _trayIconImage;
    private readonly Forms.NotifyIcon _trayIcon;
    private readonly Forms.ToolStripMenuItem _startMenuItem;
    private readonly Forms.ToolStripMenuItem _stopMenuItem;
    private List<MonitorDevice> _presentMonitorDevices = new();
    private List<MonitorDevice> _savedDisabledMonitorDevices = new();
    private List<DisplayResolution> _savedResolutionProfiles = new();
    private List<CrosshairProfile> _crosshairProfiles = new();
    private CrosshairProfile? _editingCrosshairProfile;
    private byte[]? _crosshairPreviewImageBytes;
    private bool _crosshairImagePasteTargetActive;
    private bool _isMonitoring;
    private bool _isDeviceOperationInProgress;
    private bool _isLoadingSettings;
    private bool _allowClose;
    private bool _windowHasLoaded;
    private bool _displayRecoveryFailed;
    private readonly bool _startMinimized;
    private DateTime? _lastExecutionAt;

    private const int MaximumSavedResolutionProfiles = 6;
    private const string RunRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunRegistryValueName = "ValorantResolutionSwitcher";
    private const string ProjectPixKey = "salatielcrist@gmail.com";

    public MainWindow()
    {
        _startMinimized = Environment.GetCommandLineArgs()
            .Skip(1)
            .Any(argument => string.Equals(argument, "--minimized",
                StringComparison.OrdinalIgnoreCase));
        InitializeComponent();

        try
        {
            var pendingResolution = _displayResolutionStateStore.Load();
            if (pendingResolution is not null)
            {
                DisplayManager.SetResolution(pendingResolution.DeviceName,
                    pendingResolution.Width, pendingResolution.Height);
                _displayResolutionStateStore.Clear();
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                                          or JsonException or InvalidOperationException)
        {
            _displayRecoveryFailed = true;
            MessageBox.Show(
                "O aplicativo encontrou uma resolução pendente de recuperação, mas não conseguiu restaurá-la. "
                + "Conecte o monitor original e abra o aplicativo novamente antes de iniciar outro monitoramento.\n\n"
                + exception.Message,
                "Recuperação da resolução", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        _valorantMonitor.StatusChanged += UpdateStatus;
        _valorantMonitor.ErrorOccurred += ShowMonitorError;
        _valorantMonitor.OriginalResolutionCaptured += resolution =>
            Dispatcher.BeginInvoke(new Action(() =>
                OriginalResolutionText.Text = $"{resolution.Width} x {resolution.Height}"));
        _statisticsTimer.Tick += (_, _) => UpdateMonitoringDuration();
        _pixCopyToastTimer.Tick += PixCopyToastTimer_Tick;
        PixKeyTextBox.Text = ProjectPixKey;

        var trayMenu = new Forms.ContextMenuStrip();
        trayMenu.Items.Add("Abrir", null, (_, _) => Dispatcher.BeginInvoke(new Action(ShowWindow)));
        _startMenuItem = new Forms.ToolStripMenuItem("Iniciar monitoramento", null,
            (_, _) => Dispatcher.BeginInvoke(new Action(StartMonitoring)));
        _stopMenuItem = new Forms.ToolStripMenuItem("Parar monitoramento", null,
            (_, _) => Dispatcher.BeginInvoke(new Action(StopMonitoring)));
        trayMenu.Items.Add(_startMenuItem);
        trayMenu.Items.Add(_stopMenuItem);
        trayMenu.Items.Add(new Forms.ToolStripSeparator());
        trayMenu.Items.Add("Sair", null,
            (_, _) => Dispatcher.BeginInvoke(new Action(ExitApplication)));

        var trayIconResource = System.Windows.Application.GetResourceStream(
            new Uri("pack://application:,,,/Icone.ico", UriKind.Absolute))
            ?? throw new InvalidOperationException("O recurso Icone.ico não foi encontrado.");
        _trayIconStream = trayIconResource.Stream;
        _trayIconImage = new System.Drawing.Icon(_trayIconStream);
        _trayIcon = new Forms.NotifyIcon
        {
            Icon = _trayIconImage,
            Text = "Valorant Resolution Manager",
            ContextMenuStrip = trayMenu,
            Visible = true
        };
        _trayIcon.DoubleClick += (_, _) => Dispatcher.BeginInvoke(new Action(ShowWindow));

        LoadSettings();
        if (_displayRecoveryFailed)
        {
            StartButton.IsEnabled = false;
        }

        UpdateStatus("Sistema pronto");
        LoadDisabledMonitorDevices();
        RefreshDeviceList();
    }

    private void LoadSettings()
    {
        AppSettings settings;
        try
        {
            settings = _settingsStore.Load();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                                          or JsonException)
        {
            MessageBox.Show(this,
                $"Não foi possível carregar as configurações salvas. Os valores padrão serão usados.\n\n{exception.Message}",
                "Configurações", MessageBoxButton.OK, MessageBoxImage.Warning);
            settings = AppSettings.Default;
        }

        _savedResolutionProfiles = NormalizeSavedResolutionProfiles(
            settings.SavedResolutionProfiles);
        UpdateSavedResolutionProfiles();
        _crosshairProfiles = NormalizeCrosshairProfiles(settings.CrosshairProfiles);
        UpdateCrosshairProfilesList();

        _isLoadingSettings = true;
        try
        {
            try
            {
                var displays = DisplayManager.GetDisplays();
                MonitorComboBox.ItemsSource = displays;
                foreach (var display in displays)
                {
                    _startupDisplayResolutions[display.DeviceName] =
                        new DisplayResolution(display.Width, display.Height);
                }
            }
            catch (InvalidOperationException exception)
            {
                MessageBox.Show(this, exception.Message, "Monitores",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                StartButton.IsEnabled = false;
                SaveButton.IsEnabled = false;
                return;
            }

            MonitorComboBox.SelectedValue = settings.DeviceName;
            if (MonitorComboBox.SelectedItem is null && MonitorComboBox.Items.Count > 0)
            {
                MonitorComboBox.SelectedIndex = 0;
            }

            WidthInput.Text = settings.Width.ToString();
            HeightInput.Text = settings.Height.ToString();
            AutoStartCheckBox.IsChecked = settings.StartWithWindows;
            RunMinimizedCheckBox.IsChecked = settings.RunMinimized;
            SelectResolutionProfile(settings.Width, settings.Height);
            UpdateSelectedDisplayResolution();
        }
        finally
        {
            _isLoadingSettings = false;
        }
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            SaveCurrentSettings();
            UpdateStatus("Configurações salvas");
        }
        catch (Exception exception) when (exception is ArgumentException or IOException
                                          or UnauthorizedAccessException
                                          or System.Security.SecurityException
                                          or InvalidOperationException)
        {
            ShowError("Não foi possível salvar as configurações.", exception);
        }
    }

    private void StartButton_Click(object sender, RoutedEventArgs e) => StartMonitoring();

    private void SaveResolutionProfile_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var resolution = ReadResolutionFromForm();
            var profiles = _savedResolutionProfiles
                .Where(profile =>
                    profile.Width != resolution.Width || profile.Height != resolution.Height)
                .ToList();
            profiles.Insert(0, resolution);
            if (profiles.Count > MaximumSavedResolutionProfiles)
            {
                profiles.RemoveRange(MaximumSavedResolutionProfiles,
                    profiles.Count - MaximumSavedResolutionProfiles);
            }

            SaveProfilesToSettings(profiles, _crosshairProfiles);
            _savedResolutionProfiles = profiles;
            UpdateSavedResolutionProfiles();
            SelectResolutionProfile(resolution.Width, resolution.Height);
            MessageBox.Show(this,
                $"O perfil {resolution.Width} × {resolution.Height} foi salvo entre os seis mais recentes.",
                "Perfil salvo", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException
                                          or UnauthorizedAccessException or JsonException
                                          or System.Security.SecurityException)
        {
            ShowError("Não foi possível salvar o perfil de resolução.", exception);
        }
    }

    private void SaveCrosshairProfile_Click(object sender, RoutedEventArgs e)
    {
        var name = CrosshairNameInput.Text.Trim();
        var code = CrosshairCodeInput.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            ShowCrosshairFeedback("Informe um nome para a mira.", isError: true);
            CrosshairNameInput.Focus();
            return;
        }

        if (string.IsNullOrWhiteSpace(code))
        {
            ShowCrosshairFeedback("Cole o código de compartilhamento da mira.", isError: true);
            CrosshairCodeInput.Focus();
            return;
        }

        var profile = new CrosshairProfile
        {
            Name = name,
            Code = code,
            PreviewImage = _crosshairPreviewImageBytes?.ToArray()
        };
        var profiles = _crosshairProfiles.ToList();
        var existingIndex = _editingCrosshairProfile is null
            ? -1
            : profiles.IndexOf(_editingCrosshairProfile);
        if (existingIndex >= 0)
        {
            profiles[existingIndex] = profile;
        }
        else
        {
            profiles.Insert(0, profile);
        }
        var isNewProfile = existingIndex < 0;

        try
        {
            SaveProfilesToSettings(_savedResolutionProfiles, profiles);
            _crosshairProfiles = profiles;
            UpdateCrosshairProfilesList();
            if (isNewProfile)
            {
                ClearCrosshairForm();
                ShowCrosshairFeedback("Mira salva. Você já pode adicionar outra.");
            }
            else
            {
                _editingCrosshairProfile = profile;
                CrosshairFormHeading.Text = "Editar mira";
                SaveCrosshairButton.Content = "Atualizar mira";
                ShowCrosshairFeedback("Mira atualizada e disponível nesta aba.");
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                                          or JsonException or System.Security.SecurityException)
        {
            ShowError("Não foi possível salvar a mira.", exception);
        }
    }

    private void LoadCrosshairProfile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: CrosshairProfile profile })
        {
            return;
        }

        _editingCrosshairProfile = profile;
        CrosshairFormHeading.Text = "Editar mira";
        SaveCrosshairButton.Content = "Atualizar mira";
        CrosshairNameInput.Text = profile.Name;
        CrosshairCodeInput.Text = profile.Code;
        try
        {
            var imageBytes = profile.PreviewImage?.ToArray();
            UpdateCrosshairImagePreview(imageBytes);
            _crosshairPreviewImageBytes = imageBytes;
            ShowCrosshairFeedback("A mira e sua imagem foram carregadas.");
        }
        catch (Exception exception) when (exception is FormatException or IOException
                                          or NotSupportedException or ArgumentException
                                          or InvalidOperationException)
        {
            _crosshairPreviewImageBytes = null;
            UpdateCrosshairImagePreview(null);
            ShowCrosshairFeedback(
                $"A imagem salva para esta mira não pôde ser carregada: {exception.Message}",
                isError: true);
        }

        CrosshairsPage.ScrollToTop();
        CrosshairNameInput.Focus();
    }

    private void CopyCrosshairCode_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: CrosshairProfile profile })
        {
            return;
        }

        try
        {
            System.Windows.Clipboard.SetText(profile.Code);
            ShowCrosshairFeedback($"Código de “{profile.Name}” copiado.");
        }
        catch (Exception exception) when (exception is ExternalException or InvalidOperationException)
        {
            ShowCrosshairFeedback($"Não foi possível copiar o código: {exception.Message}", isError: true);
        }
    }

    private void CopyPixButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Windows.Clipboard.SetText(ProjectPixKey);
            ShowPixCopyToast("Chave PIX copiada com sucesso!");
        }
        catch (Exception exception) when (exception is ExternalException or InvalidOperationException)
        {
            ShowPixCopyToast($"Não foi possível copiar a chave PIX: {exception.Message}", isError: true);
        }
    }

    private void ShowPixCopyToast(string message, bool isError = false)
    {
        PixCopyToastText.Text = message;
        PixCopyToastIcon.Text = isError ? "!" : "✓";
        PixCopyToastIcon.Foreground = isError
            ? new SolidColorBrush(MediaColor.FromRgb(255, 70, 85))
            : (System.Windows.Media.Brush)FindResource("SuccessBrush");
        PixCopyToast.BorderBrush = isError
            ? new SolidColorBrush(MediaColor.FromRgb(111, 50, 59))
            : new SolidColorBrush(MediaColor.FromRgb(39, 84, 63));
        PixCopyToast.BeginAnimation(UIElement.OpacityProperty, null);
        PixCopyToast.Opacity = 0;
        PixCopyToast.Visibility = Visibility.Visible;
        PixCopyToast.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(1, TimeSpan.FromMilliseconds(180)));
        _pixCopyToastTimer.Stop();
        _pixCopyToastTimer.Start();
    }

    private void PixCopyToastTimer_Tick(object? sender, EventArgs e)
    {
        _pixCopyToastTimer.Stop();
        var fadeOut = new DoubleAnimation(0, TimeSpan.FromMilliseconds(180));
        fadeOut.Completed += (_, _) =>
        {
            PixCopyToast.BeginAnimation(UIElement.OpacityProperty, null);
            PixCopyToast.Opacity = 0;
            PixCopyToast.Visibility = Visibility.Collapsed;
        };
        PixCopyToast.BeginAnimation(UIElement.OpacityProperty, fadeOut);
    }

    private void DeleteCrosshairProfile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: CrosshairProfile profile })
        {
            return;
        }

        var confirmation = new DeleteCrosshairConfirmationWindow(profile.Name) { Owner = this };
        if (confirmation.ShowDialog() != true)
        {
            return;
        }

        var profiles = _crosshairProfiles
            .Where(savedProfile => !ReferenceEquals(savedProfile, profile))
            .ToList();
        try
        {
            SaveProfilesToSettings(_savedResolutionProfiles, profiles);
            _crosshairProfiles = profiles;
            if (ReferenceEquals(_editingCrosshairProfile, profile))
            {
                ClearCrosshairForm();
            }

            UpdateCrosshairProfilesList();
            ShowCrosshairFeedback("Mira excluída.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                                          or JsonException or System.Security.SecurityException)
        {
            ShowError("Não foi possível excluir a mira.", exception);
        }
    }

    private void ClearCrosshairForm_Click(object sender, RoutedEventArgs e) =>
        ClearCrosshairForm();

    private void ClearCrosshairForm()
    {
        _editingCrosshairProfile = null;
        CrosshairFormHeading.Text = "Adicionar mira";
        SaveCrosshairButton.Content = "Salvar mira";
        CrosshairNameInput.Clear();
        CrosshairCodeInput.Clear();
        _crosshairPreviewImageBytes = null;
        UpdateCrosshairImagePreview(null);
        ShowCrosshairFeedback(string.Empty);
    }

    private void LoadCrosshairPreviewImage(string path)
    {
        try
        {
            var file = new FileInfo(path);
            if (file.Length > 20 * 1024 * 1024)
            {
                throw new InvalidDataException("A imagem selecionada deve ter até 20 MB.");
            }

            using var stream = file.OpenRead();
            var decoder = BitmapDecoder.Create(
                stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var frame = decoder.Frames.FirstOrDefault()
                        ?? throw new InvalidDataException("O arquivo não contém uma imagem válida.");
            SetCrosshairPreviewImage(frame);
            ShowCrosshairFeedback("Imagem carregada. Salve a mira para mantê-la.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                                          or NotSupportedException or ArgumentException
                                          or FormatException
                                          or InvalidOperationException or System.Security.SecurityException)
        {
            ShowCrosshairFeedback($"Não foi possível carregar a imagem: {exception.Message}",
                isError: true);
        }
    }

    private void CrosshairImagePreview_MouseDown(object sender, MouseButtonEventArgs e)
    {
        CrosshairImagePreviewBorder.Focus();
        _crosshairImagePasteTargetActive = true;
    }

    private void Window_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!CrosshairImagePreviewBorder.IsMouseOver)
        {
            _crosshairImagePasteTargetActive = false;
        }
    }

    private void Window_GotKeyboardFocus(
        object sender,
        System.Windows.Input.KeyboardFocusChangedEventArgs e)
    {
        _crosshairImagePasteTargetActive = CrosshairImagePreviewBorder.IsKeyboardFocusWithin;
    }

    private void Window_PreviewKeyDown(
        object sender,
        System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != Key.V
            || (Keyboard.Modifiers & ModifierKeys.Control) == 0
            || !_crosshairImagePasteTargetActive)
        {
            return;
        }

        e.Handled = true;
        PasteCrosshairImageFromClipboard();
    }

    private void PasteCrosshairImage_Click(object sender, RoutedEventArgs e) =>
        PasteCrosshairImageFromClipboard();

    private void PasteCrosshairImageFromClipboard()
    {
        try
        {
            var clipboardData = System.Windows.Clipboard.GetDataObject();
            var image = System.Windows.Clipboard.ContainsImage()
                ? System.Windows.Clipboard.GetImage()
                : null;
            image ??= clipboardData?.GetData(System.Windows.DataFormats.Bitmap) as BitmapSource;
            if (image is not null)
            {
                SetCrosshairPreviewImage(image);
                ShowCrosshairFeedback("Imagem colada. Salve a mira para mantê-la.");
                return;
            }

            if (clipboardData?.GetDataPresent(System.Windows.DataFormats.FileDrop) == true
                && clipboardData.GetData(System.Windows.DataFormats.FileDrop) is string[] files
                && files.Length > 0)
            {
                LoadCrosshairPreviewImage(files[0]);
                return;
            }

            ShowCrosshairFeedback(
                "O clipboard não contém uma imagem. Copie a imagem propriamente dita e tente novamente.",
                isError: true);
        }
        catch (Exception exception) when (exception is ExternalException or InvalidOperationException
                                          or IOException or NotSupportedException or FormatException
                                          or ArgumentException)
        {
            ShowCrosshairFeedback($"Não foi possível colar a imagem: {exception.Message}",
                isError: true);
        }
    }

    private void RemoveCrosshairImage_Click(object sender, RoutedEventArgs e)
    {
        _crosshairPreviewImageBytes = null;
        UpdateCrosshairImagePreview(null);
        ShowCrosshairFeedback("Imagem removida da mira.");
    }

    private void SetCrosshairPreviewImage(BitmapSource? image)
    {
        if (image is null)
        {
            _crosshairPreviewImageBytes = null;
            UpdateCrosshairImagePreview(null);
            return;
        }

        var encodedImage = EncodeCrosshairPreviewImage(image);
        UpdateCrosshairImagePreview(encodedImage);
        _crosshairPreviewImageBytes = encodedImage;
    }

    private static byte[] EncodeCrosshairPreviewImage(BitmapSource source)
    {
        const int maximumDimension = 1200;
        const int maximumEncodedSize = 5 * 1024 * 1024;
        if (source.PixelWidth <= 0 || source.PixelHeight <= 0)
        {
            throw new InvalidDataException("A imagem não possui dimensões válidas.");
        }

        var scale = Math.Min(1d,
            maximumDimension / (double)Math.Max(source.PixelWidth, source.PixelHeight));
        BitmapSource image = source;
        if (scale < 1)
        {
            var scaledImage = new TransformedBitmap(source, new ScaleTransform(scale, scale));
            scaledImage.Freeze();
            image = scaledImage;
        }

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        if (stream.Length > maximumEncodedSize)
        {
            throw new InvalidDataException("A imagem otimizada excede o limite de 5 MB.");
        }

        return stream.ToArray();
    }

    private void UpdateCrosshairImagePreview(byte[]? imageBytes)
    {
        if (imageBytes is null)
        {
            CrosshairImagePreview.Source = null;
            CrosshairImagePreview.Visibility = Visibility.Collapsed;
            CrosshairImagePlaceholder.Visibility = Visibility.Visible;
            return;
        }

        using var stream = new MemoryStream(imageBytes);
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.StreamSource = stream;
        bitmap.EndInit();
        bitmap.Freeze();
        CrosshairImagePreview.Source = bitmap;
        CrosshairImagePreview.Visibility = Visibility.Visible;
        CrosshairImagePlaceholder.Visibility = Visibility.Collapsed;
    }

    private void UpdateCrosshairProfilesList()
    {
        CrosshairProfilesList.ItemsSource = null;
        CrosshairProfilesList.ItemsSource = _crosshairProfiles;
        CrosshairProfilesEmptyText.Visibility = _crosshairProfiles.Count == 0
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void ShowCrosshairFeedback(string message, bool isError = false)
    {
        CrosshairFeedbackText.Text = message;
        CrosshairFeedbackText.Foreground = isError
            ? new SolidColorBrush(MediaColor.FromRgb(255, 94, 108))
            : (System.Windows.Media.Brush)FindResource("SecondaryTextBrush");
    }

    private void SaveProfilesToSettings(
        List<DisplayResolution> resolutionProfiles,
        List<CrosshairProfile> crosshairProfiles)
    {
        var settings = _settingsStore.Load();
        settings.SavedResolutionProfiles = resolutionProfiles.ToList();
        settings.CrosshairProfiles = crosshairProfiles.ToList();
        _settingsStore.Save(settings);
    }

    private static List<CrosshairProfile> NormalizeCrosshairProfiles(
        IEnumerable<CrosshairProfile>? profiles)
    {
        var normalizedProfiles = new List<CrosshairProfile>();
        if (profiles is null)
        {
            return normalizedProfiles;
        }

        foreach (var profile in profiles)
        {
            var name = profile?.Name?.Trim();
            var code = profile?.Code?.Trim();
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(code))
            {
                continue;
            }

            normalizedProfiles.Add(new CrosshairProfile
            {
                Name = name,
                Code = code,
                PreviewImage = profile!.PreviewImage?.ToArray()
            });
        }

        return normalizedProfiles;
    }

    private void StartMonitoring()
    {
        if (_isDeviceOperationInProgress)
        {
            MessageBox.Show(this,
                "Aguarde a conclusão da operação de dispositivos antes de iniciar o monitoramento.",
                "Dispositivos", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (_isMonitoring)
        {
            return;
        }

        try
        {
            var settings = ReadSettingsFromForm();
            _startupDisplayResolutions.TryGetValue(settings.DeviceName, out var startupResolution);
            startupResolution ??= DisplayManager.GetResolution(settings.DeviceName);
            _settingsStore.Save(settings);
            SetAutoStart(settings.StartWithWindows, settings.RunMinimized);
            _valorantMonitor.Start(settings, startupResolution);
            _isMonitoring = true;
            _monitoringStopwatch.Restart();
            if (IsVisible)
            {
                _statisticsTimer.Start();
                UpdateMonitoringDuration();
            }
            SetMonitoringControls(true);
            UpdateServiceIndicators();
        }
        catch (Exception exception) when (exception is ArgumentException or IOException
                                          or UnauthorizedAccessException
                                          or System.Security.SecurityException
                                          or InvalidOperationException)
        {
            ShowError("Não foi possível iniciar o monitoramento.", exception);
        }
    }

    private void StopButton_Click(object sender, RoutedEventArgs e) => StopMonitoring();

    private void StopMonitoring()
    {
        if (!_isMonitoring)
        {
            return;
        }

        try
        {
            _valorantMonitor.Stop();
        }
        catch (InvalidOperationException exception)
        {
            ShowError("Não foi possível restaurar a resolução original.", exception);
        }
        finally
        {
            _isMonitoring = false;
            _statisticsTimer.Stop();
            _monitoringStopwatch.Stop();
            SetMonitoringControls(false);
            UpdateServiceIndicators();
            UpdateStatus("Monitoramento parado");
        }
    }

    private AppSettings ReadSettingsFromForm()
    {
        if (MonitorComboBox.SelectedItem is not DisplayInfo display)
        {
            throw new ArgumentException("Selecione um monitor disponível.");
        }

        var resolution = ReadResolutionFromForm();

        return new AppSettings
        {
            DeviceName = display.DeviceName,
            Width = resolution.Width,
            Height = resolution.Height,
            StartWithWindows = AutoStartCheckBox.IsChecked == true,
            RunMinimized = RunMinimizedCheckBox.IsChecked == true,
            SavedResolutionProfiles = _savedResolutionProfiles.ToList(),
            CrosshairProfiles = _crosshairProfiles.ToList()
        };
    }

    private DisplayResolution ReadResolutionFromForm()
    {
        if (!int.TryParse(WidthInput.Text.Trim(), out var width)
            || !int.TryParse(HeightInput.Text.Trim(), out var height)
            || width is < 320 or > 16384
            || height is < 200 or > 16384)
        {
            throw new ArgumentException("Informe largura e altura válidas, entre 320x200 e 16384x16384.");
        }

        return new DisplayResolution(width, height);
    }

    private static List<DisplayResolution> NormalizeSavedResolutionProfiles(
        IEnumerable<DisplayResolution>? profiles)
    {
        var normalizedProfiles = new List<DisplayResolution>();
        if (profiles is null)
        {
            return normalizedProfiles;
        }

        foreach (var profile in profiles)
        {
            if (profile is null
                || profile.Width is < 320 or > 16384
                || profile.Height is < 200 or > 16384
                || normalizedProfiles.Any(saved => saved.Width == profile.Width
                                                   && saved.Height == profile.Height))
            {
                continue;
            }

            normalizedProfiles.Add(profile);
            if (normalizedProfiles.Count == MaximumSavedResolutionProfiles)
            {
                break;
            }
        }

        return normalizedProfiles;
    }

    private void UpdateSavedResolutionProfiles()
    {
        var wasLoadingSettings = _isLoadingSettings;
        var selectedTag = (ResolutionProfileComboBox.SelectedItem as ComboBoxItem)?.Tag as string;
        _isLoadingSettings = true;
        try
        {
            var savedItems = ResolutionProfileComboBox.Items
                .OfType<ComboBoxItem>()
                .Where(item => item.Tag is string tag
                               && tag.StartsWith("saved:", StringComparison.Ordinal))
                .ToList();
            foreach (var item in savedItems)
            {
                ResolutionProfileComboBox.Items.Remove(item);
            }

            var predefinedTags = ResolutionProfileComboBox.Items
                .OfType<ComboBoxItem>()
                .Select(item => item.Tag as string)
                .Where(tag => !string.IsNullOrEmpty(tag) && tag != "custom")
                .ToHashSet(StringComparer.Ordinal);
            var customIndex = ResolutionProfileComboBox.Items
                .OfType<ComboBoxItem>()
                .TakeWhile(item => !Equals(item.Tag, "custom"))
                .Count();

            foreach (var profile in _savedResolutionProfiles)
            {
                var dimensions = $"{profile.Width}x{profile.Height}";
                if (predefinedTags.Contains(dimensions))
                {
                    continue;
                }

                ResolutionProfileComboBox.Items.Insert(customIndex++, new ComboBoxItem
                {
                    Content = $"{profile.Width} × {profile.Height}  ·  Perfil salvo",
                    Tag = $"saved:{dimensions}"
                });
            }

            if (selectedTag is not null)
            {
                ResolutionProfileComboBox.SelectedItem = ResolutionProfileComboBox.Items
                    .OfType<ComboBoxItem>()
                    .FirstOrDefault(item => Equals(item.Tag, selectedTag))
                    ?? ResolutionProfileComboBox.Items
                        .OfType<ComboBoxItem>()
                        .FirstOrDefault(item => Equals(item.Tag, "custom"));
            }
        }
        finally
        {
            _isLoadingSettings = wasLoadingSettings;
        }
    }

    private void SaveCurrentSettings()
    {
        var settings = ReadSettingsFromForm();
        _settingsStore.Save(settings);
        SetAutoStart(settings.StartWithWindows, settings.RunMinimized);
    }

    private static void SetAutoStart(bool enabled, bool runMinimized)
    {
        using var runKey = Registry.CurrentUser.CreateSubKey(RunRegistryPath, writable: true)
                           ?? throw new InvalidOperationException(
                               "Não foi possível acessar as configurações de inicialização do Windows.");
        if (enabled)
        {
            var executablePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(executablePath))
            {
                throw new InvalidOperationException(
                    "Não foi possível determinar o caminho do executável para a inicialização.");
            }

            var arguments = runMinimized ? " --minimized" : string.Empty;
            runKey.SetValue(RunRegistryValueName,
                $"\"{executablePath}\"{arguments}", RegistryValueKind.String);
        }
        else
        {
            runKey.DeleteValue(RunRegistryValueName, throwOnMissingValue: false);
        }
    }

    private void SetMonitoringControls(bool isMonitoring)
    {
        MonitorComboBox.IsEnabled = !isMonitoring;
        ResolutionProfileComboBox.IsEnabled = !isMonitoring;
        WidthInput.IsEnabled = !isMonitoring;
        HeightInput.IsEnabled = !isMonitoring;
        SaveResolutionProfileButton.IsEnabled = !isMonitoring;
        RefreshButton.IsEnabled = !isMonitoring;
        AutoStartCheckBox.IsEnabled = !isMonitoring;
        RunMinimizedCheckBox.IsEnabled = !isMonitoring;
        SaveButton.IsEnabled = !isMonitoring;
        StartButton.IsEnabled = !isMonitoring;
        StopButton.IsEnabled = isMonitoring;
        DisableMonitorDevicesButton.IsEnabled = !isMonitoring && _presentMonitorDevices.Count > 0;
        EnableMonitorDevicesButton.IsEnabled = !isMonitoring
                                                && _savedDisabledMonitorDevices.Count > 0;
        _startMenuItem.Enabled = !isMonitoring;
        _stopMenuItem.Enabled = isMonitoring;
    }

    private void UpdateStatus(string status)
    {
        StatusText.Text = status;
        StatusHeadline.Text = status;
        StatusDescription.Text = status switch
        {
            "Aguardando Valorant" => "Monitorando o processo em segundo plano.",
            "Valorant Detectado" => "O processo do jogo foi detectado.",
            "Aplicando Resolução" => "Aplicando o perfil escolhido ao monitor.",
            "Jogo em Execução" => "A resolução configurada está ativa.",
            "Restaurando Configurações" => "Restaurando a resolução original.",
            "Concluído" => "A sessão foi concluída e a tela foi restaurada.",
            "Erro no monitoramento" => "O monitoramento foi interrompido. Verifique os detalhes do erro.",
            "Configurações salvas" => "Suas preferências foram salvas.",
            _ => "Inicie o monitoramento para acompanhar o processo."
        };

        var statusColor = status switch
        {
            "Valorant Detectado" or "Aplicando Resolução" or "Restaurando Configurações" =>
                new SolidColorBrush(MediaColor.FromRgb(251, 191, 36)),
            "Jogo em Execução" or "Concluído" or "Aguardando Valorant" =>
                new SolidColorBrush(MediaColor.FromRgb(54, 211, 153)),
            "Erro no monitoramento" =>
                new SolidColorBrush(MediaColor.FromRgb(255, 94, 108)),
            _ => new SolidColorBrush(MediaColor.FromRgb(119, 132, 148))
        };
        StatusIndicator.Fill = statusColor;
        StatusHeadline.Foreground = statusColor;

        if (status == "Valorant Detectado")
        {
            _lastExecutionAt = DateTime.Now;
            LastExecutionText.Text = _lastExecutionAt.Value.ToString("g");
        }

        if (status == "Jogo em Execução")
        {
            CurrentDisplayText.Text =
                $"Resolução do jogo: {WidthInput.Text} × {HeightInput.Text}";
        }
        else if (status == "Concluído")
        {
            UpdateSelectedDisplayResolution();
        }

        var activeStage = status switch
        {
            "Aguardando Valorant" => 0,
            "Valorant Detectado" => 1,
            "Aplicando Resolução" => 2,
            "Jogo em Execução" => 3,
            "Restaurando Configurações" => 4,
            "Concluído" => 5,
            _ => -1
        };
        var stages = new[]
        {
            StageWaiting, StageDetected, StageApplying,
            StageInGame, StageRestoring, StageCompleted
        };
        var labels = new[]
        {
            StageWaitingLabel, StageDetectedLabel, StageApplyingLabel,
            StageInGameLabel, StageRestoringLabel, StageCompletedLabel
        };
        for (var index = 0; index < stages.Length; index++)
        {
            var completed = activeStage >= 0 && index < activeStage;
            var active = index == activeStage;
            stages[index].BeginAnimation(UIElement.OpacityProperty, null);
            stages[index].Opacity = 1;
            stages[index].Fill = completed
                ? new SolidColorBrush(MediaColor.FromRgb(20, 72, 53))
                : active
                    ? new SolidColorBrush(MediaColor.FromRgb(47, 42, 24))
                    : new SolidColorBrush(MediaColor.FromRgb(17, 24, 33));
            stages[index].Stroke = active
                ? statusColor
                : completed
                    ? new SolidColorBrush(MediaColor.FromRgb(54, 211, 153))
                    : new SolidColorBrush(MediaColor.FromRgb(57, 70, 84));
            stages[index].Effect = active
                ? new System.Windows.Media.Effects.DropShadowEffect
                {
                Color = statusColor.Color,
                BlurRadius = 13,
                ShadowDepth = 0,
                Opacity = 0.75
                }
                : null;
            labels[index].Foreground = active || completed
                ? new SolidColorBrush(MediaColor.FromRgb(230, 238, 246))
                : new SolidColorBrush(MediaColor.FromRgb(130, 144, 160));

            if (active)
            {
                stages[index].BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(1, 0.62, TimeSpan.FromMilliseconds(850))
                {
                    AutoReverse = true,
                    RepeatBehavior = RepeatBehavior.Forever
                });
            }
        }

        UpdateServiceIndicators();
    }

    private void ResolutionProfile_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoadingSettings
            || ResolutionProfileComboBox.SelectedItem is not ComboBoxItem { Tag: string profile }
            || profile == "custom")
        {
            return;
        }

        ApplyResolutionProfile(profile.StartsWith("saved:", StringComparison.Ordinal)
            ? profile["saved:".Length..]
            : profile);
    }

    private void ApplyResolutionProfile(string profile)
    {
        var dimensions = profile.Split('x');
        if (dimensions.Length != 2)
        {
            return;
        }

        WidthInput.Text = dimensions[0];
        HeightInput.Text = dimensions[1];
        SelectResolutionProfile(int.Parse(dimensions[0]), int.Parse(dimensions[1]));
    }

    private void SelectResolutionProfile(int width, int height)
    {
        var tag = $"{width}x{height}";
        ResolutionProfileComboBox.SelectedItem = ResolutionProfileComboBox.Items
            .OfType<ComboBoxItem>()
            .FirstOrDefault(item => Equals(item.Tag, tag))
            ?? ResolutionProfileComboBox.Items
                .OfType<ComboBoxItem>()
                .FirstOrDefault(item => Equals(item.Tag, $"saved:{tag}"))
            ?? ResolutionProfileComboBox.Items
                .OfType<ComboBoxItem>()
                .FirstOrDefault(item => Equals(item.Tag, "custom"));
    }

    private void RefreshMonitors_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var selectedDevice = MonitorComboBox.SelectedValue as string;
            MonitorComboBox.ItemsSource = DisplayManager.GetDisplays();
            MonitorComboBox.SelectedValue = selectedDevice;
            if (MonitorComboBox.SelectedItem is null && MonitorComboBox.Items.Count > 0)
            {
                MonitorComboBox.SelectedIndex = 0;
            }

            UpdateSelectedDisplayResolution();
        }
        catch (InvalidOperationException exception)
        {
            ShowError("Não foi possível atualizar a lista de monitores.", exception);
        }
    }

    private void MonitorComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        UpdateSelectedDisplayResolution();

    private void UpdateSelectedDisplayResolution()
    {
        if (MonitorComboBox.SelectedItem is DisplayInfo display)
        {
            var refresh = display.RefreshRate > 0 ? $" @ {display.RefreshRate} Hz" : string.Empty;
            CurrentDisplayText.Text =
                $"Atual: {display.Width} × {display.Height}{refresh}";
            OriginalResolutionText.Text = $"{display.Width} × {display.Height}";
        }
    }

    private void NavigateHome_Click(object sender, RoutedEventArgs e) =>
        ShowDashboardPage(DashboardNavButton);

    private void NavigateMonitor_Click(object sender, RoutedEventArgs e)
    {
        ShowPage(MonitorsPage, MonitorNavButton);
        MonitorComboBox.Focus();
    }

    private void NavigateCrosshairs_Click(object sender, RoutedEventArgs e)
    {
        ShowPage(CrosshairsPage, CrosshairsNavButton);
    }

    private void NavigateSettings_Click(object sender, RoutedEventArgs e)
    {
        ShowPage(SettingsPage, SettingsNavButton);
        AutoStartCheckBox.Focus();
    }

    private void NavigateDevices_Click(object sender, RoutedEventArgs e)
    {
        ShowPage(DevicesPage, DevicesNavigationButton);
        RefreshDeviceList();
    }

    private void NavigateAbout_Click(object sender, RoutedEventArgs e) =>
        ShowPage(AboutPage, AboutNavButton);

    private void ShowDashboardPage(System.Windows.Controls.Button? selectedNavigationButton = null)
    {
        ShowPage(DashboardPage, selectedNavigationButton ?? DashboardNavButton);
    }

    private void ShowPage(UIElement selectedPage, System.Windows.Controls.Button selectedNavigationButton)
    {
        DashboardPage.Visibility = Visibility.Collapsed;
        MonitorsPage.Visibility = Visibility.Collapsed;
        DevicesPage.Visibility = Visibility.Collapsed;
        CrosshairsPage.Visibility = Visibility.Collapsed;
        SettingsPage.Visibility = Visibility.Collapsed;
        AboutPage.Visibility = Visibility.Collapsed;
        selectedPage.Visibility = Visibility.Visible;

        var navigationButtons = new[]
        {
            DashboardNavButton, MonitorNavButton, CrosshairsNavButton,
            SettingsNavButton, DevicesNavigationButton, AboutNavButton
        };
        foreach (var button in navigationButtons)
        {
            button.ClearValue(System.Windows.Controls.Control.BackgroundProperty);
            button.ClearValue(System.Windows.Controls.Control.ForegroundProperty);
        }

        selectedNavigationButton.Background = new SolidColorBrush(MediaColor.FromRgb(36, 23, 30));
        selectedNavigationButton.Foreground = (System.Windows.Media.Brush)
            System.Windows.Application.Current.Resources["AccentBrush"];
    }

    private void LoadDisabledMonitorDevices()
    {
        try
        {
            _savedDisabledMonitorDevices = _monitorDeviceStateStore.Load();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                                          or JsonException)
        {
            MessageBox.Show(this,
                $"Não foi possível carregar a lista de dispositivos desativados.\n\n{exception.Message}",
                "Dispositivos", MessageBoxButton.OK, MessageBoxImage.Warning);
            _savedDisabledMonitorDevices = new List<MonitorDevice>();
        }

        UpdateDisabledMonitorList();
    }

    private void RefreshDeviceList_Click(object sender, RoutedEventArgs e) => RefreshDeviceList();

    private bool RefreshDeviceList()
    {
        try
        {
            _presentMonitorDevices = _monitorDeviceManager.GetPresentMonitors().ToList();
            PresentMonitorDevicesList.ItemsSource = _presentMonitorDevices;
            PresentMonitorCountText.Text = _presentMonitorDevices.Count switch
            {
                0 => "Nenhum dispositivo encontrado na categoria Monitores",
                1 => "1 dispositivo encontrado na categoria Monitores",
                _ => $"{_presentMonitorDevices.Count} dispositivos encontrados na categoria Monitores"
            };
            DisableMonitorDevicesButton.IsEnabled = !_isMonitoring
                                                    && _presentMonitorDevices.Count > 0;
            return true;
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
        {
            PresentMonitorDevicesList.ItemsSource = Array.Empty<MonitorDevice>();
            PresentMonitorCountText.Text = "Não foi possível consultar os dispositivos.";
            DisableMonitorDevicesButton.IsEnabled = false;
            ShowError("Não foi possível consultar os dispositivos da categoria Monitores.", exception);
            return false;
        }
    }

    private async void DisableMonitorDevices_Click(object sender, RoutedEventArgs e)
    {
        if (_isMonitoring)
        {
            MessageBox.Show(this,
                "Pare o monitoramento do Valorant antes de alterar os dispositivos da categoria Monitores.",
                "Dispositivos", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (!RefreshDeviceList())
        {
            return;
        }

        var confirmation = MessageBox.Show(this,
            $"O Windows tentará desativar todos os dispositivos encontrados na categoria Monitores "
            + $"({_presentMonitorDevices.Count}).\n\n"
            + "A imagem pode apagar e o aplicativo pode ficar inacessível. Os dispositivos não serão reativados "
            + "automaticamente. Continue somente se tiver outra forma de acessar o Windows.",
            "Confirmar desativação", MessageBoxButton.YesNo, MessageBoxImage.Warning,
            MessageBoxResult.No);
        if (confirmation != MessageBoxResult.Yes)
        {
            return;
        }

        DisableMonitorDevicesButton.IsEnabled = false;
        RefreshDeviceListButton.IsEnabled = false;
        _isDeviceOperationInProgress = true;
        List<MonitorDevice>? previousDevices = null;
        try
        {
            previousDevices = _monitorDeviceStateStore.Load();
            var devicesToDisable = _presentMonitorDevices.ToList();
            var intendedState = previousDevices
                .Concat(devicesToDisable)
                .DistinctBy(device => device.InstanceId, StringComparer.OrdinalIgnoreCase)
                .ToList();
            _monitorDeviceStateStore.Save(intendedState);
            _savedDisabledMonitorDevices = intendedState;
            UpdateDisabledMonitorList();

            var results = await _monitorDeviceManager.SetDevicesEnabledAsync(
                devicesToDisable, enabled: false);
            var succeededIds = results.Where(result => result.Succeeded)
                .Select(result => result.InstanceId)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            _savedDisabledMonitorDevices = previousDevices
                .Concat(devicesToDisable.Where(device => succeededIds.Contains(device.InstanceId)))
                .DistinctBy(device => device.InstanceId, StringComparer.OrdinalIgnoreCase)
                .ToList();
            _monitorDeviceStateStore.Save(_savedDisabledMonitorDevices);
            UpdateDisabledMonitorList();

            var failedResults = results.Where(result => !result.Succeeded).ToList();
            if (failedResults.Count > 0)
            {
                var details = string.Join(Environment.NewLine,
                    failedResults.Select(result => $"{result.InstanceId}: {result.Message}"));
                MessageBox.Show(this,
                    $"Alguns dispositivos não foram desativados:\n\n{details}",
                    "Resultado parcial", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            else
            {
                MessageBox.Show(this,
                    "A solicitação de desativação foi concluída. A reativação deverá ser feita manualmente nesta aba.",
                    "Dispositivos", MessageBoxButton.OK, MessageBoxImage.Information);
            }

            RefreshDeviceList();
        }
        catch (Win32Exception exception) when (exception.NativeErrorCode == 1223)
        {
            try
            {
                if (previousDevices is not null)
                {
                    _monitorDeviceStateStore.Save(previousDevices);
                    _savedDisabledMonitorDevices = previousDevices;
                    UpdateDisabledMonitorList();
                }
            }
            catch (Exception stateException) when (stateException is IOException
                                                   or UnauthorizedAccessException)
            {
                ShowError("Não foi possível atualizar o registro local dos dispositivos.",
                    stateException);
            }

            MessageBox.Show(this,
                "A solicitação de administrador foi cancelada. Nenhuma confirmação de desativação foi recebida.\n\n"
                + exception.Message,
                "Operação cancelada", MessageBoxButton.OK, MessageBoxImage.Information);
            LoadDisabledMonitorDevices();
        }
        catch (Exception exception) when (exception is Win32Exception or IOException
                                          or UnauthorizedAccessException or InvalidOperationException
                                          or JsonException)
        {
            ShowError("Não foi possível concluir a desativação dos dispositivos.", exception);
            LoadDisabledMonitorDevices();
        }
        finally
        {
            _isDeviceOperationInProgress = false;
            RefreshDeviceListButton.IsEnabled = true;
            DisableMonitorDevicesButton.IsEnabled = !_isMonitoring
                                                    && _presentMonitorDevices.Count > 0;
        }
    }

    private async void EnableMonitorDevices_Click(object sender, RoutedEventArgs e)
    {
        if (_isMonitoring)
        {
            MessageBox.Show(this,
                "Pare o monitoramento do Valorant antes de reativar os dispositivos da categoria Monitores.",
                "Dispositivos", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        try
        {
            _savedDisabledMonitorDevices = _monitorDeviceStateStore.Load();
            if (_savedDisabledMonitorDevices.Count == 0)
            {
                UpdateDisabledMonitorList();
                MessageBox.Show(this, "Não há dispositivos registrados para reativação.",
                    "Dispositivos", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            EnableMonitorDevicesButton.IsEnabled = false;
            RefreshDeviceListButton.IsEnabled = false;
            _isDeviceOperationInProgress = true;
            var results = await _monitorDeviceManager.SetDevicesEnabledAsync(
                _savedDisabledMonitorDevices, enabled: true);
            var succeededIds = results.Where(result => result.Succeeded)
                .Select(result => result.InstanceId)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            _savedDisabledMonitorDevices = _savedDisabledMonitorDevices
                .Where(device => !succeededIds.Contains(device.InstanceId))
                .ToList();
            _monitorDeviceStateStore.Save(_savedDisabledMonitorDevices);
            UpdateDisabledMonitorList();

            var failedResults = results.Where(result => !result.Succeeded).ToList();
            if (failedResults.Count > 0)
            {
                var details = string.Join(Environment.NewLine,
                    failedResults.Select(result => $"{result.InstanceId}: {result.Message}"));
                MessageBox.Show(this,
                    $"Alguns dispositivos continuam pendentes:\n\n{details}",
                    "Resultado parcial", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            else
            {
                MessageBox.Show(this, "Os dispositivos registrados foram reativados.",
                    "Dispositivos", MessageBoxButton.OK, MessageBoxImage.Information);
            }

            RefreshDeviceList();
        }
        catch (Win32Exception exception) when (exception.NativeErrorCode == 1223)
        {
            MessageBox.Show(this,
                "A solicitação de administrador foi cancelada. Os dispositivos continuam registrados para reativação.\n\n"
                + exception.Message,
                "Operação cancelada", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception exception) when (exception is Win32Exception or IOException
                                          or UnauthorizedAccessException or InvalidOperationException
                                          or JsonException)
        {
            ShowError("Não foi possível reativar os dispositivos.", exception);
        }
        finally
        {
            _isDeviceOperationInProgress = false;
            EnableMonitorDevicesButton.IsEnabled = !_isMonitoring
                                                    && !_isDeviceOperationInProgress
                                                    && _savedDisabledMonitorDevices.Count > 0;
            RefreshDeviceListButton.IsEnabled = true;
        }
    }

    private void UpdateDisabledMonitorList()
    {
        DisabledMonitorDevicesList.ItemsSource = _savedDisabledMonitorDevices;
        var count = _savedDisabledMonitorDevices.Count;
        DisabledMonitorCountText.Text = count switch
        {
            0 => "Nenhum dispositivo registrado",
            1 => "1 dispositivo aguarda reativação manual",
            _ => $"{count} dispositivos aguardam reativação manual"
        };
        EnableMonitorDevicesButton.IsEnabled = _savedDisabledMonitorDevices.Count > 0;
    }

    private void UpdateServiceIndicators()
    {
        var fill = _isMonitoring
            ? new SolidColorBrush(MediaColor.FromRgb(54, 211, 153))
            : new SolidColorBrush(MediaColor.FromRgb(113, 128, 150));
        ServiceStatusIndicator.Fill = fill;
        FooterStatusIndicator.Fill = fill;
        ServiceStatusText.Text = _isMonitoring ? "Ativo" : "Inativo";
        FooterStatusText.Text = _isMonitoring ? "Sistema ativo" : "Sistema pronto";
        FooterStatusText.Foreground = fill;
    }

    private void UpdateMonitoringDuration()
    {
        var elapsed = _monitoringStopwatch.Elapsed;
        MonitoringDurationText.Text =
            $"{(int)elapsed.TotalHours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}";
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        _windowHasLoaded = true;
        if (_startMinimized)
        {
            WindowState = WindowState.Minimized;
            return;
        }

        WindowState = WindowState.Normal;
        ShowInTaskbar = true;
    }

    private void Window_SourceInitialized(object? sender, EventArgs e)
    {
        var windowHandle = new WindowInteropHelper(this).Handle;
        var darkTitleBar = 1;
        _ = DwmSetWindowAttribute(windowHandle, 20, ref darkTitleBar, sizeof(int));
    }

    private void MinimizeWindow_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState.Minimized;

    private void MaximizeWindow_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
        UpdateMaximizeButton();
    }

    private void CloseWindow_Click(object sender, RoutedEventArgs e) => Close();

    private void ExitApplication()
    {
        _allowClose = true;
        Close();
    }

    private void UpdateMaximizeButton()
    {
        MaximizeButton.Content = WindowState == WindowState.Maximized ? "❐" : "□";
        MaximizeButton.ToolTip = WindowState == WindowState.Maximized
            ? "Restaurar"
            : "Maximizar";
    }

    private void ShowMonitorError(string message, Exception exception)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_isMonitoring)
            {
                _valorantMonitor.Stop();
            }

            _isMonitoring = false;
            _statisticsTimer.Stop();
            _monitoringStopwatch.Stop();
            SetMonitoringControls(false);
            UpdateServiceIndicators();
            UpdateStatus("Erro no monitoramento");
            ShowError(message, exception);
        }));
    }

    private void ShowError(string message, Exception exception)
    {
        MessageBox.Show(this, $"{message}\n\n{exception.Message}", "Valorant Resolution Manager",
            MessageBoxButton.OK, MessageBoxImage.Error);
    }

    private void Window_StateChanged(object? sender, EventArgs e)
    {
        UpdateMaximizeButton();
        if (WindowState != WindowState.Minimized)
        {
            return;
        }

        if (!_windowHasLoaded && !_startMinimized)
        {
            WindowState = WindowState.Normal;
            return;
        }

        Hide();
        ShowInTaskbar = false;
        _statisticsTimer.Stop();
    }

    private void ShowWindow()
    {
        Show();
        ShowInTaskbar = true;
        WindowState = WindowState.Normal;
        Activate();
        if (_isMonitoring)
        {
            UpdateMonitoringDuration();
            _statisticsTimer.Start();
        }
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_isDeviceOperationInProgress)
        {
            _allowClose = false;
            e.Cancel = true;
            MessageBox.Show(this,
                "Aguarde a conclusão da operação de dispositivos antes de fechar o aplicativo.",
                "Dispositivos", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (!_allowClose)
        {
            var confirmation = new CloseConfirmationWindow { Owner = this };
            if (confirmation.ShowDialog() != true)
            {
                e.Cancel = true;
                Hide();
                ShowInTaskbar = false;
                return;
            }

            _allowClose = true;
        }

        try
        {
            if (_isMonitoring)
            {
                _valorantMonitor.Stop();
                _isMonitoring = false;
            }

            _statisticsTimer.Stop();
            _monitoringStopwatch.Stop();
        }
        catch (InvalidOperationException exception)
        {
            MessageBox.Show(this,
                $"Ocorreu um erro ao restaurar a resolução original antes de sair.\n\n{exception.Message}",
                "Valorant Resolution Manager", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _valorantMonitor.Dispose();
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayIconImage.Dispose();
            _trayIconStream.Dispose();
        }
    }

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(
        IntPtr windowHandle, int attribute, ref int value, int valueSize);
}
