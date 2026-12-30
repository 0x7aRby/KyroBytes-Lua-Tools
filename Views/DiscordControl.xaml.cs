using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using KyroBytesLuaTools.Handlers;

namespace KyroBytesLuaTools.Views
{
    public partial class DiscordControl : UserControl
    {
        private readonly Handlers.DiscordHandler discordHandler;
        private bool motionSubscribed;

        public DiscordControl()
        {
            InitializeComponent();
            discordHandler = new Handlers.DiscordHandler();
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            if (!motionSubscribed)
            {
                MotionPreferences.Current.PropertyChanged += MotionPreferences_Changed;
                motionSubscribed = true;
            }
            RevealPage();
        }

        private void Page_Unloaded(object sender, RoutedEventArgs e)
        {
            if (motionSubscribed)
            {
                MotionPreferences.Current.PropertyChanged -= MotionPreferences_Changed;
                motionSubscribed = false;
            }
            ResetPageMotion();
        }

        private void MotionPreferences_Changed(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(MotionPreferences.ShouldAnimate) || MotionPreferences.Current.ShouldAnimate) return;
            if (Dispatcher.CheckAccess()) ResetPageMotion();
            else Dispatcher.BeginInvoke(new Action(ResetPageMotion));
        }

        private void Page_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (IsLoaded && IsVisible)
            {
                RevealPage();
            }
            else if (IsLoaded)
            {
                ResetPageMotion();
            }
        }

        private void RevealPage()
        {
            Reveal(PageHeading, 0);
            Reveal(CommunityHero, 55);
            Reveal(SupportHint, 110);
        }

        private void ResetPageMotion()
        {
            foreach (var element in new FrameworkElement[] { PageHeading, CommunityHero, SupportHint })
            {
                element.BeginAnimation(OpacityProperty, null);
                element.Opacity = 1;
                if (element.RenderTransform is TranslateTransform transform)
                {
                    transform.BeginAnimation(TranslateTransform.YProperty, null);
                    transform.Y = 0;
                }
            }
        }

        private void Reveal(FrameworkElement element, int delay, double distance = 10)
        {
            element.Opacity = 1;
            var transform = new TranslateTransform();
            element.RenderTransform = transform;
            if (!MotionPreferences.Current.ShouldAnimate || !IsVisible)
            {
                element.BeginAnimation(OpacityProperty, null);
                return;
            }

            var start = KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay));
            var end = KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay + 420));
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var fade = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
            fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, start));
            fade.KeyFrames.Add(new EasingDoubleKeyFrame(1, end, ease));
            var slide = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
            slide.KeyFrames.Add(new DiscreteDoubleKeyFrame(distance, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            slide.KeyFrames.Add(new DiscreteDoubleKeyFrame(distance, start));
            slide.KeyFrames.Add(new EasingDoubleKeyFrame(0, end, ease));
            element.BeginAnimation(OpacityProperty, fade, HandoffBehavior.SnapshotAndReplace);
            transform.BeginAnimation(TranslateTransform.YProperty, slide, HandoffBehavior.SnapshotAndReplace);
        }

        private void JoinDiscordButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                discordHandler.OpenDiscordServer();
            }
            catch (Exception ex)
            {
                ActionFeedback.Error(JoinDiscordButton, "Failed");
                WindowsNotifications.Error("Could not open Discord", ex.Message);
                return;
            }

            ActionFeedback.Success(JoinDiscordButton, "Opened");
        }

        private void CopyInviteButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Clipboard.SetText(discordHandler.GetDiscordInviteUrl());
            }
            catch (Exception ex)
            {
                ActionFeedback.Error(CopyInviteButton, "Failed");
                WindowsNotifications.Error("Could not copy the invite", ex.Message);
                return;
            }

            ActionFeedback.Success(CopyInviteButton, "Copied");
            WindowsNotifications.Information("Discord invite copied", "The invite link is ready to paste.");
        }

    }
}
