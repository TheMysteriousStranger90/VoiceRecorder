using System.Diagnostics.CodeAnalysis;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Markup.Xaml.Styling;
using Microsoft.Extensions.Logging;
using VoiceRecorder.Interfaces;
using VoiceRecorder.Logging;
using VoiceRecorder.Models.Enums;
using VoiceRecorder.Models.Events;
using VoiceRecorder.ViewModels;

namespace VoiceRecorder.Views;

[SuppressMessage("Design", "CA1515:Consider making public types internal",
    Justification = "Window class used across assemblies")]
public partial class MainWindow : Window
{
    private static readonly Uri AssetsBaseUri = new("avares://AzioVoiceRecorder/");

    private readonly IThemeService? _themeService;
    private StyleInclude? _secondThemeStyles;

    private StyleInclude SecondThemeStyles => _secondThemeStyles ??= new StyleInclude(AssetsBaseUri)
    {
        Source = new Uri("avares://AzioVoiceRecorder/Styles/SecondTheme.axaml")
    };
    private readonly ILogger? _logger;
    private readonly IGlobalHotkeyService? _hotkeys;
    private bool _isClosing;

    /// <summary>Used by the XAML runtime loader and the designer.</summary>
    public MainWindow()
    {
        InitializeComponent();
    }

    internal MainWindow(
        MainWindowViewModel viewModel,
        IThemeService themeService,
        IGlobalHotkeyService hotkeys,
        ILogger<MainWindow> logger)
        : this()
    {
        _themeService = themeService;
        _hotkeys = hotkeys;
        _logger = logger;
        DataContext = viewModel;

        Opened += OnWindowOpened;
        Closing += OnWindowClosing;
        _themeService.ThemeChanged += OnThemeChanged;
        ApplyTheme(_themeService.CurrentTheme);
    }

    // View lifecycle → view model: the microphone is armed once the window is on screen. The window
    // handle exists from here on, so this is also where global hotkeys get their target window.
    private void OnWindowOpened(object? sender, EventArgs e)
    {
        Opened -= OnWindowOpened;
        _hotkeys?.Attach(this);

        if (DataContext is MainWindowViewModel viewModel)
        {
            viewModel.InitializeCommand.Execute(null);
        }
    }

    private void OnThemeChanged(object? sender, ThemeChangedEventArgs e)
    {
        ApplyTheme(e.Theme);
    }

    /// <summary>
    /// MainTheme is always loaded (from MainWindow.axaml); the second theme is an override layer
    /// that is added on top or removed, instead of clearing and reloading every style.
    /// </summary>
    private void ApplyTheme(ThemeVariant theme)
    {
        bool isApplied = Styles.Contains(SecondThemeStyles);

        if (theme == ThemeVariant.Second && !isApplied)
        {
            Styles.Add(SecondThemeStyles);
        }
        else if (theme != ThemeVariant.Second && isApplied)
        {
            Styles.Remove(SecondThemeStyles);
        }
    }

    // Event handler: async void is the only option here. The close button hides the window to the
    // notification area when the setting asks for it (a recording keeps running). Otherwise the first
    // Closing is cancelled so the view model can stop recording/playback, then the window closes itself.
    private async void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_isClosing || DataContext is not MainWindowViewModel viewModel)
        {
            return;
        }

        if (e.CloseReason == WindowCloseReason.WindowClosing && !e.IsProgrammatic && viewModel.MinimizeToTrayOnClose)
        {
            e.Cancel = true;
            Hide();
            _logger?.WindowHiddenToTray();
            return;
        }

        e.Cancel = true;
        _isClosing = true;

        try
        {
            if (_themeService != null)
            {
                _themeService.ThemeChanged -= OnThemeChanged;
            }

            await viewModel.OnWindowClosingAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _logger?.WindowClosingFailed(ex);
        }
        finally
        {
            Closing -= OnWindowClosing;
            Close();
        }
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }
}
