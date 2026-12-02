using System.ComponentModel;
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
    private readonly IThemeService? _themeService;
    private readonly ILogger? _logger;
    private bool _isClosing;

    /// <summary>Used by the XAML runtime loader and the designer.</summary>
    public MainWindow()
    {
        InitializeComponent();
    }

    internal MainWindow(MainWindowViewModel viewModel, IThemeService themeService, ILogger<MainWindow> logger)
        : this()
    {
        _themeService = themeService;
        _logger = logger;
        DataContext = viewModel;

        Opened += OnWindowOpened;
        Closing += OnWindowClosing;
        _themeService.ThemeChanged += OnThemeChanged;
        ApplyTheme(_themeService.CurrentTheme);
    }

    // View lifecycle → view model: the microphone is armed once the window is on screen.
    private void OnWindowOpened(object? sender, EventArgs e)
    {
        Opened -= OnWindowOpened;

        if (DataContext is MainWindowViewModel viewModel)
        {
            viewModel.InitializeCommand.Execute(null);
        }
    }

    private void OnThemeChanged(object? sender, ThemeChangedEventArgs e)
    {
        ApplyTheme(e.Theme);
    }

    private void ApplyTheme(ThemeVariant theme)
    {
        var styles = this.Styles;
        styles.Clear();

        styles.Add(new StyleInclude(new Uri("resm:Styles?assembly=AzioVoiceRecorder"))
        {
            Source = new Uri("avares://AzioVoiceRecorder/Styles/MainTheme.axaml")
        });

        if (theme == ThemeVariant.Second)
        {
            styles.Add(new StyleInclude(new Uri("resm:Styles?assembly=AzioVoiceRecorder"))
            {
                Source = new Uri("avares://AzioVoiceRecorder/Styles/SecondTheme.axaml")
            });
        }
    }

    // Event handler: async void is the only option here. The first Closing is cancelled so the
    // view model can stop recording/playback, then the window closes itself.
    private async void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (_isClosing || DataContext is not MainWindowViewModel viewModel)
        {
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
