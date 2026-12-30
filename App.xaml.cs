using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using KyroBytesLuaTools.Handlers;
using KyroBytesLuaTools.Views;

namespace KyroBytesLuaTools
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            bool notificationLaunch = WindowsNotifications.Initialize(BringApplicationToFront);
            base.OnStartup(e);

            var authConfig = KyroBytes.Auth.KeyAuthConfig.Load();
            Window window = authConfig.IsConfigured
                ? new LoginWindow()
                : notificationLaunch ? new MainWindow() : new StartupWindow();
            MainWindow = window;
            window.Show();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            AuthSession.Clear();
            AppLifetime.Cancel();
            WindowsNotifications.Shutdown();
            base.OnExit(e);
        }

        private void BringApplicationToFront()
        {
            Window? window = MainWindow;
            if (window == null)
            {
                window = new MainWindow();
                MainWindow = window;
            }
            if (!window.IsVisible) window.Show();
            if (window.WindowState == WindowState.Minimized) SystemCommands.RestoreWindow(window);
            window.Activate();
            SetForegroundWindow(new WindowInteropHelper(window).Handle);
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetForegroundWindow(IntPtr window);
    }
}
