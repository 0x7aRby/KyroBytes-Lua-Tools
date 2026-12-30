using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using Microsoft.Toolkit.Uwp.Notifications;
using Windows.UI.Notifications;

namespace KyroBytesLuaTools.Handlers
{
    /// <summary>Routes transient feedback through the Windows notification center.</summary>
    public static class WindowsNotifications
    {
        private static Action? activationCallback;
        private static bool observingActivation;
        // Offscreen regression fixtures capture feedback without touching Windows registration or showing dialogs.
        internal static Action<string, string, bool>? TestSink { get; set; } = null;
        private static readonly object diagnosticLock = new();
        public static string DiagnosticLogPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KyroBytesLuaTools", "Logs", "notifications.log");

        public static bool Initialize(Action onActivated)
        {
            activationCallback = onActivated;
            try
            {
                if (!observingActivation)
                {
                    // The compat API registers unpackaged WPF apps and their COM activator.
                    ToastNotificationManagerCompat.OnActivated += NotificationActivated;
                    observingActivation = true;
                }
                var notifier = ToastNotificationManagerCompat.CreateToastNotifier();
                RecordDiagnostic($"Initialized; setting={notifier.Setting}; process={Environment.ProcessPath}");
                return ToastNotificationManagerCompat.WasCurrentProcessToastActivated();
            }
            catch (Exception ex)
            {
                RecordDiagnostic($"Registration failed: {ex}");
                return false;
            }
        }

        public static void Shutdown()
        {
            try
            {
                if (observingActivation)
                    ToastNotificationManagerCompat.OnActivated -= NotificationActivated;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Windows notification cleanup failed: {ex.Message}");
            }
            observingActivation = false;
            activationCallback = null;
            // Do not Uninstall here: Windows retains history and can relaunch the app.
        }

        public static ToastContent BuildContent(string title, string message) =>
            new ToastContentBuilder()
                .AddArgument("action", "open-app")
                .SetToastDuration(ToastDuration.Short)
                .AddText(Trim(title, 90))
                .AddText(Trim(message, 320))
                .GetToastContent();

        public static void Information(string title, string message) => Show(title, message, false);

        public static void Error(string title, string message) => Show(title, message, true);

        private static void Show(string title, string message, bool actionableError)
        {
            if (TestSink is { } sink) { sink(title, message, actionableError); return; }
            try
            {
                var notification = new ToastNotification(BuildContent(title, message).GetXml())
                {
                    SuppressPopup = false,
                    ExpirationTime = DateTimeOffset.UtcNow.AddMinutes(10),
                    Tag = GetNotificationTag(title),
                    Group = "kyrobytes"
                };
                notification.Failed += (_, args) => RecordDiagnostic($"Delivery failed; title={title}; error={args.ErrorCode}");
                notification.Dismissed += (_, args) => RecordDiagnostic($"Dismissed; title={title}; reason={args.Reason}");
                var notifier = ToastNotificationManagerCompat.CreateToastNotifier();
                RecordDiagnostic($"Sending; title={title}; setting={notifier.Setting}");
                notifier.Show(notification);
                RecordDiagnostic($"Submitted; title={title}");
                // Windows owns DND, notification permissions, sound and presentation.
            }
            catch (Exception ex)
            {
                RecordDiagnostic($"Submission failed; title={title}: {ex}");
                if (actionableError) ShowNativeError(title, message);
            }
        }

        private static void RecordDiagnostic(string message)
        {
            Debug.WriteLine(message);
            try
            {
                lock (diagnosticLock)
                {
                    string path = DiagnosticLogPath;
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    if (File.Exists(path) && new FileInfo(path).Length > 262144) File.WriteAllText(path, string.Empty);
                    File.AppendAllText(path, $"{DateTimeOffset.Now:O} {message}{Environment.NewLine}");
                }
            }
            catch { /* Diagnostics must never interrupt the user's operation. */ }
        }

        private static string Trim(string? text, int maximumLength)
        {
            string value = (text ?? string.Empty).Trim();
            if (value.Length <= maximumLength) return value;
            int length = maximumLength - 1;
            if (char.IsHighSurrogate(value[length - 1])) length--;
            return value[..length] + "…";
        }

        // Repeated feedback of the same kind replaces its notification-center entry.
        internal static string GetNotificationTag(string title) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(title ?? string.Empty)))[..16];

        private static void NotificationActivated(ToastNotificationActivatedEventArgsCompat args)
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher == null || dispatcher.HasShutdownStarted) return;
            try
            {
                dispatcher.BeginInvoke(new Action(() =>
                {
                    try { activationCallback?.Invoke(); }
                    catch (Exception ex) { Debug.WriteLine($"Notification activation failed: {ex.Message}"); }
                }));
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Notification activation could not be dispatched: {ex.Message}");
            }
        }

        private static void ShowNativeError(string title, string message)
        {
            var application = Application.Current;
            if (application == null || application.Dispatcher.HasShutdownStarted) return;
            void Display()
            {
                try
                {
                    string caption = $"KyroBytes · {title}";
                    if (application.MainWindow is Window owner && owner.IsVisible)
                        MessageBox.Show(owner, message, caption, MessageBoxButton.OK, MessageBoxImage.Error);
                    else
                        MessageBox.Show(message, caption, MessageBoxButton.OK, MessageBoxImage.Error);
                }
                catch (Exception ex) { Debug.WriteLine($"Native error dialog failed: {ex.Message}"); }
            }
            try
            {
                if (application.Dispatcher.CheckAccess()) Display();
                else application.Dispatcher.BeginInvoke(new Action(Display));
            }
            catch (Exception ex) { Debug.WriteLine($"Native error dialog could not be dispatched: {ex.Message}"); }
        }
    }
}
