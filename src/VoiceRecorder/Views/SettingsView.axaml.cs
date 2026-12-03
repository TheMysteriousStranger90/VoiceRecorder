using System.Diagnostics.CodeAnalysis;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using VoiceRecorder.Models;
using VoiceRecorder.Models.Enums;
using VoiceRecorder.ViewModels;

namespace VoiceRecorder.Views;

[SuppressMessage("Design", "CA1515:Consider making public types internal",
    Justification = "Window class used across assemblies")]
public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();

        // Tunnel: see the keys before the (read-only) text boxes use them for caret movement.
        AddHandler(KeyDownEvent, OnHotkeyBoxKeyDown, RoutingStrategies.Tunnel);
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private void OnHotkeyBoxGotFocus(object? sender, FocusChangedEventArgs e) =>
        (DataContext as SettingsViewModel)?.BeginHotkeyCapture();

    private void OnHotkeyBoxLostFocus(object? sender, FocusChangedEventArgs e) =>
        (DataContext as SettingsViewModel)?.EndHotkeyCapture();

    /// <summary>Key capture: turns the pressed combination into a hotkey for the focused box.</summary>
    private void OnHotkeyBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not SettingsViewModel viewModel || e.Source is not TextBox { Name: { } boxName })
        {
            return;
        }

        HotkeyAction? action = boxName switch
        {
            "StartStopHotkeyBox" => HotkeyAction.StartStopRecording,
            "PauseHotkeyBox" => HotkeyAction.PauseResumeRecording,
            _ => null
        };

        if (action is null || e.Key == Key.Tab)
        {
            return; // Not a hotkey box, or focus navigation.
        }

        e.Handled = true;

        if (e.KeyModifiers == KeyModifiers.None && e.Key is Key.Back or Key.Delete)
        {
            viewModel.SetHotkey(action.Value, null);
            return;
        }

        var modifiers = HotkeyModifiers.None;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            modifiers |= HotkeyModifiers.Control;
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Alt))
        {
            modifiers |= HotkeyModifiers.Alt;
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            modifiers |= HotkeyModifiers.Shift;
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Meta))
        {
            modifiers |= HotkeyModifiers.Win;
        }

        // Modifier keys alone (or keys that cannot be a hotkey) keep waiting for the full combination.
        if (HotkeyGesture.TryCreate(modifiers, e.Key.ToString()) is { } gesture)
        {
            viewModel.SetHotkey(action.Value, gesture);
        }
    }
}
