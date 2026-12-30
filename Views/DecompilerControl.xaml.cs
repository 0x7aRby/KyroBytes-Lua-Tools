using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Win32;
using KyroBytesLuaTools.Handlers;

namespace KyroBytesLuaTools.Views
{
    public partial class DecompilerControl : UserControl
    {
        private List<string> selectedFiles = new List<string>();
        private readonly Handlers.DecompilerHandler decompilerHandler;
        private bool isBusy;
        private bool observingMotion;
        private bool dropHighlighted;
        private int recoveredCount;
        private int failedCount;
        private int sessionFileCount;
        private int startedFileCount;
        private CancellationTokenSource? runCancellation;
        private string? lastOutputDirectory;

        private sealed class SelectedSourceFile
        {
            public string Name { get; }
            public string FullPath { get; }

            public SelectedSourceFile(string path)
            {
                Name = Path.GetFileName(path);
                FullPath = path;
            }
        }

        private static readonly string[] SupportedExtensions = { ".luac", ".luc" };

        public DecompilerControl()
        {
            InitializeComponent();
            decompilerHandler = new Handlers.DecompilerHandler();
            decompilerHandler.OnLogMessage += (message) =>
            {
                Dispatcher.BeginInvoke(new Action(() => AppendToConsole(message)));
            };
            decompilerHandler.OnFileCompleted += result => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!isBusy) return;
                if (result.Success) recoveredCount++; else failedCount++;
                SessionProgress.Value = recoveredCount + failedCount;
                WorkflowInputCount.Text = $"{recoveredCount + failedCount} of {sessionFileCount} files processed";
            }));
            SetBusy(false);
            IsVisibleChanged += (_, _) => UpdateBusyMotion();
        }

        private void Workspace_Loaded(object sender, RoutedEventArgs e)
        {
            if (!observingMotion)
            {
                Handlers.MotionPreferences.Current.PropertyChanged += MotionPreferenceChanged;
                observingMotion = true;
            }

            UpdateBusyMotion();
        }

        private void Workspace_Unloaded(object sender, RoutedEventArgs e)
        {
            if (observingMotion)
            {
                Handlers.MotionPreferences.Current.PropertyChanged -= MotionPreferenceChanged;
                observingMotion = false;
            }

            SessionProgress.IsIndeterminate = false;
        }

        private void MotionPreferenceChanged(object? sender, PropertyChangedEventArgs e)
        {
            UpdateBusyMotion();
            if (!Handlers.MotionPreferences.Current.ShouldAnimate)
            {
                SelectionCard.BeginAnimation(OpacityProperty, null);
                StatusText.BeginAnimation(OpacityProperty, null);
                DropZoneGlow.BeginAnimation(OpacityProperty, null);
                DropZoneGlow.Opacity = dropHighlighted ? 1 : 0;
                if (SelectionCard.RenderTransform is TranslateTransform translation)
                    translation.BeginAnimation(TranslateTransform.YProperty, null);
            }
        }

        private void SetBusy(bool busy)
        {
            isBusy = busy;
            DecompileButton.IsEnabled = !busy && selectedFiles.Count > 0;
            InputDropZone.IsEnabled = !busy;
            ClearSelectionButton.IsEnabled = !busy;
            ChooseLuacFilesButton.IsEnabled = !busy;
            PreserveCommentsToggle.IsEnabled = !busy;
            ClearDecompilerConsoleButton.IsEnabled = !busy;
            CancelDecompileButton.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            CancelDecompileButton.IsEnabled = busy;
            if (!busy) ActionFeedback.Reset(CancelDecompileButton);
            if (busy) ProcessingIndicator.Visibility = Visibility.Visible;
            UpdateBusyMotion();
        }

        private void UpdateBusyMotion()
        {
            // Use the library's progress animation and stop it when the view is
            // hidden or the user has reduced motion enabled.
            SessionProgress.IsIndeterminate = isBusy && IsLoaded && IsVisible &&
                Handlers.MotionPreferences.Current.ShouldAnimate;
        }

        // ------------------------------------------------------------------
        // File selection
        // ------------------------------------------------------------------

        private void ChooseLuacFilesButton_Click(object sender, RoutedEventArgs e)
        {
            if (isBusy) return;
            var dialog = new OpenFileDialog
            {
                Title = "Select LUAC Files",
                Filter = "Compiled Lua Files (*.luac;*.luc)|*.luac;*.luc|All Files (*.*)|*.*",
                Multiselect = true,
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop)
            };

            if (dialog.ShowDialog() == true)
            {
                SetSelection(dialog.FileNames);
                if (selectedFiles.Count > 0)
                    Handlers.ActionFeedback.Success(ChooseLuacFilesButton, "Files selected");
                else
                    Handlers.ActionFeedback.Error(ChooseLuacFilesButton, "No valid files");
            }
        }

        private void ClearSelectionButton_Click(object sender, RoutedEventArgs e)
        {
            if (isBusy || selectedFiles.Count == 0) return;
            SetSelection(Array.Empty<string>());
            SetStatus("Ready", "TextMuted");
            Handlers.ActionFeedback.Success(ClearSelectionButton, "Cleared");
        }

        private void InputDropZone_DragOver(object sender, DragEventArgs e)
        {
            bool hasFiles = !isBusy && e.Data.GetDataPresent(DataFormats.FileDrop);
            e.Effects = hasFiles ? DragDropEffects.Copy : DragDropEffects.None;
            DropZoneHighlight(hasFiles);
            e.Handled = true;
        }

        private void InputDropZone_DragLeave(object sender, DragEventArgs e)
        {
            DropZoneHighlight(false);
        }

        private void InputDropZone_Drop(object sender, DragEventArgs e)
        {
            DropZoneHighlight(false);
            e.Handled = true;

            if (isBusy || !e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                return;
            }

            if (e.Data.GetData(DataFormats.FileDrop) is not string[] dropped)
            {
                return;
            }

            var files = FileSelection.Collect(dropped, SupportedExtensions, AppendToConsole);

            if (files.Count == 0)
            {
                AppendToConsole("No .luac or .luc files found in the dropped item.");
                SetStatus("Unsupported file", "WarningColor");
                return;
            }

            SetSelection(files);
        }

        private void DropZoneHighlight(bool active)
        {
            if (dropHighlighted == active) return;
            dropHighlighted = active;
            DropZoneRect.Stroke = (Brush)FindResource(active ? "AccentColor" : "BorderStrong");
            DropZoneHeadline.Text = active ? "Release to select files" : "Drop compiled Lua files";
            double opacity = active ? 1 : 0;
            DropZoneGlow.BeginAnimation(OpacityProperty, null);
            DropZoneGlow.Opacity = opacity;
            if (Handlers.MotionPreferences.Current.ShouldAnimate)
                DropZoneGlow.BeginAnimation(OpacityProperty, new DoubleAnimation(active ? 0 : 1, opacity, TimeSpan.FromMilliseconds(180))
                {
                    FillBehavior = FillBehavior.Stop,
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                });
        }

        private void SetSelection(IEnumerable<string> files)
        {
            if (isBusy) return;
            Handlers.ActionFeedback.Reset(DecompileButton);
            var requested = files.ToList();
            selectedFiles = requested
                .Where(path => File.Exists(path) && SupportedExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            SelectedFileList.ItemsSource = selectedFiles.Select(path => new SelectedSourceFile(path)).ToList();
            DecompileButton.IsEnabled = selectedFiles.Count > 0;
            ProcessingIndicator.Visibility = Visibility.Collapsed;
            EmptySelectionText.Visibility = selectedFiles.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            if (selectedFiles.Count == 0)
            {
                SelectionCard.Visibility = Visibility.Collapsed;
                WorkflowResultText.Text = "Select compiled Lua files to begin.";
                WorkflowResultText.Foreground = (Brush)FindResource("TextMuted");
                if (requested.Count > 0)
                {
                    AppendToConsole("No supported .luac or .luc files selected.");
                    SetStatus("Unsupported file", "WarningColor");
                }
                return;
            }

            SelectionCard.Visibility = Visibility.Visible;

            string count = selectedFiles.Count == 1 ? "1 file" : $"{selectedFiles.Count} files";
            SelectionCountText.Text = $"{count} selected";
            WorkflowResultText.Text = $"{count} ready to decompile.";
            WorkflowResultText.Foreground = (Brush)FindResource("TextSecondary");
            RevealSelection();

            AppendToConsole($"Selected {count} for decompilation.");
            foreach (var file in selectedFiles.Take(3))
            {
                AppendToConsole($"  · {Path.GetFileName(file)}");
            }
            if (selectedFiles.Count > 3)
            {
                AppendToConsole($"  · … and {selectedFiles.Count - 3} more");
            }

            SetStatus("Files ready", "AccentColor");
        }

        private void RevealSelection()
        {
            SelectionCard.BeginAnimation(OpacityProperty, null);
            SelectionCard.Opacity = 1;
            SelectionCard.RenderTransform = new TranslateTransform();
            if (!Handlers.MotionPreferences.Current.ShouldAnimate) return;
            var duration = TimeSpan.FromMilliseconds(240);
            SelectionCard.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, duration) { FillBehavior = FillBehavior.Stop });
            ((TranslateTransform)SelectionCard.RenderTransform).BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(7, 0, duration)
                {
                    FillBehavior = FillBehavior.Stop,
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                });
        }

        // ------------------------------------------------------------------
        // Decompilation
        // ------------------------------------------------------------------

        private async void DecompileButton_Click(object sender, RoutedEventArgs e)
        {
            if (isBusy) return;
            if (selectedFiles.Count == 0)
            {
                AppendToConsole("Error: no files selected for decompilation.");
                SetStatus("No files selected", "WarningColor");
                WorkflowResultText.Text = "Choose your .luac or .luc files to begin.";
                WorkflowResultText.Foreground = (Brush)FindResource("WarningColor");
                Handlers.ActionFeedback.Error(DecompileButton, "Select files");
                ChooseLuacFilesButton.Focus();
                return;
            }

            var options = new DecompilationOptions
            {
                OutputFormat = "Lua Source",
                PreserveComments = PreserveCommentsToggle.IsChecked == true,
                RestoreVariableNames = true
            };

            recoveredCount = 0;
            failedCount = 0;
            sessionFileCount = selectedFiles.Count;
            startedFileCount = 0;
            SessionProgress.Maximum = Math.Max(1, sessionFileCount);
            SessionProgress.Value = 0;
            WorkflowInputCount.Text = $"Starting {sessionFileCount} {(sessionFileCount == 1 ? "file" : "files")}…";
            SetBusy(true);
            Handlers.ActionFeedback.Busy(DecompileButton, "Decompiling…");
            SetStatus("Decompiling…", "AccentColor");
            WorkflowResultText.Text = "Reading compiled Lua files…";
            WorkflowResultText.Foreground = (Brush)FindResource("AccentColor");
            AppendToConsole("Recovering formatted Lua source…");
            runCancellation = CancellationTokenSource.CreateLinkedTokenSource(AppLifetime.ShutdownToken);

            try
            {
                BatchResult result = await decompilerHandler.DecompileFilesAsync(selectedFiles.ToList(), options, cancellationToken: runCancellation.Token);
                SetBusy(false);
                lastOutputDirectory = result.OutputDirectory;
                recoveredCount = result.SucceededCount;
                failedCount = result.FailedCount;
                SessionProgress.Value = result.CompletedCount;
                WorkflowInputCount.Text = $"{result.CompletedCount} of {result.TotalCount} files processed";
                if (result.Cancelled)
                {
                    SetStatus("Cancelled", "WarningColor");
                    WorkflowResultText.Text = $"Cancelled · {result.SucceededCount} files saved · {result.FailedCount} failed";
                    WorkflowResultText.Foreground = (Brush)FindResource("TextSecondary");
                    ActionFeedback.Reset(DecompileButton);
                }
                else if (failedCount > 0)
                {
                    SetStatus(recoveredCount > 0 ? "Finished with issues" : "Failed", recoveredCount > 0 ? "WarningColor" : "DangerColor");
                    WorkflowResultText.Text = $"{recoveredCount} outputs saved · {failedCount} failed. Check the session log.";
                    WorkflowResultText.Foreground = (Brush)FindResource(recoveredCount > 0 ? "WarningColor" : "DangerColor");
                    SessionLogExpander.IsExpanded = true;
                    Handlers.ActionFeedback.Error(DecompileButton, recoveredCount > 0 ? "Review issues" : "Failed");
                    Handlers.WindowsNotifications.Error("Decompilation finished with issues", WorkflowResultText.Text);
                }
                else
                {
                    SetStatus("Complete", "SuccessColor");
                    WorkflowResultText.Text = $"{recoveredCount} {(recoveredCount == 1 ? "file" : "files")} saved. Test recovered code before using it.";
                    WorkflowResultText.Foreground = (Brush)FindResource("SuccessColor");
                    ActionFeedback.Success(DecompileButton, "Files saved");
                    WindowsNotifications.Information("Decompilation complete", WorkflowResultText.Text);
                }
            }
            catch (Exception ex)
            {
                AppendToConsole($"Error: {ex.Message}");
                SetStatus("Failed", "DangerColor");
                WorkflowResultText.Text = "Recovery stopped. The session log has the details.";
                WorkflowResultText.Foreground = (Brush)FindResource("DangerColor");
                WorkflowInputCount.Text = $"Interrupted · {recoveredCount} outputs saved";
                SessionLogExpander.IsExpanded = true;
                Handlers.ActionFeedback.Error(DecompileButton, "Failed");
                Handlers.WindowsNotifications.Error("Decompilation stopped", ex.Message);
            }
            finally
            {
                SetBusy(false);
                runCancellation.Dispose();
                runCancellation = null;
            }
        }

        private void CancelDecompileButton_Click(object sender, RoutedEventArgs e)
        {
            runCancellation?.Cancel();
            CancelDecompileButton.IsEnabled = false;
            ActionFeedback.Busy(CancelDecompileButton, "Cancelling…");
        }

        private void OpenDecompilerOutputButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string outputPath = lastOutputDirectory ?? OutputPaths.GetDefaultOutputDirectory("KyroBytesDecompilerOutput");
                if (!Directory.Exists(outputPath))
                {
                    Directory.CreateDirectory(outputPath);
                }

                using var explorer = System.Diagnostics.Process.Start("explorer.exe", outputPath);
                if (explorer == null)
                    throw new InvalidOperationException("Windows did not start the output folder.");
                AppendToConsole($"Opened output folder: {outputPath}");
                Handlers.ActionFeedback.Success(OpenDecompilerOutputButton, "Opened");
            }
            catch (Exception ex)
            {
                AppendToConsole($"Error opening output folder: {ex.Message}");
                SetStatus("Failed", "DangerColor");
                Handlers.ActionFeedback.Error(OpenDecompilerOutputButton, "Failed");
                Handlers.WindowsNotifications.Error("Could not open the output folder", ex.Message);
            }
        }

        // ------------------------------------------------------------------
        // Console helpers
        // ------------------------------------------------------------------

        private void CopyDecompilerConsoleButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!string.IsNullOrEmpty(DecompilerConsoleOutput.Text))
                {
                    Clipboard.SetText(DecompilerConsoleOutput.Text);
                    Handlers.ActionFeedback.Success(CopyDecompilerConsoleButton, "Copied");
                    Handlers.WindowsNotifications.Information("Decompiler log copied", "The session log is ready to paste.");
                }
            }
            catch (Exception ex)
            {
                AppendToConsole($"Could not copy log: {ex.Message}");
                Handlers.ActionFeedback.Error(CopyDecompilerConsoleButton, "Failed");
                Handlers.WindowsNotifications.Error("Could not copy the decompiler log", ex.Message);
            }
        }

        private void ClearDecompilerConsoleButton_Click(object sender, RoutedEventArgs e)
        {
            if (isBusy) return;
            if (string.IsNullOrEmpty(DecompilerConsoleOutput.Text)) return;
            DecompilerConsoleOutput.Text = "Session log cleared." + Environment.NewLine;
            Handlers.ActionFeedback.Success(ClearDecompilerConsoleButton, "Cleared");
        }

        private void AppendToConsole(string message)
        {
            if (isBusy && message.StartsWith("[file] ", StringComparison.Ordinal))
            {
                startedFileCount++;
                SessionProgress.Value = Math.Max(0, startedFileCount - 1);
                WorkflowInputCount.Text = $"Processing file {startedFileCount} of {sessionFileCount}";
                WorkflowResultText.Text = $"Decompiling {message.Substring(7)}…";
            }

            bool followLog = DecompilerConsoleOutput.ExtentHeight - DecompilerConsoleOutput.ViewportHeight - DecompilerConsoleOutput.VerticalOffset < 24;
            if (string.IsNullOrWhiteSpace(message))
            {
                DecompilerConsoleOutput.AppendText(Environment.NewLine);
                if (followLog) DecompilerConsoleOutput.ScrollToEnd();
                return;
            }

            string timestamp = DateTime.Now.ToString("HH:mm:ss");
            DecompilerConsoleOutput.AppendText($"[{timestamp}] {message}{Environment.NewLine}");
            if (DecompilerConsoleOutput.Text.Length > 180_000)
            {
                string tail = DecompilerConsoleOutput.Text.Substring(60_000);
                int firstLineEnd = tail.IndexOf('\n');
                DecompilerConsoleOutput.Text = "[Earlier session messages trimmed]" + Environment.NewLine +
                    (firstLineEnd >= 0 ? tail.Substring(firstLineEnd + 1) : tail);
            }
            if (followLog) DecompilerConsoleOutput.ScrollToEnd();
        }

        private void SetStatus(string text, string brushKey)
        {
            StatusText.Text = text;
            StatusDot.Fill = (Brush)FindResource(brushKey);
            StatusText.BeginAnimation(OpacityProperty, null);
            if (Handlers.MotionPreferences.Current.ShouldAnimate)
                StatusText.BeginAnimation(OpacityProperty, new DoubleAnimation(0.45, 1, TimeSpan.FromMilliseconds(180))
                {
                    FillBehavior = FillBehavior.Stop
                });
        }
    }
}

