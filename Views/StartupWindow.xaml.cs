using System;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using KyroBytesLuaTools.Handlers;

namespace KyroBytesLuaTools.Views;

public partial class StartupWindow : Window
{
    private readonly ToolsDownloader _downloader;
    private readonly CancellationTokenSource _lifetime = new();
    private bool _isDownloading;
    private bool _isReady;
    private bool _isClosed;
    private bool _isLaunching;

    public StartupWindow()
    {
        InitializeComponent();
        _downloader = new ToolsDownloader();
        _downloader.OnDownloadProgress += UpdateProgress;
        Loaded += async (_, _) => await CheckStatusAsync();
        Closed += (_, _) =>
        {
            _isClosed = true;
            _lifetime.Cancel();
            _downloader.OnDownloadProgress -= UpdateProgress;
            _downloader.Dispose();
        };
        SourceInitialized += (_, _) =>
        {
            try
            {
                IntPtr handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                int corner = 2, dark = 1, transitionsDisabled = 0;
                DwmSetWindowAttribute(handle, 33, ref corner, sizeof(int));
                DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int));
                DwmSetWindowAttribute(handle, 3, ref transitionsDisabled, sizeof(int));
            }
            catch { /* Optional native corner treatment on older Windows. */ }
        };
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { Close(); e.Handled = true; }
    }

    private async System.Threading.Tasks.Task CheckStatusAsync()
    {
        StartButton.IsEnabled = false;
        DownloadProgress.IsIndeterminate = true;
        try
        {
            var status = await System.Threading.Tasks.Task.Run(() => ToolsDownloader.CheckRecoveryStatusAsync(_lifetime.Token), _lifetime.Token);
            if (_isClosed || _isDownloading) return;
            _isReady = status.IsReady;
            SetGlyph(status.IsReady ? "check" : "circle-alert");
            StatusText.Text = status.IsReady ? "Recovery engine ready" : "Recovery engine needs attention";
            DetailText.Text = status.Detail;
            DownloadProgress.IsIndeterminate = false;
            DownloadProgress.Value = status.IsReady ? 100 : 0;
            StartButton.Visibility = status.IsReady ? Visibility.Collapsed : Visibility.Visible;
            // Repair installs the pinned JAR. A missing Java installation needs the full package.
            StartButton.IsEnabled = !status.HasComponent && status.HasJava;
            ActionFeedback.Default(StartButton, "Repair recovery helper", "/Resources/Icons/download.svg");
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (_isClosed) return;
            SetGlyph("circle-alert");
            StatusText.Text = "Component check failed";
            DetailText.Text = ex.Message;
            DownloadProgress.IsIndeterminate = false;
            StartButton.IsEnabled = true;
            ActionFeedback.Default(StartButton, "Retry component check", "/Resources/Icons/download.svg");
        }
    }

    private void SetGlyph(string icon) => StatusGlyph.Source = new Uri($"/Resources/Icons/{icon}-accent.svg", UriKind.Relative);

    private async void StartButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isClosed || _isDownloading || _isReady) return;
        _isDownloading = true;
        StartButton.IsEnabled = false;
        DownloadProgress.IsIndeterminate = true;
        ActionFeedback.Busy(StartButton, "Repairing…");
        SetGlyph("download");
        StatusText.Text = "Repairing recovery helper…";
        DetailText.Text = "Downloading the verified component to your user profile.";
        try
        {
            await _downloader.EnsureToolsExistAsync(_lifetime.Token);
            if (_isClosed) return;
            _isReady = true;
            DownloadProgress.IsIndeterminate = false;
            DownloadProgress.Value = 100;
            SetGlyph("check");
            StatusText.Text = "Recovery engine ready";
            DetailText.Text = "Lua 5.1–5.4 recovery is available offline. Open the workspace to continue.";
            ActionFeedback.Default(StartButton, "Installed", "/Resources/Icons/check.svg");
            ActionFeedback.Success(StartButton, "Installed");
            WindowsNotifications.Information("Recovery engine ready", "The Lua recovery helper and Java runtime passed their checks.");
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (_isClosed) return;
            DownloadProgress.IsIndeterminate = false;
            SetGlyph("circle-alert");
            StatusText.Text = "Recovery repair failed";
            DetailText.Text = ex.Message;
            StartButton.IsEnabled = true;
            ActionFeedback.Default(StartButton, "Retry repair", "/Resources/Icons/download.svg");
            ActionFeedback.Error(StartButton, "Retry repair");
            WindowsNotifications.Error("Recovery repair failed", ex.Message);
        }
        finally { _isDownloading = false; }
    }

    private void UpdateProgress(string fileName, double progress)
    {
        if (_isClosed || Dispatcher.HasShutdownStarted) return;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_isClosed || !_isDownloading) return;
            DownloadProgress.IsIndeterminate = false;
            DownloadProgress.Value = progress;
            DetailText.Text = $"Downloading {fileName} ({progress:0}%)";
        }));
    }

    private void OpenWorkspace_Click(object sender, RoutedEventArgs e)
    {
        if (_isClosed || _isLaunching) return;
        _isLaunching = true;
        try
        {
            var mainWindow = new MainWindow();
            Application.Current.MainWindow = mainWindow;
            mainWindow.Show();
            Close();
        }
        catch (Exception ex)
        {
            _isLaunching = false;
            ActionFeedback.Error(SkipButton, "Could not open");
            DetailText.Text = ex.Message;
        }
    }
}
