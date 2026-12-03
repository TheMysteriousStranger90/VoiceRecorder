using System.Collections.ObjectModel;
using System.Globalization;
using System.Reactive;
using System.Reactive.Linq;
using ReactiveUI;
using VoiceRecorder.Exceptions;
using VoiceRecorder.Interfaces;
using VoiceRecorder.Models;
using VoiceRecorder.Models.Enums;
using VoiceRecorder.Services;
using VoiceRecorder.Utils;

namespace VoiceRecorder.ViewModels;

/// <summary>
/// Export panel of the Files page: choose a format and bitrate for one recording, pick the target file,
/// convert with progress and cancellation. Owned by <see cref="FileExplorerViewModel"/>.
/// </summary>
internal sealed class ExportViewModel : ViewModelBase, IDisposable
{
    private readonly IAudioExportService _exportService;
    private readonly IFileDialogService _fileDialogs;
    private readonly Action<string> _reportStatus;
    private readonly Func<Task> _onExported;

    private CancellationTokenSource? _exportCts;
    private AudioFileItem? _source;
    private int _sourceChannels = 2;
    private bool _isOpen;
    private string _sourceDescription = string.Empty;
    private OutputFormat _format = OutputFormat.Wav;
    private int _bitrate;
    private bool _isCompressed;
    private bool _isExporting;
    private double _progress;

    public ExportViewModel(
        IAudioExportService exportService,
        IFileDialogService fileDialogs,
        Action<string> reportStatus,
        Func<Task> onExported)
    {
        _exportService = exportService;
        _fileDialogs = fileDialogs;
        _reportStatus = reportStatus;
        _onExported = onExported;

        var notExporting = this.WhenAnyValue(x => x.IsExporting).Select(exporting => !exporting);
        ExportCommand = ReactiveCommand.CreateFromTask(ExportAsync, notExporting);
        CancelCommand = ReactiveCommand.Create(CancelExport, this.WhenAnyValue(x => x.IsExporting));
        CloseCommand = ReactiveCommand.Create(() => { IsOpen = false; }, notExporting);

        // Converting is mostly about getting a smaller file: start with the first available compressed format.
        _format = AvailableFormats.FirstOrDefault(AudioFormatRules.IsCompressed, OutputFormat.Wav);

        this.WhenAnyValue(x => x.Format).Subscribe(_ => ApplyFormatRules());
    }

    /// <summary>WAV plus the compressed formats whose encoder exists on this machine.</summary>
    public ObservableCollection<OutputFormat> AvailableFormats { get; } =
        [.. new[] { OutputFormat.Wav, OutputFormat.Mp3, OutputFormat.Aac }.Where(AudioEncoders.IsEncoderAvailable)];

    public ObservableCollection<int> AvailableBitrates { get; } = [];

    public ReactiveCommand<Unit, Unit> ExportCommand { get; }
    public ReactiveCommand<Unit, Unit> CancelCommand { get; }
    public ReactiveCommand<Unit, Unit> CloseCommand { get; }

    public bool IsOpen
    {
        get => _isOpen;
        private set => this.RaiseAndSetIfChanged(ref _isOpen, value);
    }

    /// <summary>"Recording_….wav — 48000 Hz, stereo, 01:23".</summary>
    public string SourceDescription
    {
        get => _sourceDescription;
        private set => this.RaiseAndSetIfChanged(ref _sourceDescription, value);
    }

    public OutputFormat Format
    {
        get => _format;
        set => this.RaiseAndSetIfChanged(ref _format, value);
    }

    /// <summary>Bitrate in kbps for MP3/AAC; the choices depend on the source's channel count.</summary>
    public int Bitrate
    {
        get => _bitrate;
        set
        {
            if (AudioFormatRules.IsBitrateSupported(Format, value, ExportChannels))
            {
                this.RaiseAndSetIfChanged(ref _bitrate, value);
            }
        }
    }

    public bool IsCompressed
    {
        get => _isCompressed;
        private set => this.RaiseAndSetIfChanged(ref _isCompressed, value);
    }

    public bool IsExporting
    {
        get => _isExporting;
        private set => this.RaiseAndSetIfChanged(ref _isExporting, value);
    }

