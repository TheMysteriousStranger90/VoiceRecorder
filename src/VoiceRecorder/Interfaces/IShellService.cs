namespace VoiceRecorder.Interfaces;

/// <summary>Window and application lifetime operations for view models (tray menu, second instance).</summary>
internal interface IShellService
{
    /// <summary>Shows the main window (also when hidden in the notification area) and brings it to the front.</summary>
    void ShowMainWindow();

    /// <summary>Exits the application; the main window still runs its closing logic (recordings are finalized).</summary>
    void Shutdown();
}
