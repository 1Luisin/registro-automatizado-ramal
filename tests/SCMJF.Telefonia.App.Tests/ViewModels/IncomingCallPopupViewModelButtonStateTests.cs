using SCMJF.Telefonia.App.Services;
using SCMJF.Telefonia.App.Tests.Fakes;
using SCMJF.Telefonia.App.ViewModels;

namespace SCMJF.Telefonia.App.Tests.ViewModels;

public sealed class IncomingCallPopupViewModelButtonStateTests
{
    [Fact]
    public void IncomingAndEstablishedUpdatesChangeAvailableButtons()
    {
        var facade = new FakeTelefoniaFacade();
        using var viewModel = CreateViewModel(TestModels.ActiveCall(), facade);

        Assert.True(viewModel.CanAnswer);
        Assert.True(viewModel.CanReject);
        Assert.False(viewModel.CanEnd);

        viewModel.Update(TestModels.ActiveCall(
            canAnswer: false,
            canReject: false,
            canEnd: true,
            status: "Em conversa"));

        Assert.False(viewModel.CanAnswer);
        Assert.False(viewModel.CanReject);
        Assert.True(viewModel.CanEnd);
        Assert.Equal("Em conversa", viewModel.Status);
    }

    [Fact]
    public void TerminalUpdateDisablesAllCallButtons()
    {
        using var viewModel = CreateViewModel(TestModels.ActiveCall(), new FakeTelefoniaFacade());

        viewModel.Update(TestModels.ActiveCall(
            canAnswer: false,
            canReject: false,
            canEnd: false,
            status: "Finalizada"));

        Assert.False(viewModel.CanAnswer);
        Assert.False(viewModel.CanReject);
        Assert.False(viewModel.CanEnd);
    }

    [Fact]
    public async Task BusyStateBlocksASecondButtonAction()
    {
        var completion = new TaskCompletionSource<CommandResult>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var facade = new FakeTelefoniaFacade
        {
            CommandHandler = (_, _, _, _, _) => completion.Task
        };
        using var viewModel = CreateViewModel(TestModels.ActiveCall(), facade);

        var answer = viewModel.AnswerCommand.ExecuteAsync(null);
        Assert.True(viewModel.IsBusy);
        Assert.Equal("Atendendo...", viewModel.Status);

        await viewModel.RejectCommand.ExecuteAsync(null);

        Assert.Equal(1, facade.CommandCallCount);

        completion.SetResult(new CommandResult(true, 200, "Atendida.", TimeSpan.Zero));
        await answer;

        Assert.False(viewModel.IsBusy);
        Assert.Equal("Atendida.", viewModel.Status);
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
        Assert.Equal("Credencial inválida.", viewModel.ErrorMessage);
    }

    private static IncomingCallPopupViewModel CreateViewModel(
        ActiveCallItem call,
        ITelefoniaFacade facade)
        => new(call, facade, () => { }, () => { });
}
