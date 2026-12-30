using System;
using System.ComponentModel;
using KyroBytesLuaTools.Handlers;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace KyroBytesLuaTools.Views
{
    public partial class MainWindow : Window
    {
        private Border? _activeSection;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWA_TRANSITIONS_FORCEDISABLED = 3;
        private const int DWMWCP_ROUND = 2;

        public MainWindow()
        {
            InitializeComponent();

            StateChanged += OnWindowStateChanged;
            SourceInitialized += OnSourceInitialized;

            MotionPreferences.Current.PropertyChanged += OnMotionPreferenceChanged;
            AuthSession.SessionInvalidated += OnSessionInvalidated;
            AuthSession.StartHeartbeat();
            Closed += (_, _) =>
            {
                AuthSession.SessionInvalidated -= OnSessionInvalidated;
                AuthSession.StopHeartbeat();
            };
            Closed += (_, _) => MotionPreferences.Current.PropertyChanged -= OnMotionPreferenceChanged;
            Closed += (_, _) => AppLifetime.Cancel();

            // Selecting a workspace reveals its page.
            CompilerNav.IsSelected = true;
        }

        // ------------------------------------------------------------------
        // Window chrome
        // ------------------------------------------------------------------

        private void OnSourceInitialized(object? sender, EventArgs e)
        {
            // Ask DWM for rounded corners + a dark frame where supported.
            try
            {
                IntPtr handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                int dark = 1;
                DwmSetWindowAttribute(handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
                int corner = DWMWCP_ROUND;
                DwmSetWindowAttribute(handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));
                // Let DWM animate native system commands. Windows still decides
                // whether to animate according to the user's system preferences.
                int transitionsDisabled = 0;
                DwmSetWindowAttribute(handle, DWMWA_TRANSITIONS_FORCEDISABLED, ref transitionsDisabled, sizeof(int));
            }
            catch
            {
                // Older Windows versions simply keep square corners.
            }

            // WindowChrome owns the full client area, so align maximized bounds
            // with this monitor's work area without covering the taskbar.
            if (PresentationSource.FromVisual(this) is HwndSource source)
            {
                source.AddHook(WndProc);
            }
        }

        [DllImport("dwmapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        // ------------------------------------------------------------------
        // Maximize within the monitor work area
        // ------------------------------------------------------------------

        private const int WM_GETMINMAXINFO = 0x0024;
        private const int MONITOR_DEFAULTTONEAREST = 2;

        [StructLayout(LayoutKind.Sequential)]
        private struct NativePoint
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MinMaxInfo
        {
            public NativePoint Reserved;
            public NativePoint MaxSize;
            public NativePoint MaxPosition;
            public NativePoint MinTrackSize;
            public NativePoint MaxTrackSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo
        {
            public int Size;
            public NativeRect Monitor;
            public NativeRect Work;
            public int Flags;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, int flags);

        [DllImport("user32.dll")]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

        private IntPtr WndProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message != WM_GETMINMAXINFO)
            {
                return IntPtr.Zero;
            }

            IntPtr monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
            if (monitor == IntPtr.Zero)
            {
                return IntPtr.Zero;
            }

            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (!GetMonitorInfo(monitor, ref info))
            {
                return IntPtr.Zero;
            }

            var mmi = Marshal.PtrToStructure<MinMaxInfo>(lParam);
            mmi.MaxPosition.X = info.Work.Left - info.Monitor.Left;
            mmi.MaxPosition.Y = info.Work.Top - info.Monitor.Top;
            mmi.MaxSize.X = info.Work.Right - info.Work.Left;
            mmi.MaxSize.Y = info.Work.Bottom - info.Work.Top;
            var dpi = VisualTreeHelper.GetDpi(this);
            mmi.MinTrackSize.X = Math.Max(mmi.MinTrackSize.X, (int)Math.Ceiling(MinWidth * dpi.DpiScaleX));
            mmi.MinTrackSize.Y = Math.Max(mmi.MinTrackSize.Y, (int)Math.Ceiling(MinHeight * dpi.DpiScaleY));
            Marshal.StructureToPtr(mmi, lParam, true);
            handled = true;

            return IntPtr.Zero;
        }

        private void MinimizeButton_Click(object sender, RoutedEventArgs e)
        {
            SystemCommands.MinimizeWindow(this);
        }

        private void MaximizeButton_Click(object sender, RoutedEventArgs e)
        {
            if (WindowState == WindowState.Maximized)
                SystemCommands.RestoreWindow(this);
            else
                SystemCommands.MaximizeWindow(this);
        }

        private void OnWindowStateChanged(object? sender, EventArgs e)
        {
            bool isMaximized = WindowState == WindowState.Maximized;
            ActionFeedback.Default(MaximizeButton, string.Empty,
                isMaximized ? "/Resources/Icons/copy.svg" : "/Resources/Icons/square.svg");
            string label = isMaximized ? "Restore down" : "Maximize";
            MaximizeButton.ToolTip = label;
            System.Windows.Automation.AutomationProperties.SetName(MaximizeButton, label + " window");

        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        // ------------------------------------------------------------------
        // Navigation
        // ------------------------------------------------------------------

        private void WorkspaceNavigation_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (WorkspaceNavigation.SelectedItem is ListBoxItem item && item.Tag is string section)
                ShowSection(section);
        }
        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (Keyboard.Modifiers != ModifierKeys.Control)
            {
                return;
            }

            switch (e.Key)
            {
                case Key.D1:
                case Key.NumPad1:
                    SelectSection("Compiler");
                    e.Handled = true;
                    break;
                case Key.D2:
                case Key.NumPad2:
                    SelectSection("Decompiler");
                    e.Handled = true;
                    break;
                case Key.D3:
                case Key.NumPad3:
                    SelectSection("Discord");
                    e.Handled = true;
                    break;
            }
        }

        private void SelectSection(string sectionName)
        {
            ListBoxItem target = sectionName switch
            {
                "Decompiler" => DecompilerNav,
                "Discord" => DiscordNav,
                _ => CompilerNav
            };

            if (target.IsSelected != true)
            {
                // SelectionChanged performs the actual switch.
                target.IsSelected = true;
            }
            else
            {
                ShowSection(sectionName);
            }
        }

        private void ShowSection(string sectionName)
        {
            Border target = sectionName switch
            {
                "Decompiler" => DecompilerSection,
                "Discord" => DiscordSection,
                _ => CompilerSection
            };
            if (target == _activeSection) return;
            int index = sectionName == "Decompiler" ? 1 : sectionName == "Discord" ? 2 : 0;
            BreadcrumbText.Text = index == 2 ? "Community" : sectionName;
            foreach (Border section in new[] { CompilerSection, DecompilerSection, DiscordSection })
            {
                section.BeginAnimation(OpacityProperty, null);
                if (section.RenderTransform is TranslateTransform previous) previous.BeginAnimation(TranslateTransform.YProperty, null);
                section.Opacity = 1;
                section.Visibility = section == target ? Visibility.Visible : Visibility.Collapsed;
            }
            _activeSection = target;

            if (MotionPreferences.Current.ShouldAnimate)
            {
                var offset = target.RenderTransform as TranslateTransform ?? new TranslateTransform();
                target.RenderTransform = offset;
                var duration = TimeSpan.FromMilliseconds(360);
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                target.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
                offset.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(14, 0, duration) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
            }
        }

        private void OnSessionInvalidated(string reason)
        {
            AppLifetime.Cancel();
            var loginWindow = new LoginWindow(reason);
            Application.Current.MainWindow = loginWindow;
            loginWindow.Show();
            Close();
        }

        private void OnMotionPreferenceChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(MotionPreferences.ShouldAnimate)) return;
            foreach (Border section in new[] { CompilerSection, DecompilerSection, DiscordSection })
            {
                section.BeginAnimation(OpacityProperty, null);
                section.Opacity = 1;
                if (section.RenderTransform is TranslateTransform offset)
                {
                    offset.BeginAnimation(TranslateTransform.YProperty, null);
                    offset.Y = 0;
                }
            }

        }
    }
}
