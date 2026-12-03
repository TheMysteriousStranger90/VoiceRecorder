using Microsoft.Extensions.DependencyInjection;

namespace VoiceRecorder.ViewModels;

/// <summary>A page view model together with the DI scope that owns it.</summary>
internal sealed class PageLease(ViewModelBase viewModel, IServiceScope scope) : IDisposable
{
    public ViewModelBase ViewModel => viewModel;

    public void Dispose() => scope.Dispose();
}
