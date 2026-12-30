using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using KyroBytesLuaTools.Handlers;
using Microsoft.Win32;

namespace KyroBytesLuaTools.Views
{
    public partial class CompilerControl : UserControl
    {
        private List<string> selectedFiles = new();
        private readonly CompilerHandler compilerHandler;
        private readonly ConcurrentQueue<string> pendingLogs = new();
        private readonly DispatcherTimer logTimer;
        private readonly Stopwatch buildWatch = new();
        private bool isProcessing;
        private bool motionSubscribed;
        private int processedFiles;
        private int failedFiles;
        private CancellationTokenSource? runCancellation;
        private string? lastOutputDirectory;

        private sealed record SourceFileItem(string Name, string Directory, string Size, string FullPath);

        public CompilerControl()
        {
            InitializeComponent();
            compilerHandler = new CompilerHandler();
            // Batch log updates so large jobs never redraw the terminal for every line.
            compilerHandler.OnLogMessage += message => pendingLogs.Enqueue(message);
            compilerHandler.OnFileCompleted += result => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!isProcessing) return;
                processedFiles++;
                if (!result.Success) failedFiles++;
            }));
            logTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(60)
            };
            logTimer.Tick += (_, _) =>
            {
                FlushLogs();
                ElapsedText.Text = $"{buildWatch.Elapsed.TotalSeconds:0.0}s";
            };
            Unloaded += CompilerControl_Unloaded;
        }

        private void CompilerControl_Loaded(object sender, RoutedEventArgs e)
        {
            UpdateQueueHeight();
            if (!motionSubscribed)
            {
                MotionPreferences.Current.PropertyChanged += MotionPreferences_Changed;
                motionSubscribed = true;
            }
        }

        private void CompilerControl_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateQueueHeight();

        private void UpdateQueueHeight()
        {
            if (SourceFileList == null || SelectionCard == null) return;
            // Give the file queue available space without pushing the action below small windows.
            double queueHeight = selectedFiles.Count == 0 ? 68 : Math.Clamp(ActualHeight - 486, 68, 200);
            SourceFileList.Height = queueHeight;
            SelectionCard.MinHeight = queueHeight;
        }

        private void CompilerControl_Unloaded(object sender, RoutedEventArgs e)
        {
            if (motionSubscribed)
            {
                MotionPreferences.Current.PropertyChanged -= MotionPreferences_Changed;
                motionSubscribed = false;
            }
        }

        private void MotionPreferences_Changed(object? sender, PropertyChangedEventArgs e)
        {
            if (!MotionPreferences.Current.ShouldAnimate)
            {
                BuildProgress.BeginAnimation(System.Windows.Controls.Primitives.RangeBase.ValueProperty, null);
                DropZoneGlow.BeginAnimation(OpacityProperty, null);
                SelectionCard.BeginAnimation(OpacityProperty, null);
                SelectionCard.Opacity = 1;
            }
        }

        private void ChooseFilesButton_Click(object sender, RoutedEventArgs e)
        {
            if (isProcessing) return;
            var dialog = new OpenFileDialog
            {
                Title = "Select Lua source files",
                Filter = "Lua source files (*.lua)|*.lua",
                Multiselect = true,
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop)
            };
            if (dialog.ShowDialog() != true) return;
            SetSelection(dialog.FileNames);
            if (selectedFiles.Count > 0) ActionFeedback.Success(ChooseFilesButton, "Files selected");
            else ActionFeedback.Error(ChooseFilesButton, "No Lua files");
        }

        private void ChooseFolderButton_Click(object sender, RoutedEventArgs e)
        {
            if (isProcessing) return;
            var dialog = new OpenFolderDialog { Title = "Choose a Lua source folder" };
            if (dialog.ShowDialog() != true) return;
            try
            {
                SetSelection(FileSelection.Collect(new[] { dialog.FolderName }, new[] { ".lua" }, AppendToConsole));
                if (selectedFiles.Count == 0)
                {
                    AppendToConsole("No .lua files were found in the selected folder.");
                    SetStatus("No Lua files found", "WarningColor");
                    ActionFeedback.Error(ChooseFolderButton, "No Lua files");
                }
                else ActionFeedback.Success(ChooseFolderButton, "Folder selected");
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                AppendToConsole($"Could not read the selected folder: {ex.Message}");
                SetStatus("Folder unavailable", "WarningColor");
                SetLogVisible(true);
                ActionFeedback.Error(ChooseFolderButton, "Folder failed");
                WindowsNotifications.Error("Could not read the source folder", ex.Message);
            }
        }

        private void ClearSelectionButton_Click(object sender, RoutedEventArgs e)
        {
            if (isProcessing) return;
            SetSelection(Array.Empty<string>());
            SetStatus("Ready to build", "AccentColor");
            ActionFeedback.Success(ClearSelectionButton, "Selection cleared");
        }

        private void InputDropZone_DragOver(object sender, DragEventArgs e)
        {
            bool hasFiles = !isProcessing && e.Data.GetDataPresent(DataFormats.FileDrop);
            e.Effects = hasFiles ? DragDropEffects.Copy : DragDropEffects.None;
            DropZoneHighlight(hasFiles);
            e.Handled = true;
        }

        private void InputDropZone_DragLeave(object sender, DragEventArgs e) => DropZoneHighlight(false);

        private void InputDropZone_Drop(object sender, DragEventArgs e)
        {
            DropZoneHighlight(false);
            e.Handled = true;
            if (isProcessing || !e.Data.GetDataPresent(DataFormats.FileDrop) ||
                e.Data.GetData(DataFormats.FileDrop) is not string[] dropped) return;

            var files = FileSelection.Collect(dropped, new[] { ".lua" }, AppendToConsole);
            if (files.Count == 0)
            {
                AppendToConsole("No readable .lua files were found in the dropped items.");
                SetStatus("Check source files", "WarningColor");
                return;
            }
            SetSelection(files);
        }

        private void DropZoneHighlight(bool active)
        {
            DropZoneRect.Stroke = (Brush)FindResource(active ? "AccentColor" : "BorderStrong");
            double target = active ? .6 : 0;
            if (MotionPreferences.Current.ShouldAnimate)
                DropZoneGlow.BeginAnimation(OpacityProperty, new DoubleAnimation(target, TimeSpan.FromMilliseconds(180)));
            else
            {
                DropZoneGlow.BeginAnimation(OpacityProperty, null);
                DropZoneGlow.Opacity = target;
            }
        }

        private void SetSelection(IEnumerable<string> files)
        {
            ActionFeedback.Reset(CompileButton);
            selectedFiles = files.Where(file => File.Exists(file) &&
                    file.EndsWith(".lua", StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            UpdateQueueHeight();
            SelectionCountText.Text = selectedFiles.Count == 1 ? "1 file" : $"{selectedFiles.Count} files";
            ClearSelectionButton.IsEnabled = selectedFiles.Count > 0;
            BuildProgress.BeginAnimation(System.Windows.Controls.Primitives.RangeBase.ValueProperty, null);
            BuildProgress.Maximum = Math.Max(1, selectedFiles.Count);
            BuildProgress.Value = 0;
            BuildProgressText.Text = selectedFiles.Count == 0 ? string.Empty : $"0 / {selectedFiles.Count}";
            BuildProgress.Visibility = selectedFiles.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            ElapsedText.Text = string.Empty;
            BuildSummaryText.Text = selectedFiles.Count == 0 ? "Select sources to begin." : "Sources ready to compile.";
            if (selectedFiles.Count == 0)
            {
                SourceFileList.ItemsSource = null;
                SourceFileList.Visibility = Visibility.Collapsed;
                SourceEmptyState.Visibility = Visibility.Visible;
                SelectedFilesText.Text = "Choose Lua source files to begin.";
                SelectedFilesText.ToolTip = null;
                SelectionSizeText.Text = string.Empty;
                return;
            }

            string count = selectedFiles.Count == 1 ? "1 file" : $"{selectedFiles.Count} files";
            SelectedFilesText.Text = $"{count} ready";
            long totalBytes = 0;
            var queue = new List<SourceFileItem>();
            foreach (string file in selectedFiles)
            {
                long fileBytes = 0;
                try { fileBytes = new FileInfo(file).Length; totalBytes += fileBytes; }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
                queue.Add(new SourceFileItem(Path.GetFileName(file), Path.GetDirectoryName(file) ?? string.Empty,
                    FormatSize(fileBytes), file));
            }
            SourceFileList.ItemsSource = queue;
            SourceFileList.Visibility = Visibility.Visible;
            SourceEmptyState.Visibility = Visibility.Collapsed;
            SelectionSizeText.Text = FormatSize(totalBytes);
            if (MotionPreferences.Current.ShouldAnimate)
                SelectionCard.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
            AppendToConsole($"Queued {count} ({FormatSize(totalBytes)}) to compile.");
            SetStatus("Sources ready", "AccentColor");
        }

        private static string FormatSize(long bytes) => bytes >= 1024 * 1024
            ? $"{bytes / 1048576d:0.0} MB" : bytes >= 1024 ? $"{bytes / 1024d:0.0} KB" : $"{bytes} B";

        private async void CompileButton_Click(object sender, RoutedEventArgs e)
        {
            if (isProcessing) return;
            if (selectedFiles.Count == 0)
            {
                AppendToConsole("Choose at least one .lua source before starting a build.");
                SetStatus("Select source files", "WarningColor");
                ActionFeedback.Error(CompileButton, "Select files");
                ChooseFilesButton.Focus();
                return;
            }

            var options = new CompilerOptions
            {
                TargetVersion = TargetVersionCombo.SelectedIndex switch
                { 0 => LuaVersion.Lua51, 1 => LuaVersion.Lua52, 2 => LuaVersion.Lua53, _ => LuaVersion.Lua54 },
                StripDebug = DebugToggle.IsChecked != true,
                ValidateOnly = ValidateOnlyToggle.IsChecked == true
            };
            var runFiles = selectedFiles.ToList();
            processedFiles = failedFiles = 0;
            BuildProgress.BeginAnimation(System.Windows.Controls.Primitives.RangeBase.ValueProperty, null);
            BuildProgress.Maximum = runFiles.Count;
            BuildProgress.Value = 0;
            BuildProgressText.Text = $"0 / {runFiles.Count}";
            BuildSummaryText.Text = "Processing source files…";
            SetBusy(true);
            buildWatch.Restart();
            logTimer.Start();
            AppendToConsole(options.ValidateOnly ? "Checking Lua syntax…" : "Compiling real Lua bytecode…");
            runCancellation = CancellationTokenSource.CreateLinkedTokenSource(AppLifetime.ShutdownToken);
            try
            {
                BatchResult result = await compilerHandler.CompileFilesAsync(runFiles, options, token: runCancellation.Token);
                SetBusy(false);
                lastOutputDirectory = result.OutputDirectory;
                processedFiles = result.CompletedCount;
                failedFiles = result.FailedCount;
                string outcome = options.ValidateOnly ? "validated" : "compiled";
                BuildSummaryText.Text = result.Cancelled
                    ? $"Cancelled · {result.SucceededCount} {outcome} · {result.FailedCount} failed"
                    : $"{result.SucceededCount} {outcome} · {result.FailedCount} failed";
                if (result.Cancelled)
                {
                    SetStatus("Cancelled", "WarningColor");
                    ActionFeedback.Reset(CompileButton);
                }
                else if (result.FailedCount > 0)
                {
                    SetLogVisible(true);
                    SetStatus("Completed with errors", "WarningColor");
                    ActionFeedback.Error(CompileButton, result.SucceededCount > 0 ? "Some files failed" : "Build failed");
                    WindowsNotifications.Error("Compilation finished with errors", BuildSummaryText.Text);
                }
                else
                {
                    SetStatus(options.ValidateOnly ? "Syntax valid" : "Build complete", "SuccessColor");
                    ActionFeedback.Success(CompileButton, options.ValidateOnly ? "Syntax valid" : "Files compiled");
                    WindowsNotifications.Information(options.ValidateOnly ? "Syntax check complete" : "Compilation complete", BuildSummaryText.Text);
                }
            }
            catch (Exception ex)
            {
                SetBusy(false);
                pendingLogs.Enqueue($"[fatal] Build interrupted: {ex.Message}");
                BuildSummaryText.Text = "Build interrupted · inspect the log";
                SetStatus("Build interrupted", "DangerColor");
                SetLogVisible(true);
                ActionFeedback.Error(CompileButton, "Build failed");
                WindowsNotifications.Error("Compilation stopped", ex.Message);
            }
            finally
            {
                buildWatch.Stop();
                logTimer.Stop();
                FlushLogs();
                ElapsedText.Text = $"{buildWatch.Elapsed.TotalSeconds:0.0}s";
                SetBusy(false);
                runCancellation.Dispose();
                runCancellation = null;
            }
        }

        private void CancelCompileButton_Click(object sender, RoutedEventArgs e)
        {
            runCancellation?.Cancel();
            CancelCompileButton.IsEnabled = false;
            ActionFeedback.Busy(CancelCompileButton, "Cancelling…");
        }

        private void SetBusy(bool busy)
        {
            isProcessing = busy;
            CompileButton.IsEnabled = !busy;
            ChooseFilesButton.IsEnabled = !busy;
            ChooseFolderButton.IsEnabled = !busy;
            ClearSelectionButton.IsEnabled = !busy && selectedFiles.Count > 0;
            TargetVersionCombo.IsEnabled = !busy;
            ValidateOnlyToggle.IsEnabled = !busy;
            DebugToggle.IsEnabled = !busy;
            ClearConsoleButton.IsEnabled = !busy;
            CancelCompileButton.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            CancelCompileButton.IsEnabled = busy;
            if (!busy) ActionFeedback.Reset(CancelCompileButton);
            if (busy)
            {
                ActionFeedback.Busy(CompileButton, "Building…");
                SetStatus("Compiling…", "AccentColor");
            }
        }

        private void FlushLogs()
        {
            var batch = new StringBuilder();
            while (pendingLogs.TryDequeue(out string? message))
            {
                batch.AppendLine($"[{DateTime.Now:HH:mm:ss}] {message}");
                if (isProcessing && message.StartsWith("[file] ", StringComparison.Ordinal))
                    BuildSummaryText.Text = $"Building {message.Substring(7)}…";
            }
            if (batch.Length == 0) return;
            AppendLogText(batch.ToString());
            int completed = Math.Min(processedFiles, selectedFiles.Count);
            BuildProgressText.Text = $"{completed} / {selectedFiles.Count}";
            double previous = BuildProgress.Value;
            BuildProgress.BeginAnimation(System.Windows.Controls.Primitives.RangeBase.ValueProperty, null);
            BuildProgress.Value = completed;
            if (MotionPreferences.Current.ShouldAnimate)
                BuildProgress.BeginAnimation(System.Windows.Controls.Primitives.RangeBase.ValueProperty,
                    new DoubleAnimation(previous, completed, TimeSpan.FromMilliseconds(240))
                    { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop });
        }

        private void OpenOutputButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string outputPath = lastOutputDirectory ?? OutputPaths.GetDefaultOutputDirectory("KyroBytesOutput");
                Directory.CreateDirectory(outputPath);
                using var process = Process.Start("explorer.exe", outputPath);
                if (process == null) throw new InvalidOperationException("Windows did not start File Explorer.");
                AppendToConsole($"Opened output folder: {outputPath}");
                ActionFeedback.Success(OpenOutputButton, "Output opened");
            }
            catch (Exception ex)
            {
                AppendToConsole($"Could not open the output folder: {ex.Message}");
                SetStatus("Output unavailable", "DangerColor");
                ActionFeedback.Error(OpenOutputButton, "Open failed");
                WindowsNotifications.Error("Could not open the output folder", ex.Message);
            }
        }

        private void CopyConsoleButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Clipboard.SetText(ConsoleOutput.Text);
                ActionFeedback.Success(CopyConsoleButton, "Log copied");
                WindowsNotifications.Information("Compiler log copied", "The build log is ready to paste.");
            }
            catch (Exception ex)
            {
                AppendToConsole($"Could not copy log: {ex.Message}");
                ActionFeedback.Error(CopyConsoleButton, "Copy failed");
                WindowsNotifications.Error("Could not copy the compiler log", ex.Message);
            }
        }

        private void ClearConsoleButton_Click(object sender, RoutedEventArgs e)
        {
            if (isProcessing) return;
            ConsoleOutput.Text = "Log cleared. Ready for your next build." + Environment.NewLine;
            ActionFeedback.Success(ClearConsoleButton, "Log cleared");
        }

        private void ToggleLogButton_Click(object sender, RoutedEventArgs e) =>
            SetLogVisible(LogPanel.Visibility != Visibility.Visible);

        private void SetLogVisible(bool visible)
        {
            LogPanel.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            ActionFeedback.Default(ToggleLogButton, visible ? "Hide log" : "Show log");
            System.Windows.Automation.AutomationProperties.SetName(ToggleLogButton,
                visible ? "Hide compiler activity log" : "Show compiler activity log");
        }

        private void AppendToConsole(string message) => AppendLogText($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");

        private void AppendLogText(string text)
        {
            // Keep long sessions bounded; retain the latest 120K characters.
            const int retainedCharacters = 120000;
            if (ConsoleOutput.Text.Length + text.Length > retainedCharacters)
            {
                string combined = ConsoleOutput.Text + text;
                ConsoleOutput.Text = combined.Substring(Math.Max(0, combined.Length - retainedCharacters));
            }
            else ConsoleOutput.AppendText(text);
            ConsoleOutput.ScrollToEnd();
        }

        private void SetStatus(string text, string brushKey)
        {
            StatusText.Text = text;
            StatusDot.Fill = (Brush)FindResource(brushKey);
        }
    }
}
