using SCMJF.Telefonia.App.Services;
using SCMJF.Telefonia.App.Tests.Fakes;
using SCMJF.Telefonia.App.ViewModels;

namespace SCMJF.Telefonia.App.Tests.ViewModels;

public sealed class IncomingCallPopupViewModelButtonStateTests
{
    [Fact]
    public void IncomingInProgressAndOnHoldUpdatesChangeAvailableButtons()
    {
        var facade = new FakeTelefoniaFacade();
        using var viewModel = CreateViewModel(TestModels.ActiveCall(), facade);

        Assert.True(viewModel.CanAnswer);
        Assert.True(viewModel.CanReject);
        Assert.False(viewModel.CanEnd);
        Assert.False(viewModel.CanHold);
        Assert.False(viewModel.CanResume);
        Assert.False(viewModel.CanTransfer);
        Assert.False(viewModel.IsCompact);
        Assert.True(viewModel.AnswerCommand.CanExecute(null));
        Assert.False(viewModel.HoldCommand.CanExecute(null));
        Assert.False(viewModel.ResumeCommand.CanExecute(null));

        viewModel.Update(TestModels.ActiveCall(
            canAnswer: false,
            canReject: false,
            canEnd: true,
            status: "Em andamento",
            canHold: true));

        Assert.False(viewModel.CanAnswer);
        Assert.False(viewModel.CanReject);
        Assert.True(viewModel.CanEnd);
        Assert.True(viewModel.CanHold);
        Assert.False(viewModel.CanResume);
        Assert.True(viewModel.CanTransfer);
        Assert.True(viewModel.HoldCommand.CanExecute(null));
        Assert.False(viewModel.ResumeCommand.CanExecute(null));
        Assert.Equal("Em andamento", viewModel.Status);
        Assert.True(viewModel.IsCompact);

        viewModel.ExpandCommand.Execute(null);
        Assert.False(viewModel.IsCompact);

        viewModel.Update(TestModels.ActiveCall(
            canAnswer: false,
            canReject: false,
            canEnd: true,
            status: "Em andamento",
            canHold: true));
        Assert.False(viewModel.IsCompact);

        viewModel.CompactCommand.Execute(null);
        Assert.True(viewModel.IsCompact);

        viewModel.Update(TestModels.ActiveCall(
            canAnswer: false,
            canReject: false,
            canEnd: true,
            status: "Em espera",
            canResume: true));

        Assert.False(viewModel.CanHold);
        Assert.True(viewModel.CanResume);
        Assert.True(viewModel.CanTransfer);
        Assert.False(viewModel.HoldCommand.CanExecute(null));
        Assert.True(viewModel.ResumeCommand.CanExecute(null));
        Assert.Equal("Em espera", viewModel.Status);
        Assert.True(viewModel.IsCompact);
    }

    [Fact]
    public void TerminalUpdateDisablesAllCallButtons()
    {
        using var viewModel = CreateViewModel(TestModels.ActiveCall(), new FakeTelefoniaFacade());

        viewModel.Update(TestModels.ActiveCall(
            canAnswer: false,
            canReject: false,
            canEnd: false,
            status: "Finalizada",
            canHold: false,
            canResume: false));

        Assert.False(viewModel.CanAnswer);
        Assert.False(viewModel.CanReject);
        Assert.False(viewModel.CanEnd);
        Assert.False(viewModel.CanHold);
        Assert.False(viewModel.CanResume);
        Assert.False(viewModel.CanTransfer);
        Assert.False(viewModel.AnswerCommand.CanExecute(null));
        Assert.False(viewModel.RejectCommand.CanExecute(null));
        Assert.False(viewModel.EndCommand.CanExecute(null));
        Assert.False(viewModel.HoldCommand.CanExecute(null));
        Assert.False(viewModel.ResumeCommand.CanExecute(null));
        Assert.False(viewModel.StartDirectTransferCommand.CanExecute(null));
    }

