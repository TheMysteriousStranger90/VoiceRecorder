using System.Reactive.Disposables;
using System.Windows.Input;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using VoiceRecorder.Interfaces;
using VoiceRecorder.Logging;
using VoiceRecorder.Models.Events;

namespace VoiceRecorder.ViewModels;

internal sealed class MainWindowViewModel : ViewModelBase, IDisposable
{
    private readonly IThemeService _themeService;
    private readonly ISettingsService _settingsService;
    private readonly IPageFactory _pageFactory;
    private readonly RecordingViewModel _recordingViewModel;
    private readonly TrayViewModel _trayViewModel;
    private readonly ILogger<MainWindowViewModel> _logger;
    private readonly SerialDisposable _statusSubscription = new();

    private string _statusMessage = string.Empty;
    private ViewModelBase _currentView;
    private PageLease? _currentPage;
    private bool _disposed;

    public string StatusMessage
    {
        get => _statusMessage;
        set => this.RaiseAndSetIfChanged(ref _statusMessage, value);
    }

    public ViewModelBase CurrentView
    {
        get => _currentView;
        private set => this.RaiseAndSetIfChanged(ref _currentView, value);
    }

    public ICommand ShowRecordingViewCommand { get; }
    public ICommand ShowFileExplorerCommand { get; }
    public ICommand ShowSettingsCommand { get; }

    /// <summary>Registers the global hotkeys, loads devices and arms the microphone; executed by the window once it is shown.</summary>
    public ICommand InitializeCommand { get; }

    public MainWindowViewModel(
        IThemeService themeService,
        ISettingsService settingsService,
        IPageFactory pageFactory,
        RecordingViewModel recordingViewModel,
        TrayViewModel trayViewModel,
        ILogger<MainWindowViewModel> logger)
    {
        _themeService = themeService;
        _settingsService = settingsService;
        _pageFactory = pageFactory;
        _recordingViewModel = recordingViewModel;
        _trayViewModel = trayViewModel;
        _logger = logger;

        _themeService.SetTheme(_settingsService.LoadSettings().Theme);

        ShowRecordingViewCommand = ReactiveCommand.Create(ShowRecordingView);
        ShowFileExplorerCommand = ReactiveCommand.Create(ShowPage<FileExplorerViewModel>);
        ShowSettingsCommand = ReactiveCommand.Create(ShowPage<SettingsViewModel>);
        InitializeCommand = ReactiveCommand.CreateFromTask(InitializeAsync);

        _currentView = _recordingViewModel;
        UpdateStatusSubscription(_currentView);
    }


    /// <summary>Whether the close button hides the window to the notification area (setting, default on).</summary>
    public bool MinimizeToTrayOnClose => _trayViewModel.MinimizeToTrayOnClose;

    private Task InitializeAsync()
    {
        _trayViewModel.ApplyHotkeys();
        return _recordingViewModel.InitializeAsync();
    }

    /// <summary>The recording page is a singleton, so an active recording survives navigation.</summary>
    private void ShowRecordingView()
    {
        Navigate(_recordingViewModel, page: null);
    }

    private void ShowPage<TViewModel>() where TViewModel : ViewModelBase
    {
        PageLease page;
        try
        {
            page = _pageFactory.Create<TViewModel>();
        }
        catch (Exception ex)
        {
            _logger.PageCreationFailed(typeof(TViewModel).Name, ex);
            StatusMessage = "Failed to open the page. See the log for details.";
            return;
        }

        Navigate(page.ViewModel, page);
    }

    private void Navigate(ViewModelBase viewModel, PageLease? page)
    {
        if (ReferenceEquals(viewModel, CurrentView))
        {
            return;
        }

        var previousPage = _currentPage;
        _currentPage = page;

        CurrentView = viewModel;
        UpdateStatusSubscription(viewModel);

        if (viewModel is IActivatablePage activatable)
        {
            activatable.OnActivated();
        }

        // Dispose after the new view is in place: this releases the old page's
        // view model and its scoped services (e.g. stops file playback).
        previousPage?.Dispose();

        _logger.Navigated(viewModel.GetType().Name);
    }

    private void UpdateStatusSubscription(ViewModelBase viewModel)
    {
        switch (viewModel)
        {
            case RecordingViewModel recordingVm:
                _statusSubscription.Disposable = recordingVm
                    .WhenAnyValue(x => x.StatusMessage)
                    .Subscribe(msg => StatusMessage = msg);
                break;

            case FileExplorerViewModel fileExplorerVm:
                fileExplorerVm.StatusChanged += OnStatusChanged;
                _statusSubscription.Disposable = Disposable.Create(() => fileExplorerVm.StatusChanged -= OnStatusChanged);
                break;

            case SettingsViewModel settingsVm:
                settingsVm.StatusChanged += OnStatusChanged;
                _statusSubscription.Disposable = Disposable.Create(() => settingsVm.StatusChanged -= OnStatusChanged);
                break;

            default:
                _statusSubscription.Disposable = Disposable.Empty;
                StatusMessage = "Ready";
                break;
        }
    }

    private void OnStatusChanged(object? sender, StatusChangedEventArgs e)
    {
        StatusMessage = e.Message;
    }

    /// <summary>Stops an active recording (so the file is finalized) and releases the current page.</summary>
    public async Task OnWindowClosingAsync()
    {
        await _recordingViewModel.StopRecordingIfActiveAsync().ConfigureAwait(true);

        _currentPage?.Dispose();
        _currentPage = null;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _statusSubscription.Dispose();
        _currentPage?.Dispose();
        _currentPage = null;
        _disposed = true;
    }
}
