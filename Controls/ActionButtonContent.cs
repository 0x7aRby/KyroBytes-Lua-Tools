using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using KyroBytesLuaTools.Handlers;
using SharpVectors.Converters;

namespace KyroBytesLuaTools.Controls;

public enum ActionFeedbackKind { Default, Busy, Success, Error }
public enum ActionIconPlacement { Left, Right }

/// <summary>Animated content for the existing Material Design button templates.</summary>
public sealed class ActionButtonContent : Grid
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(nameof(Text), typeof(string), typeof(ActionButtonContent), new FrameworkPropertyMetadata(string.Empty, Changed));
    public static readonly DependencyProperty IconSourceProperty = DependencyProperty.Register(nameof(IconSource), typeof(string), typeof(ActionButtonContent), new FrameworkPropertyMetadata(string.Empty, Changed));
    public static readonly DependencyProperty ReservedTextProperty = DependencyProperty.Register(nameof(ReservedText), typeof(string), typeof(ActionButtonContent), new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.AffectsMeasure));
    public static readonly DependencyProperty IconOnlyProperty = DependencyProperty.Register(nameof(IconOnly), typeof(bool), typeof(ActionButtonContent), new FrameworkPropertyMetadata(false, Changed));
    public static readonly DependencyProperty IconSizeProperty = DependencyProperty.Register(nameof(IconSize), typeof(double), typeof(ActionButtonContent), new FrameworkPropertyMetadata(14d, Changed));
    public static readonly DependencyProperty IconPlacementProperty = DependencyProperty.Register(nameof(IconPlacement), typeof(ActionIconPlacement), typeof(ActionButtonContent), new FrameworkPropertyMetadata(ActionIconPlacement.Left, Changed));

    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public string IconSource { get => (string)GetValue(IconSourceProperty); set => SetValue(IconSourceProperty, value); }
    public string ReservedText { get => (string)GetValue(ReservedTextProperty); set => SetValue(ReservedTextProperty, value); }
    public bool IconOnly { get => (bool)GetValue(IconOnlyProperty); set => SetValue(IconOnlyProperty, value); }
    public double IconSize { get => (double)GetValue(IconSizeProperty); set => SetValue(IconSizeProperty, value); }
    public ActionIconPlacement IconPlacement { get => (ActionIconPlacement)GetValue(IconPlacementProperty); set => SetValue(IconPlacementProperty, value); }
    public string CurrentText { get; private set; } = string.Empty;
    public ActionFeedbackKind CurrentKind { get; private set; }

    private readonly Grid textSlot = new() { ClipToBounds = true };
    private readonly Grid iconSlot = new() { ClipToBounds = true };
    private readonly TextBlock[] labels = { MakeLabel(), MakeLabel() };
    private readonly SvgViewbox[] icons = { MakeIcon(), MakeIcon() };
    private int active;
    private bool settingBaseline;
    private bool observingMotion;
    private string currentIcon = string.Empty;
    private const double Travel = 24;

    public ActionButtonContent()
    {
        IsHitTestVisible = false;
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        foreach (var label in labels) textSlot.Children.Add(label);
        foreach (var icon in icons) iconSlot.Children.Add(icon);
        Children.Add(textSlot);
        Children.Add(iconSlot);
        ConfigureSlots();
        Settle();
        Loaded += (_, _) =>
        {
            if (!observingMotion)
            {
                MotionPreferences.Current.PropertyChanged += MotionChanged;
                observingMotion = true;
            }
            if (CurrentKind == ActionFeedbackKind.Default) Present(Text, IconSource, CurrentKind, false);
            UpdateSpinner();
        };
        Unloaded += (_, _) =>
        {
            MotionPreferences.Current.PropertyChanged -= MotionChanged;
            observingMotion = false;
            Settle();
            StopSpinner();
        };
        IsVisibleChanged += (_, _) => { Settle(); UpdateSpinner(); };
    }

    private static TextBlock MakeLabel() => new()
    {
        VerticalAlignment = VerticalAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis,
        RenderTransform = new TranslateTransform()
    };

    private static SvgViewbox MakeIcon()
    {
        var transforms = new TransformGroup();
        transforms.Children.Add(new RotateTransform());
        transforms.Children.Add(new TranslateTransform());
        return new SvgViewbox
        {
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = transforms
        };
    }

    private static TranslateTransform Translation(FrameworkElement element) =>
        element.RenderTransform is TranslateTransform translation ? translation :
        (TranslateTransform)((TransformGroup)element.RenderTransform).Children[1];

    private static void Changed(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        var content = (ActionButtonContent)sender;
        content.ConfigureSlots();
        if (!content.settingBaseline && content.CurrentKind == ActionFeedbackKind.Default)
            content.Present(content.Text, content.IconSource, ActionFeedbackKind.Default, content.IsLoaded);
        content.InvalidateMeasure();
    }

    private void ConfigureSlots()
    {
        SetColumn(textSlot, IconPlacement == ActionIconPlacement.Left ? 2 : 0);
        SetColumn(iconSlot, IconPlacement == ActionIconPlacement.Left ? 0 : 2);
        ColumnDefinitions[1].Width = new GridLength(IconOnly ? 0 : 8);
        textSlot.Visibility = IconOnly ? Visibility.Collapsed : Visibility.Visible;
        iconSlot.Width = Math.Max(IconSize, 16);
        foreach (var icon in icons) icon.Width = icon.Height = IconSize;
    }

    protected override Size MeasureOverride(Size constraint)
    {
        // Reserve the widest declared label before the first click, so even auto
        // sized buttons and neighbouring actions stay still during feedback.
        double MeasureText(string text)
        {
            var reference = new TextBlock
            {
                Text = text,
                FontFamily = TextElement.GetFontFamily(this),
                FontSize = TextElement.GetFontSize(this),
                FontWeight = TextElement.GetFontWeight(this),
                FontStyle = TextElement.GetFontStyle(this),
                FontStretch = TextElement.GetFontStretch(this)
            };
            reference.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return reference.DesiredSize.Width;
        }
        textSlot.Width = Math.Ceiling(Math.Max(MeasureText(Text), MeasureText(ReservedText)) + 2);
        Height = Math.Max(24, TextElement.GetFontSize(this) * 1.65);
        return base.MeasureOverride(constraint);
    }

    internal void SetBaseline(string text, string? icon)
    {
        settingBaseline = true;
        try
        {
            SetCurrentValue(TextProperty, text);
            if (icon != null) SetCurrentValue(IconSourceProperty, icon);
        }
        finally { settingBaseline = false; }
        Present(Text, IconSource, ActionFeedbackKind.Default, true);
    }

    internal void Show(string text, ActionFeedbackKind kind, bool animate = true)
    {
        bool dark = IconSource.EndsWith("-dark.svg", StringComparison.OrdinalIgnoreCase) ||
            TextElement.GetForeground(this) is SolidColorBrush brush && brush.Color.R < 70 && brush.Color.G < 90;
        string suffix = dark ? "-dark" : kind == ActionFeedbackKind.Success ? "-accent" : string.Empty;
        string icon = kind switch
        {
            ActionFeedbackKind.Busy => $"/Resources/Icons/loader-circle{suffix}.svg",
            ActionFeedbackKind.Success => $"/Resources/Icons/check{suffix}.svg",
            ActionFeedbackKind.Error => $"/Resources/Icons/circle-alert{suffix}.svg",
            _ => IconSource
        };
        Present(text, icon, kind, animate);
    }

    private void Present(string text, string icon, ActionFeedbackKind kind, bool animate)
    {
        text ??= string.Empty;
        icon ??= string.Empty;
        if (CurrentText == text && currentIcon == icon && CurrentKind == kind) return;
        StopSpinner();
        int outgoing = active;
        active = 1 - active;
        CurrentText = text;
        currentIcon = icon;
        CurrentKind = kind;
        labels[active].Text = text;
        icons[active].Source = string.IsNullOrEmpty(icon) ? null : new Uri(icon, UriKind.RelativeOrAbsolute);
        bool dark = icon.EndsWith("-dark.svg", StringComparison.OrdinalIgnoreCase);
        string? color = dark ? null : kind == ActionFeedbackKind.Success ? "AccentColor" : kind == ActionFeedbackKind.Error ? "WarningColor" : null;
        if (color != null && TryFindResource(color) is Brush foreground) labels[active].Foreground = foreground;
        else labels[active].ClearValue(TextBlock.ForegroundProperty);
        if (animate && IsLoaded && IsVisible && MotionPreferences.Current.ShouldAnimate)
        {
            Roll(labels[outgoing], labels[active], 0);
            Roll(icons[outgoing], icons[active], 30);
        }
        else Settle();
        UpdateSpinner();
    }

    private static void Roll(FrameworkElement outgoing, FrameworkElement incoming, int delay)
    {
        double opacity = outgoing.Opacity;
        double y = Translation(outgoing).Y;
        SetVisual(outgoing, 0, Travel);
        SetVisual(incoming, 1, 0);
        Animate(outgoing, OpacityProperty, opacity, 0, delay, 190);
        Animate(Translation(outgoing), TranslateTransform.YProperty, y, Travel, delay, 210);
        Animate(incoming, OpacityProperty, 0, 1, delay + 20, 210);
        Animate(Translation(incoming), TranslateTransform.YProperty, -Travel, 0, delay + 20, 210);
    }

    private static void Animate(IAnimatable target, DependencyProperty property, double from, double to, int delay, int duration)
    {
        var animation = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        if (delay > 0) animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay))));
        animation.KeyFrames.Add(new EasingDoubleKeyFrame(to, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay + duration)), new CubicEase { EasingMode = EasingMode.EaseOut }));
        target.BeginAnimation(property, animation, HandoffBehavior.SnapshotAndReplace);
    }

    private static void SetVisual(FrameworkElement element, double opacity, double y)
    {
        element.BeginAnimation(OpacityProperty, null);
        element.Opacity = opacity;
        var transform = Translation(element);
        transform.BeginAnimation(TranslateTransform.YProperty, null);
        transform.Y = y;
    }

    private void Settle()
    {
        for (int i = 0; i < 2; i++)
        {
            SetVisual(labels[i], i == active ? 1 : 0, i == active ? 0 : -Travel);
            SetVisual(icons[i], i == active ? 1 : 0, i == active ? 0 : -Travel);
        }
    }

    private void StopSpinner()
    {
        foreach (var icon in icons)
        {
            var rotation = (RotateTransform)((TransformGroup)icon.RenderTransform).Children[0];
            rotation.BeginAnimation(RotateTransform.AngleProperty, null);
            rotation.Angle = 0;
        }
    }

    private void UpdateSpinner()
    {
        StopSpinner();
        if (CurrentKind != ActionFeedbackKind.Busy || !IsLoaded || !IsVisible || !MotionPreferences.Current.ShouldAnimate) return;
        // Render transforms rotate the SVG without remeasuring the layout.
        var rotation = (RotateTransform)((TransformGroup)icons[active].RenderTransform).Children[0];
        rotation.BeginAnimation(RotateTransform.AngleProperty,
            new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(1100)) { RepeatBehavior = RepeatBehavior.Forever });
    }

    private void MotionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MotionPreferences.ShouldAnimate)) return;
        void Update() { Settle(); UpdateSpinner(); }
        if (Dispatcher.CheckAccess()) Update(); else Dispatcher.BeginInvoke(new Action(Update));
    }
}
