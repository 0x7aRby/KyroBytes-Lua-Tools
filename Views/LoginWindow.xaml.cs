using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using KyroBytes.Auth;
using KyroBytesLuaTools.Handlers;

namespace KyroBytesLuaTools.Views
{
    public partial class LoginWindow : Window
    {
        private readonly KeyAuthApp _keyAuth;

        private readonly CancellationTokenSource _lifetime = new();
        private bool _isRegisterMode;
        private bool _isBusy;
        private bool _isClosed;

        private readonly string? _initialStatus;

        public LoginWindow() : this(null) { }

        public LoginWindow(string? initialStatus)
        {
            var config = KeyAuthConfig.Load();
            _keyAuth = new KeyAuthApp(config.Name, config.OwnerId, string.Empty, config.Version);
            _initialStatus = initialStatus;
            InitializeComponent();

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

            Closed += (_, _) =>
            {
                _isClosed = true;
                _lifetime.Cancel();
                _lifetime.Dispose();
            };

            Loaded += async (_, _) =>
            {
                PlayEntranceAnimation();
                if (!string.IsNullOrWhiteSpace(_initialStatus))
                    ShowStatus(_initialStatus, isError: true);
                UsernameBox.Focus();
                await InitializeKeyAuthAsync();
            };
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        private async Task InitializeKeyAuthAsync()
        {
            var result = await _keyAuth.InitAsync(_lifetime.Token);
            if (_isClosed) return;

            if (!result.Success)
            {
                ShowStatus(result.Message, isError: true);
            }
        }

        private void PlayEntranceAnimation()
        {
            if (!MotionPreferences.Current.ShouldAnimate) return;

            var duration = TimeSpan.FromMilliseconds(340);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

            ContentHost.BeginAnimation(
                OpacityProperty,
                new DoubleAnimation(0, 1, duration) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
            ContentSlide.BeginAnimation(
                TranslateTransform.YProperty,
                new DoubleAnimation(14, 0, duration) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
        }

        private (Border? Underline, TextBlock? Label) GetFieldVisuals(object sender)
        {
            if (ReferenceEquals(sender, UsernameBox)) return (UsernameUnderline, UsernameLabel);
            if (ReferenceEquals(sender, PasswordBox)) return (PasswordUnderline, PasswordLabel);
            if (ReferenceEquals(sender, KeyBox)) return (KeyUnderline, KeyLabel);
            return (null, null);
        }

        private void Input_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            var (underline, label) = GetFieldVisuals(sender);
            if (underline == null || label == null) return;

            label.Foreground = (Brush)FindResource("AccentColor");
            AnimateUnderline(underline, expanded: true);
        }

        private void Input_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            var (underline, label) = GetFieldVisuals(sender);
            if (underline == null || label == null) return;

            label.Foreground = (Brush)FindResource("TextMuted");
            AnimateUnderline(underline, expanded: false);
        }

        private static void AnimateUnderline(Border underline, bool expanded)
        {
            if (underline.RenderTransform is not ScaleTransform scale) return;

            double targetScale = expanded ? 1.0 : 0.0;
            double targetOpacity = expanded ? 1.0 : 0.0;

            if (!MotionPreferences.Current.ShouldAnimate)
            {
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                underline.BeginAnimation(OpacityProperty, null);
                scale.ScaleX = targetScale;
                underline.Opacity = targetOpacity;
                return;
            }

            var duration = TimeSpan.FromMilliseconds(expanded ? 280 : 180);
            IEasingFunction ease = expanded
                ? new CubicEase { EasingMode = EasingMode.EaseOut }
                : new CubicEase { EasingMode = EasingMode.EaseIn };

            scale.BeginAnimation(
                ScaleTransform.ScaleXProperty,
                new DoubleAnimation(targetScale, duration) { EasingFunction = ease });
            underline.BeginAnimation(
                OpacityProperty,
                new DoubleAnimation(targetOpacity, TimeSpan.FromMilliseconds(expanded ? 200 : 160)) { EasingFunction = ease });
        }

        private void SignInTabButton_Click(object sender, RoutedEventArgs e) => SetMode(registerMode: false);

        private void RegisterTabButton_Click(object sender, RoutedEventArgs e) => SetMode(registerMode: true);

        private void SetMode(bool registerMode)
        {
            if (_isRegisterMode == registerMode || _isBusy) return;
            _isRegisterMode = registerMode;

            StatusText.Visibility = Visibility.Collapsed;
            KeySection.Visibility = registerMode ? Visibility.Visible : Visibility.Collapsed;
            SubtitleText.Text = registerMode
                ? "Create an account with your license key."
                : "Sign in with your KeyAuth account.";

            var accent = (Brush)FindResource("AccentColor");
            var muted = (Brush)FindResource("TextMuted");
            SignInTabButton.Foreground = registerMode ? muted : accent;
            RegisterTabButton.Foreground = registerMode ? accent : muted;

            AnimateUnderline(SignInTabUnderline, expanded: !registerMode);
            AnimateUnderline(RegisterTabUnderline, expanded: registerMode);

            string label = registerMode ? "Create account" : "Sign in";
            ActionFeedback.Default(SubmitButton, label, "/Resources/Icons/arrow-right-dark.svg");
            System.Windows.Automation.AutomationProperties.SetName(SubmitButton, label);
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
            }
        }

