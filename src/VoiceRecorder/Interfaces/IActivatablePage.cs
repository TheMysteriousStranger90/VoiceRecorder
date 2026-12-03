namespace VoiceRecorder.Interfaces;

/// <summary>A page view model that starts its work (loading data, ...) when it is shown, not when it is constructed.</summary>
internal interface IActivatablePage
{
    void OnActivated();
}