    [Fact]
    public async Task DirectTransferPanelKeepsDigitsAndSendsDestination()
    {
        Guid? sentDeviceId = null;
        Guid? sentCallId = null;
        string? sentDestination = null;
        var facade = new FakeTelefoniaFacade
        {
            DirectTransferHandler = (deviceId, callId, destination, _) =>
            {
                sentDeviceId = deviceId;
                sentCallId = callId;
                sentDestination = destination;
                return Task.FromResult(new CommandResult(
                    true,
                    200,
                    "Transferência direta enviada.",
                    TimeSpan.Zero));
            }
        };
        var call = TestModels.ActiveCall(
            canAnswer: false,
            canReject: false,
            canEnd: true,
            status: "Em andamento",
            canHold: true);
        using var viewModel = CreateViewModel(call, facade);

        viewModel.StartDirectTransferCommand.Execute(null);
        viewModel.TransferDestination = "28A6-3";

        Assert.True(viewModel.IsTransferPanelOpen);
        Assert.False(viewModel.IsCompact);
        Assert.Equal("2863", viewModel.TransferDestination);
        Assert.True(viewModel.ConfirmDirectTransferCommand.CanExecute(null));

        await viewModel.ConfirmDirectTransferCommand.ExecuteAsync(null);

        Assert.Equal(call.DeviceId, sentDeviceId);
        Assert.Equal(call.Id, sentCallId);
        Assert.Equal("2863", sentDestination);
        Assert.Equal(1, facade.DirectTransferCallCount);
        Assert.False(viewModel.IsTransferPanelOpen);
        Assert.Equal("Transferência direta enviada.", viewModel.CommandMessage);
        Assert.Null(viewModel.ErrorMessage);
    }

    [Fact]
    public async Task BusyStateBlocksASecondButtonAction()
    {
        var completion = new TaskCompletionSource<CommandResult>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        string? sentCommand = null;
        var facade = new FakeTelefoniaFacade
        {
            CommandHandler = (_, _, command, _, _) =>
            {
                sentCommand = command;
                return completion.Task;
            }
        };
        using var viewModel = CreateViewModel(TestModels.ActiveCall(
            canAnswer: false,
            canReject: false,
            canEnd: true,
            status: "Em andamento",
            canHold: true), facade);

        var hold = viewModel.HoldCommand.ExecuteAsync(null);
        Assert.True(viewModel.IsBusy);
        Assert.Equal("HOLD", sentCommand);
        Assert.Equal("Em andamento", viewModel.Status);
        Assert.Equal("Pausando chamada...", viewModel.CommandMessage);
        Assert.False(viewModel.HoldCommand.CanExecute(null));
        Assert.False(viewModel.EndCommand.CanExecute(null));

        await viewModel.EndCommand.ExecuteAsync(null);

        Assert.Equal(1, facade.CommandCallCount);

        completion.SetResult(new CommandResult(true, 200, "Comando enviado.", TimeSpan.Zero));
        await hold;

        Assert.False(viewModel.IsBusy);
        Assert.Equal("Em andamento", viewModel.Status);
        Assert.Equal("Comando enviado.", viewModel.CommandMessage);
        Assert.True(viewModel.HoldCommand.CanExecute(null));
        Assert.True(viewModel.EndCommand.CanExecute(null));
    }

    [Theory]
    [InlineData(false, true, "UNHOLD")]
    [InlineData(true, false, "HOLD")]
    public async Task HoldAndResumeCommandsSendExpectedCommandWithoutOverwritingStatus(
        bool canHold,
        bool canResume,
        string expectedCommand)
    {
        string? sentCommand = null;
        var facade = new FakeTelefoniaFacade
        {
            CommandHandler = (_, _, command, _, _) =>
            {
                sentCommand = command;
                return Task.FromResult(new CommandResult(true, 200, "Comando enviado.", TimeSpan.Zero));
            }
        };
        var status = canResume ? "Em espera" : "Em andamento";
        using var viewModel = CreateViewModel(TestModels.ActiveCall(
            canAnswer: false,
            canReject: false,
            canEnd: true,
            status: status,
            canHold: canHold,
            canResume: canResume), facade);

        if (canHold)
        {
            await viewModel.HoldCommand.ExecuteAsync(null);
        }
        else
        {
            await viewModel.ResumeCommand.ExecuteAsync(null);
        }

        Assert.Equal(expectedCommand, sentCommand);
        Assert.Equal(status, viewModel.Status);
        Assert.Equal("Comando enviado.", viewModel.CommandMessage);
        Assert.Null(viewModel.ErrorMessage);
    }

    [Fact]
    public async Task FailedCommandRestoresCallStateAndReportsError()
    {
        var facade = new FakeTelefoniaFacade
        {
            CommandHandler = (_, _, _, _, _) => Task.FromResult(
                new CommandResult(false, 401, "Credencial inválida.", TimeSpan.Zero))
        };
        using var viewModel = CreateViewModel(TestModels.ActiveCall(), facade);

        await viewModel.AnswerCommand.ExecuteAsync(null);

        Assert.False(viewModel.IsBusy);
        Assert.Equal("Tocando", viewModel.Status);
        Assert.Null(viewModel.CommandMessage);
        Assert.Equal("Credencial inválida.", viewModel.ErrorMessage);
    }

    private static IncomingCallPopupViewModel CreateViewModel(
        ActiveCallItem call,
        ITelefoniaFacade facade)
        => new(call, facade, () => { }, () => { });
}