        private void ShowStatus(string message, bool isError = true)
        {
            StatusText.Text = message;
            StatusText.Foreground = (Brush)FindResource(isError ? "DangerColor" : "SuccessColor");
            StatusText.Visibility = Visibility.Visible;
        }

        private async void SubmitButton_Click(object sender, RoutedEventArgs e)
        {
            if (_isBusy) return;

            string username = UsernameBox.Text.Trim();
            string password = PasswordBox.Password;
            string licenseKey = KeyBox.Text.Trim();

            if (string.IsNullOrEmpty(username) || string.IsNullOrEmpty(password))
            {
                ShowStatus("Please enter your username and password.");
                return;
            }

            if (_isRegisterMode && string.IsNullOrEmpty(licenseKey))
            {
                ShowStatus("Please enter your license key.");
                return;
            }

            _isBusy = true;
            SubmitButton.IsEnabled = false;
            SignInTabButton.IsEnabled = false;
            RegisterTabButton.IsEnabled = false;
            StatusText.Visibility = Visibility.Collapsed;
            ActionFeedback.Busy(SubmitButton, _isRegisterMode ? "Creating account…" : "Signing in…");

            try
            {
                KeyAuthResponse result = _isRegisterMode
                    ? await _keyAuth.RegisterAsync(username, password, licenseKey, _lifetime.Token)
                    : await _keyAuth.LoginAsync(username, password, _lifetime.Token);

                if (_isClosed) return;

                if (result.Success)
                {
                    AuthSession.Activate(_keyAuth);
                    Window nextWindow = new StartupWindow();
                    Application.Current.MainWindow = nextWindow;
                    nextWindow.Show();
                    Close();
                }
                else
                {
                    ShowStatus(string.IsNullOrWhiteSpace(result.Message) ? "Authentication failed." : result.Message);
                    ResetSubmitButton();
                }
            }
            catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
            {
                // Window closed during request.
            }
            catch (Exception ex)
            {
                if (_isClosed) return;
                ShowStatus("Error: " + ex.Message);
                ResetSubmitButton();
            }
        }

        private void ResetSubmitButton()
        {
            _isBusy = false;
            SubmitButton.IsEnabled = true;
            SignInTabButton.IsEnabled = true;
            RegisterTabButton.IsEnabled = true;
            ActionFeedback.Default(
                SubmitButton,
                _isRegisterMode ? "Create account" : "Sign in",
                "/Resources/Icons/arrow-right-dark.svg");
        }
    }
}
