using System.Windows;

namespace SCMJF.Telefonia.App.Services;

public enum MainWindowLifecycleTrigger
{
    StateChanged,
    Closing
}

public enum MainWindowLifecycleAction
{
    None,
    Hide,
    Shutdown
}

public static class MainWindowLifecyclePolicy
{
    public static MainWindowLifecycleAction Evaluate(
        MainWindowLifecycleTrigger trigger,
        WindowState windowState,
        bool minimizeToTray) =>
        trigger switch
        {
            MainWindowLifecycleTrigger.Closing => MainWindowLifecycleAction.Shutdown,
            MainWindowLifecycleTrigger.StateChanged
                when windowState == WindowState.Minimized && minimizeToTray =>
                    MainWindowLifecycleAction.Hide,
            MainWindowLifecycleTrigger.StateChanged => MainWindowLifecycleAction.None,
            _ => throw new ArgumentOutOfRangeException(nameof(trigger), trigger, null)
        };
}
