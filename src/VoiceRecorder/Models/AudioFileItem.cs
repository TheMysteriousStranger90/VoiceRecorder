using System.Globalization;
using ReactiveUI;

namespace VoiceRecorder.Models;

internal sealed class AudioFileItem : ReactiveObject
{
    private string _name;
    private string _relativePath;
    private DateTime _dateCreated;
    private long _size;
    private TimeSpan _duration;

    public string Name
    {
        get => _name;
        set => this.RaiseAndSetIfChanged(ref _name, value);
    }

    public string RelativePath
    {
        get => _relativePath;
        set => this.RaiseAndSetIfChanged(ref _relativePath, value);
    }

    public string FullPath { get; }

    public DateTime DateCreated
    {
        get => _dateCreated;
        set => this.RaiseAndSetIfChanged(ref _dateCreated, value);
    }

    public long Size
    {
        get => _size;
        set => this.RaiseAndSetIfChanged(ref _size, value);
    }

    public string FormattedSize
    {
        get
        {
            const double bytesInMb = 1024.0 * 1024.0;
            double sizeInMb = _size / bytesInMb;

            if (sizeInMb < 0.1)
            {
                return $"{(_size / 1024.0).ToString("F2", CultureInfo.InvariantCulture)} KB";
            }

            return $"{sizeInMb.ToString("F2", CultureInfo.InvariantCulture)} MB";
        }
    }

    public TimeSpan Duration
    {
        get => _duration;
        set => this.RaiseAndSetIfChanged(ref _duration, value);
    }

    public string FormattedDuration
    {
        get
        {
            if (_duration.TotalHours >= 1)
            {
                return _duration.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture);
            }
            return _duration.ToString(@"mm\:ss", CultureInfo.InvariantCulture);
        }
    }

    /// <param name="fullPath">Absolute path of an existing audio file.</param>
    /// <param name="basePath">Recordings root, used to build <see cref="RelativePath"/>.</param>
    /// <param name="duration">Duration read from the file, or <see cref="TimeSpan.Zero"/> when unknown.</param>
    public AudioFileItem(string fullPath, string basePath, TimeSpan duration)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(basePath);

        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException("Audio file not found", fullPath);
        }

        FullPath = fullPath;
        _name = Path.GetFileName(fullPath);

        _relativePath = Path.GetRelativePath(basePath, fullPath);

        var fileInfo = new FileInfo(fullPath);
        _dateCreated = fileInfo.CreationTime;
        _size = fileInfo.Length;
        _duration = duration;
    }
}
