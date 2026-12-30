using System;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Threading;
using KyroBytesLuaTools.Controls;

namespace KyroBytesLuaTools.Handlers;

/// <summary>Shared result feedback; never changes a button's enabled state or action.</summary>
public static class ActionFeedback
{
    private static readonly ConditionalWeakTable<Button, FeedbackState> states = new();
    public static void Busy(Button button, string text) => State(button).Show(text, ActionFeedbackKind.Busy);
    public static void Success(Button button, string text) => State(button).Show(text, ActionFeedbackKind.Success);
    public static void Error(Button button, string text) => State(button).Show(text, ActionFeedbackKind.Error);
    public static void Reset(Button button) => State(button).Reset();
    public static void Default(Button button, string text, string? iconSource = null) => State(button).SetDefault(text, iconSource);

    private static FeedbackState State(Button button) => states.GetValue(button, b => new FeedbackState(b));

    private sealed class FeedbackState
    {
        private readonly Button button;
        private readonly ActionButtonContent content;
        private DispatcherTimer? timer;
        private bool busy;
        private readonly string initialStatus;

        public FeedbackState(Button button)
        {
            this.button = button;
            content = button.Content as ActionButtonContent ?? throw new InvalidOperationException("Action feedback requires ActionButtonContent.");
            initialStatus = AutomationProperties.GetItemStatus(button);
            AutomationProperties.SetLiveSetting(button, AutomationLiveSetting.Polite);
            button.Unloaded += (_, _) => { if (!busy) Reset(false); else CancelReset(); };
            button.IsVisibleChanged += (_, _) => { if (!button.IsVisible && !busy) Reset(false); };
        }

        public void Show(string text, ActionFeedbackKind kind)
        {
            CancelReset();
            busy = kind == ActionFeedbackKind.Busy;
            if (!busy && (!button.IsLoaded || !button.IsVisible)) { Reset(false); return; }
            content.Show(text, kind);
            Announce(text);
            if (busy) return;
            timer = new DispatcherTimer(DispatcherPriority.Normal, button.Dispatcher) { Interval = TimeSpan.FromSeconds(2.2) };
            timer.Tick += ResetTick;
            timer.Start();
        }

        public void SetDefault(string text, string? icon)
        {
            CancelReset();
            busy = false;
            content.SetBaseline(text, icon);
            Announce(initialStatus);
        }

        public void Reset(bool animate = true)
        {
            CancelReset();
            busy = false;
            content.Show(content.Text, ActionFeedbackKind.Default, animate);
            Announce(initialStatus);
        }

        private void ResetTick(object? sender, EventArgs e)
        {
            if (!ReferenceEquals(sender, timer)) return;
            Reset();
        }

        private void CancelReset()
        {
            if (timer == null) return;
            timer.Stop();
            timer.Tick -= ResetTick;
            timer = null;
        }

        private void Announce(string text)
        {
            AutomationProperties.SetItemStatus(button, text);
            if (button.IsLoaded && button.IsVisible && AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
                UIElementAutomationPeer.CreatePeerForElement(button)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
    }
}