    /// <summary>Progress of the running export, 0…100.</summary>
    public double Progress
    {
        get => _progress;
        private set => this.RaiseAndSetIfChanged(ref _progress, value);
    }

    private int ExportChannels => Math.Min(2, Math.Max(1, _sourceChannels));

    /// <summary>Opens the panel for <paramref name="file"/> and reads its format.</summary>
    public async Task OpenAsync(AudioFileItem file)
    {
        ArgumentNullException.ThrowIfNull(file);

        if (IsExporting)
        {
            return;
        }

        try
        {
            var info = await _exportService.GetSourceInfoAsync(file.FullPath).ConfigureAwait(true);
            _source = file;
            _sourceChannels = info.Channels;
            SourceDescription = string.Create(CultureInfo.InvariantCulture,
                $"{file.Name} — {info.SampleRate} Hz, {(info.Channels == 1 ? "mono" : "stereo")}, {file.FormattedDuration}");

            Progress = 0;
            ApplyFormatRules();
            IsOpen = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException
                                       or ArgumentException or InvalidOperationException)
        {
            _reportStatus($"Cannot read '{file.Name}': {ex.Message}");
        }
    }

    private void ApplyFormatRules()
    {
        IsCompressed = AudioFormatRules.IsCompressed(Format);

        var bitrates = AudioFormatRules.BitratesKbps(Format, ExportChannels);
        AvailableBitrates.Clear();
        foreach (int bitrate in bitrates)
        {
            AvailableBitrates.Add(bitrate);
        }

        if (bitrates.Count > 0)
        {
            int preferred = Format == OutputFormat.Aac ? AudioFormatRules.DefaultAacBitrateKbps : AudioFormatRules.DefaultMp3BitrateKbps;
            _bitrate = AudioFormatRules.Nearest(bitrates, _bitrate > 0 ? _bitrate : preferred);
        }
        else
        {
            _bitrate = 0;
        }

        this.RaisePropertyChanged(nameof(Bitrate));
    }

    private async Task ExportAsync()
    {
        if (_source is not { } source)
        {
            return;
        }

        string extension = AudioFilePathHelper.GetExtensionForFormat(Format);
        string? target = await _fileDialogs.PickSaveFileAsync(
            Path.GetFileNameWithoutExtension(source.Name) + extension,
            Path.GetDirectoryName(source.FullPath),
            Format).ConfigureAwait(true);

        if (target is null)
        {
            return;
        }

        if (string.Equals(Path.GetFullPath(target), Path.GetFullPath(source.FullPath), StringComparison.OrdinalIgnoreCase))
        {
            _reportStatus("Choose a different file name: the export cannot overwrite its own source.");
            return;
        }

        _exportCts = new CancellationTokenSource();
        IsExporting = true;
        Progress = 0;
        _reportStatus($"Exporting '{source.Name}'...");

        try
        {
            var progress = new Progress<double>(value => Progress = value * 100);
            var result = await _exportService.ExportAsync(
                new ExportRequest(source.FullPath, target, Format, Bitrate), progress, _exportCts.Token).ConfigureAwait(true);

            string details = result.BitrateKbps > 0
                ? string.Create(CultureInfo.InvariantCulture, $"{Format}, {result.BitrateKbps} kbps")
                : string.Create(CultureInfo.InvariantCulture, $"{Format}, {result.SampleRate} Hz");
            _reportStatus($"Exported '{Path.GetFileName(target)}' ({details}).");
            IsOpen = false;

            await _onExported().ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            _reportStatus("Export cancelled.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException
                                       or AudioRecorderException or ArgumentException or InvalidOperationException)
        {
            _reportStatus($"Export failed: {ex.Message}");
        }
        finally
        {
            IsExporting = false;
            _exportCts?.Dispose();
            _exportCts = null;
        }
    }

    private void CancelExport()
    {
        _exportCts?.Cancel();
    }

    public void Dispose()
    {
        // A running export observes the cancellation and deletes its partial file;
        // its finally block disposes the source, so only signal it here.
        _exportCts?.Cancel();
        _exportCts?.Dispose();
        _exportCts = null;
        ExportCommand.Dispose();
        CancelCommand.Dispose();
        CloseCommand.Dispose();
    }
}
