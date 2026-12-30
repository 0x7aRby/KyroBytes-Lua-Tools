using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace KyroBytesLuaTools.Handlers;

/// <summary>Small transform-only feedback; never moves surrounding layout.</summary>
public static class InteractionMotion
{
    public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached(
        "Enabled", typeof(bool), typeof(InteractionMotion), new PropertyMetadata(false, Attach));
    private static readonly DependencyProperty StateProperty = DependencyProperty.RegisterAttached(
        "State", typeof(ButtonMotion), typeof(InteractionMotion));
    public static void SetEnabled(DependencyObject obj, bool value) => obj.SetValue(EnabledProperty, value);
    public static bool GetEnabled(DependencyObject obj) => (bool)obj.GetValue(EnabledProperty);

    private static void Attach(DependencyObject obj, DependencyPropertyChangedEventArgs e)
    {
        if (obj is not ButtonBase button) return;
        if (button.GetValue(StateProperty) is ButtonMotion old) old.Dispose();
        button.ClearValue(StateProperty);
        if ((bool)e.NewValue) button.SetValue(StateProperty, new ButtonMotion(button));
    }

    private sealed class ButtonMotion : IDisposable
    {
        private readonly ButtonBase _button;
        private readonly ScaleTransform _scale = new(1, 1);
        public ButtonMotion(ButtonBase button)
        {
            _button = button;
            var transforms = new TransformGroup();
            transforms.Children.Add(button.RenderTransform.CloneCurrentValue());
            transforms.Children.Add(_scale);
            button.RenderTransform = transforms;
            button.RenderTransformOrigin = new Point(.5, .5);
            button.MouseEnter += Update;
            button.MouseLeave += Update;
            button.PreviewMouseLeftButtonDown += Press;
            button.PreviewMouseLeftButtonUp += Release;
            button.LostMouseCapture += Update;
            button.IsEnabledChanged += EnabledChanged;
            button.Loaded += Loaded;
            button.Unloaded += Unloaded;
        }
        private void Loaded(object sender, RoutedEventArgs e)
        {
            MotionPreferences.Current.PropertyChanged -= PreferenceChanged;
            MotionPreferences.Current.PropertyChanged += PreferenceChanged;
        }
        private void Unloaded(object sender, RoutedEventArgs e)
        {
            MotionPreferences.Current.PropertyChanged -= PreferenceChanged;
            SetScale(1, false);
        }
        private void PreferenceChanged(object? sender, PropertyChangedEventArgs e) => SetScale(1, false);
        private void Update(object sender, MouseEventArgs e) => SetScale(_button.IsMouseOver && _button.IsEnabled ? 1.018 : 1);
        private void Press(object sender, MouseButtonEventArgs e) => SetScale(.975);
        private void Release(object sender, MouseButtonEventArgs e) => SetScale(_button.IsMouseOver ? 1.018 : 1);
        private void EnabledChanged(object sender, DependencyPropertyChangedEventArgs e) => SetScale(1);
        private void SetScale(double value, bool animate = true)
        {
            bool motion = animate && MotionPreferences.Current.ShouldAnimate && _button.IsVisible;
            foreach (var property in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
            {
                if (motion)
                    _scale.BeginAnimation(property, new DoubleAnimation(value, TimeSpan.FromMilliseconds(180))
                    { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } }, HandoffBehavior.SnapshotAndReplace);
                else
                {
                    _scale.BeginAnimation(property, null);
                    _scale.SetValue(property, 1d);
                }
            }
        }
        public void Dispose()
        {
            MotionPreferences.Current.PropertyChanged -= PreferenceChanged;
            _button.MouseEnter -= Update;
            _button.MouseLeave -= Update;
            _button.PreviewMouseLeftButtonDown -= Press;
            _button.PreviewMouseLeftButtonUp -= Release;
            _button.LostMouseCapture -= Update;
            _button.IsEnabledChanged -= EnabledChanged;
            _button.Loaded -= Loaded;
            _button.Unloaded -= Unloaded;
            SetScale(1, false);
        }
    }
}
