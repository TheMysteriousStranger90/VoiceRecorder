using System.Reactive.Concurrency;
using ReactiveUI.Builder;

[assembly: AssemblyFixture(typeof(VoiceRecorder.Tests.ReactiveUiFixture))]

namespace VoiceRecorder.Tests;

/// <summary>
/// ReactiveUI 23 must be initialized through its builder before any view model is created
/// (the app does it in <c>UseReactiveUI</c>). Tests run view-model code on an immediate scheduler.
/// </summary>
public sealed class ReactiveUiFixture
{
    public ReactiveUiFixture()
    {
        RxAppBuilder.CreateReactiveUIBuilder()
            .WithMainThreadScheduler(ImmediateScheduler.Instance)
            .WithTaskPoolScheduler(TaskPoolScheduler.Default)
            .BuildApp();
    }
}
