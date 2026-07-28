using SCMJF.Telefonia.App.Tests.Fakes;
using SCMJF.Telefonia.App.ViewModels;

namespace SCMJF.Telefonia.App.Tests.ViewModels;

public sealed class DeviceAndActiveCallButtonStateTests
{
    [Fact]
    public async Task CredentialActionWithoutSavedDeviceIsRejectedLocally()
    {
        var facade = new FakeTelefoniaFacade();
        var viewModel = new DevicesViewModel(facade);

        await viewModel.UpdateCredentialCommand.ExecuteAsync(null);

        Assert.Equal(0, facade.CredentialSaveCallCount);
        Assert.Equal("Salve o telefone antes de cadastrar a credencial.", viewModel.ErrorMessage);
    }

    [Fact]
    public async Task ActiveCallRefreshPreservesPerCallButtonStates()
    {
        var incoming = TestModels.ActiveCall();
        var established = TestModels.ActiveCall(
            canAnswer: false,
            canReject: false,
            canEnd: true,
            status: "Em conversa",
            canHold: true) with
        {
            Id = Guid.Parse("33333333-3333-3333-3333-333333333333")
        };
        var facade = new FakeTelefoniaFacade
        {
            ActiveCalls = [incoming, established]
        };
        using var viewModel = new ActiveCallsViewModel(facade);

        await viewModel.RefreshAsync(TestContext.Current.CancellationToken);

        Assert.Collection(
            viewModel.Calls,
            first =>
            {
                Assert.True(first.CanAnswer);
                Assert.True(first.CanReject);
                Assert.False(first.CanEnd);
            },
            second =>
            {
                Assert.False(second.CanAnswer);
                Assert.False(second.CanReject);
                Assert.True(second.CanEnd);
                Assert.True(second.CanHold);
                Assert.False(second.CanResume);
            });
    }

    [Fact]
    public async Task DeviceRefreshExposesCredentialAndSelectionState()
    {
        var device = TestModels.Device(hasCredential: true);
        var facade = new FakeTelefoniaFacade
        {
            Devices = [device]
        };
        var viewModel = new DevicesViewModel(facade);

        await viewModel.RefreshAsync(TestContext.Current.CancellationToken);

        Assert.Same(device, viewModel.SelectedDevice);
        Assert.True(viewModel.SelectedDevice!.HasCredential);
        Assert.Equal("172.18.93.168", viewModel.IpAddress);
        Assert.Equal("OK", viewModel.OkCommand);
        Assert.Equal("F_HOLD", viewModel.HoldCommand);
        Assert.Equal("F1", viewModel.ResumeCommand);
    }
}
