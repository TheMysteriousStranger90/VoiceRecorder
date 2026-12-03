using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using ReactiveUI;
using VoiceRecorder.ViewModels;

namespace VoiceRecorder.Views;

/// <summary>
/// The notification-area icon and its menu, kept in sync with <see cref="TrayViewModel"/>. Built in code
/// because <see cref="TrayIcon"/> and <see cref="NativeMenuItem"/> are not controls and have no DataContext.
/// While recording, the icon gets a red dot (drawn at runtime, so no extra asset is needed).
/// </summary>
internal sealed class TrayIconHost : IDisposable
{
    private const int IconSize = 32;
    private static readonly Uri IconUri = new("avares://AzioVoiceRecorder/Assets/icon.ico");

    private readonly CompositeDisposable _subscriptions = [];
    private readonly TrayIcon _trayIcon;
    private readonly WindowIcon _idleIcon;
    private readonly WindowIcon _recordingIcon;
    private readonly WindowIcon _pausedIcon;

    public TrayIconHost(Application application, TrayViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(application);
        ArgumentNullException.ThrowIfNull(viewModel);

        using (var baseIcon = new Bitmap(AssetLoader.Open(IconUri)))
        {
            _idleIcon = new WindowIcon(AssetLoader.Open(IconUri));
            _recordingIcon = CreateBadgedIcon(baseIcon, Color.FromRgb(0xE5, 0x39, 0x35));
            _pausedIcon = CreateBadgedIcon(baseIcon, Color.FromRgb(0xFF, 0xB3, 0x00));
        }

        var showItem = new NativeMenuItem("Show window") { Command = viewModel.ShowWindowCommand };
        var startStopItem = new NativeMenuItem { Command = viewModel.StartStopCommand };
        var pauseItem = new NativeMenuItem { Command = viewModel.PauseResumeCommand };
        var exitItem = new NativeMenuItem("Exit") { Command = viewModel.ExitCommand };

        var menu = new NativeMenu();
        menu.Items.Add(showItem);
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(startStopItem);
        menu.Items.Add(pauseItem);
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(exitItem);

        _trayIcon = new TrayIcon
        {
            Icon = _idleIcon,
            ToolTipText = viewModel.ToolTipText,
            Menu = menu,
            Command = viewModel.ShowWindowCommand,
            IsVisible = true
        };

        viewModel.WhenAnyValue(vm => vm.StartStopHeader)
            .Subscribe(header => startStopItem.Header = header)
            .DisposeWith(_subscriptions);
        viewModel.WhenAnyValue(vm => vm.PauseResumeHeader)
            .Subscribe(header => pauseItem.Header = header)
            .DisposeWith(_subscriptions);
        viewModel.WhenAnyValue(vm => vm.ToolTipText)
            .Subscribe(text => _trayIcon.ToolTipText = text)
            .DisposeWith(_subscriptions);
        viewModel.WhenAnyValue(vm => vm.IsRecording, vm => vm.IsPaused)
            .Subscribe(state => _trayIcon.Icon = state switch
            {
                (true, true) => _pausedIcon,
                (true, false) => _recordingIcon,
                _ => _idleIcon
            })
            .DisposeWith(_subscriptions);

        TrayIcon.SetIcons(application, [_trayIcon]);
    }

    /// <summary>The app icon with a coloured dot in the lower right corner.</summary>
    private static WindowIcon CreateBadgedIcon(Bitmap baseIcon, Color badge)
    {
        using var target = new RenderTargetBitmap(new PixelSize(IconSize, IconSize));
        using (var context = target.CreateDrawingContext())
        {
            context.DrawImage(baseIcon, new Rect(0, 0, IconSize, IconSize));
            var center = new Point(IconSize * 0.72, IconSize * 0.72);
            context.DrawEllipse(Brushes.White, null, center, IconSize * 0.27, IconSize * 0.27);
            context.DrawEllipse(new SolidColorBrush(badge), null, center, IconSize * 0.21, IconSize * 0.21);
        }

        using var png = new MemoryStream();
        target.Save(png, new PngBitmapEncoderOptions());
        png.Position = 0;
        return new WindowIcon(png);
    }

    public void Dispose()
    {
        _subscriptions.Dispose();
        _trayIcon.IsVisible = false;
        _trayIcon.Dispose();
    }
}
