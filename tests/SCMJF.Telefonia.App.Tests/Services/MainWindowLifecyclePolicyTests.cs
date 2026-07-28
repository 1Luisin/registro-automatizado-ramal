using System.Windows;
using SCMJF.Telefonia.App.Services;

namespace SCMJF.Telefonia.App.Tests.Services;

public sealed class MainWindowLifecyclePolicyTests
{
    public static TheoryData<WindowState, bool> ClosingScenarios => new()
    {
        { WindowState.Normal, false },
        { WindowState.Normal, true },
        { WindowState.Minimized, false },
        { WindowState.Minimized, true },
        { WindowState.Maximized, false },
        { WindowState.Maximized, true }
    };

    public static TheoryData<WindowState, bool, MainWindowLifecycleAction> StateChangedScenarios => new()
    {
        { WindowState.Normal, false, MainWindowLifecycleAction.None },
        { WindowState.Normal, true, MainWindowLifecycleAction.None },
        { WindowState.Minimized, false, MainWindowLifecycleAction.None },
        { WindowState.Minimized, true, MainWindowLifecycleAction.Hide },
        { WindowState.Maximized, false, MainWindowLifecycleAction.None },
        { WindowState.Maximized, true, MainWindowLifecycleAction.None }
    };

    [Theory]
    [MemberData(nameof(ClosingScenarios))]
    public void Closing_AlwaysRequestsShutdown(WindowState windowState, bool minimizeToTray)
    {
        var action = MainWindowLifecyclePolicy.Evaluate(
            MainWindowLifecycleTrigger.Closing,
            windowState,
            minimizeToTray);

        Assert.Equal(MainWindowLifecycleAction.Shutdown, action);
    }

    [Theory]
    [MemberData(nameof(StateChangedScenarios))]
    public void StateChanged_OnlyHidesWhenMinimizedAndEnabled(
        WindowState windowState,
        bool minimizeToTray,
        MainWindowLifecycleAction expected)
    {
        var action = MainWindowLifecyclePolicy.Evaluate(
            MainWindowLifecycleTrigger.StateChanged,
            windowState,
            minimizeToTray);

        Assert.Equal(expected, action);
    }

    [Fact]
    public void UnknownTrigger_IsRejected()
    {
        var trigger = (MainWindowLifecycleTrigger)int.MaxValue;

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            MainWindowLifecyclePolicy.Evaluate(trigger, WindowState.Normal, minimizeToTray: true));
    }
}
