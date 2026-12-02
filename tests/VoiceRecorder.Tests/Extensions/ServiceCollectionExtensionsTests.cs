using Microsoft.Extensions.DependencyInjection;
using VoiceRecorder.Extensions;
using VoiceRecorder.Interfaces;
using VoiceRecorder.Models;

namespace VoiceRecorder.Tests.Extensions;

public sealed class ServiceCollectionExtensionsTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("VoiceRecorderTests_");
    private readonly ServiceProvider _services;

    public ServiceCollectionExtensionsTests()
    {
        var paths = new AppPaths(
            RecordingsDirectory: Path.Combine(_root.FullName, "Recordings"),
            SettingsDirectory: Path.Combine(_root.FullName, "AppData"));

        _services = new ServiceCollection()
            .AddVoiceRecorder(paths)
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    [Fact]
    public void AddVoiceRecorder_WithScopeValidation_BuildsAndResolvesSingletons()
    {
        // Act
        var recorder = _services.GetService<IAudioRecorder>();
        var settings = _services.GetService<ISettingsService>();

        // Assert
        Assert.NotNull(recorder);
        Assert.NotNull(settings);
    }

    [Fact]
    public void AddVoiceRecorder_RecorderResolvedFromTwoPageScopes_IsSameInstance()
    {
        // Arrange
        using var firstPage = _services.CreateScope();
        using var secondPage = _services.CreateScope();

        // Act
        var first = firstPage.ServiceProvider.GetRequiredService<IAudioRecorder>();
        var second = secondPage.ServiceProvider.GetRequiredService<IAudioRecorder>();

        // Assert: one recorder for the whole app, so a recording survives page navigation
        Assert.Same(first, second);
    }

    [Fact]
    public void AddVoiceRecorder_PlayerResolvedFromRootProvider_Throws()
    {
        // Act: the player is page-scoped and must never be captured by the root container
        var exception = Record.Exception(() => _services.GetRequiredService<IAudioPlayer>());

        // Assert
        Assert.IsType<InvalidOperationException>(exception);
    }

    public void Dispose()
    {
        _services.Dispose();
        _root.Delete(recursive: true);
    }
}
