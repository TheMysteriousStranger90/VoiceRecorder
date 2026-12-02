using Microsoft.Extensions.DependencyInjection;
using VoiceRecorder.Interfaces;
using VoiceRecorder.ViewModels;

namespace VoiceRecorder.Services;

internal sealed class PageFactory(IServiceScopeFactory scopeFactory) : IPageFactory
{
    public PageLease Create<TViewModel>() where TViewModel : ViewModelBase
    {
        var scope = scopeFactory.CreateScope();
        try
        {
            return new PageLease(scope.ServiceProvider.GetRequiredService<TViewModel>(), scope);
        }
        catch
        {
            scope.Dispose();
            throw;
        }
    }
}
