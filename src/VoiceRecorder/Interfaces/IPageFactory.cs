using VoiceRecorder.ViewModels;

namespace VoiceRecorder.Interfaces;

/// <summary>Creates page view models that live only while their page is shown.</summary>
internal interface IPageFactory
{
    /// <summary>
    /// Creates <typeparamref name="TViewModel"/> in its own DI scope. Disposing the returned lease
    /// disposes the view model and every scoped service it uses (for example the audio player).
    /// </summary>
    PageLease Create<TViewModel>() where TViewModel : ViewModelBase;
}
