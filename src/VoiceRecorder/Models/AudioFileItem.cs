using System.Globalization;
using ReactiveUI;
using VoiceRecorder.Utils;

namespace VoiceRecorder.Models;

internal sealed class AudioFileItem : ReactiveObject
{
    private string _name;
    private string _relativePath;
    private DateTime _dateCreated;
    private long _size;
    private TimeSpan _duration;
    private string? _note;
    private bool _isEditing;
    private string _editName = string.Empty;
    private string? _renameError;

    public string Name
    {
        get => _name;
        set => this.RaiseAndSetIfChanged(ref _name, value);
    }

    public string RelativePath
    {
        get => _relativePath;
        set
        {
            this.RaiseAndSetIfChanged(ref _relativePath, value);
            this.RaisePropertyChanged(nameof(Device));
        }
    }

    public string FullPath { get; private set; }

    /// <summary>Device folder the recording lives in (empty for files directly in the recordings root).</summary>
    public string Device => RecordingFilter.DeviceOf(_relativePath);

    /// <summary>User note from the recording library, or <c>null</c>.</summary>
    public string? Note
    {
        get => _note;
        set
        {
            this.RaiseAndSetIfChanged(ref _note, string.IsNullOrWhiteSpace(value) ? null : value);
            this.RaisePropertyChanged(nameof(NotePreview));
            this.RaisePropertyChanged(nameof(HasNote));
        }
    }

    public bool HasNote => _note is not null;

    /// <summary>First line of the note, for the list.</summary>
    public string NotePreview
    {
        get
        {
            if (_note is null)
            {
                return string.Empty;
            }

            int lineEnd = _note.AsSpan().IndexOfAny('\r', '\n');
            return lineEnd < 0 ? _note : string.Concat(_note.AsSpan(0, lineEnd), " …");
        }
    }

    /// <summary>The row shows the inline rename box.</summary>
    public bool IsEditing
    {
        get => _isEditing;
        set => this.RaiseAndSetIfChanged(ref _isEditing, value);
    }

    /// <summary>Text of the inline rename box (name without extension).</summary>
    public string EditName
    {
        get => _editName;
        set => this.RaiseAndSetIfChanged(ref _editName, value);
    }

    /// <summary>Why the last rename attempt was rejected, or <c>null</c>.</summary>
    public string? RenameError
    {
        get => _renameError;
        set => this.RaiseAndSetIfChanged(ref _renameError, value);
    }

    /// <summary>Name without extension, the part the user can rename.</summary>
    public string BaseName => Path.GetFileNameWithoutExtension(_name);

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

    /// <summary>Points the item at its new location after a rename (size, dates and note stay).</summary>
    public void MoveTo(string newFullPath, string basePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(newFullPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(basePath);

        FullPath = newFullPath;
        this.RaisePropertyChanged(nameof(FullPath));
        Name = Path.GetFileName(newFullPath);
        this.RaisePropertyChanged(nameof(BaseName));
        RelativePath = Path.GetRelativePath(basePath, newFullPath);
    }
}
