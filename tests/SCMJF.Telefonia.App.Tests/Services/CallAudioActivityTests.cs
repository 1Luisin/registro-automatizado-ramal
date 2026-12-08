using Microsoft.Extensions.Logging.Abstractions;
using SCMJF.Telefonia.App.Services;
using SCMJF.Telefonia.App.Tests.Fakes;
using SCMJF.Telefonia.Core.Enums;

namespace SCMJF.Telefonia.App.Tests.Services;

public sealed class CallAudioActivityTests
{
    [Theory]
    [InlineData(1f, 0.5f)]
    [InlineData(0.8f, 0.4f)]
    [InlineData(0.2f, 0.1f)]
    public void DuckingPolicyReducesEverySessionByExactlyHalf(float original, float expected)
    {
        Assert.Equal(expected, CallAudioDuckingPolicy.CalculateReducedVolume(original), 3);
    }

    [Fact]
    public void StateKeepsAudioActiveUntilLastCallEnds()
    {
        var state = new CallAudioActivityState();
        var firstCall = Guid.NewGuid();
        var secondCall = Guid.NewGuid();

        Assert.True(state.Track(firstCall));
        Assert.True(state.Track(secondCall));
        Assert.False(state.Track(firstCall));
        Assert.True(state.HasActiveCalls);

        Assert.True(state.End(firstCall));
        Assert.True(state.HasActiveCalls);
        Assert.True(state.End(secondCall));
        Assert.False(state.HasActiveCalls);
    }

    [Fact]
    public void ReconciliationRepairsMissedStartAndEndEvents()
    {
        var state = new CallAudioActivityState();
        var activeCall = Guid.NewGuid();

        Assert.True(state.Reconcile([activeCall]));
        Assert.True(state.HasActiveCalls);
        Assert.False(state.Reconcile([activeCall]));
        Assert.True(state.Reconcile([]));
        Assert.False(state.HasActiveCalls);
    }

    [Fact]
    public void ServiceActivatesOnIncomingAndRestoresOnEnded()
    {
        var call = CreateCall();
        var facade = new FakeTelefoniaFacade { ActiveCalls = [call] };
        var controller = new RecordingDuckingController();

        using var service = new WindowsCallAudioActivityService(
            facade,
            controller,
            NullLogger<WindowsCallAudioActivityService>.Instance);

        facade.RaiseIncomingCall(call);
        Assert.True(controller.IsActive);

        facade.ActiveCalls = [];
        facade.RaiseCallEnded(call.Id);
        Assert.False(controller.IsActive);
        Assert.Contains(true, controller.Changes);
        Assert.Contains(false, controller.Changes);
    }

    private static ActiveCallItem CreateCall() => new(
        Guid.NewGuid(),
        Guid.NewGuid(),
        "Yealink STJF-2199",
        "Recebida",
        "Arthur",
        "2197",
        "STJF-2199",
        "Tocando",
        DateTime.Now,
        true,
        true,
        false,
        false,
        false,
        CallDirection.Incoming);

    private sealed class RecordingDuckingController : ICallAudioDuckingController
    {
        public bool IsActive { get; private set; }
        public List<bool> Changes { get; } = [];

        public void SetActive(bool active)
        {
            IsActive = active;
            Changes.Add(active);
        }
    }
}
