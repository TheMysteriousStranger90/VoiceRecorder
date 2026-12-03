using VoiceRecorder.Models;

namespace VoiceRecorder.Interfaces;

/// <summary>Converts existing recordings to WAV, MP3 or AAC.</summary>
internal interface IAudioExportService
{
    /// <summary>Reads the format of a recording from its header (runs on the thread pool).</summary>
    Task<AudioSourceInfo> GetSourceInfoAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>
    /// Converts the recording on the thread pool. <paramref name="progress"/> receives 0…1.
    /// On cancellation or failure the partially written target file is deleted.
    /// </summary>
    Task<ExportResult> ExportAsync(ExportRequest request, IProgress<double>? progress, CancellationToken cancellationToken = default);
}
