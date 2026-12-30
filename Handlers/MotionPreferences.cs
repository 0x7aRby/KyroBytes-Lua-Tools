using System;
using System.ComponentModel;
using System.Windows;

namespace KyroBytesLuaTools.Handlers;

/// <summary>One motion preference, shared by the shell and its workspaces.</summary>
public sealed class MotionPreferences : INotifyPropertyChanged
{
    public static MotionPreferences Current { get; } = new();
    private bool _enabled = true;
    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (_enabled == value) return;
            _enabled = value;
            Notify();
        }
    }
    public bool ShouldAnimate => Enabled && SystemParameters.ClientAreaAnimation;
    public event PropertyChangedEventHandler? PropertyChanged;

    private MotionPreferences() => SystemParameters.StaticPropertyChanged += (_, e) =>
    {
        if (e.PropertyName == nameof(SystemParameters.ClientAreaAnimation)) Notify();
    };

    private void Notify()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Enabled)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ShouldAnimate)));
    }
}
