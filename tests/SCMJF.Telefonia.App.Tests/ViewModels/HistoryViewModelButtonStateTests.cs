using SCMJF.Telefonia.App.Tests.Fakes;
using SCMJF.Telefonia.App.ViewModels;

namespace SCMJF.Telefonia.App.Tests.ViewModels;

public sealed class HistoryViewModelButtonStateTests
{
    [Fact]
    public void PaginationCommandsReflectFirstMiddleAndLastPage()
    {
        var viewModel = new HistoryViewModel(new FakeTelefoniaFacade())
        {
            TotalCount = 250
        };

        Assert.False(viewModel.PreviousPageCommand.CanExecute(null));
        Assert.True(viewModel.NextPageCommand.CanExecute(null));

        viewModel.Page = 2;

        Assert.True(viewModel.PreviousPageCommand.CanExecute(null));
        Assert.True(viewModel.NextPageCommand.CanExecute(null));

        viewModel.Page = 3;

        Assert.True(viewModel.PreviousPageCommand.CanExecute(null));
        Assert.False(viewModel.NextPageCommand.CanExecute(null));
    }

    [Fact]
    public void PageAndResultChangesNotifyButtonState()
    {
        var viewModel = new HistoryViewModel(new FakeTelefoniaFacade());
        var previousNotifications = 0;
        var nextNotifications = 0;
        viewModel.PreviousPageCommand.CanExecuteChanged += (_, _) => previousNotifications++;
        viewModel.NextPageCommand.CanExecuteChanged += (_, _) => nextNotifications++;

        viewModel.TotalCount = 101;
        viewModel.Page = 2;

        Assert.Equal(2, previousNotifications);
        Assert.Equal(2, nextNotifications);
        Assert.True(viewModel.PreviousPageCommand.CanExecute(null));
        Assert.False(viewModel.NextPageCommand.CanExecute(null));
    }

    [Fact]
    public async Task NextPageCommandUsesNewPageInSearch()
    {
        var facade = new FakeTelefoniaFacade
        {
            SearchResult = new([], 201)
        };
        var viewModel = new HistoryViewModel(facade)
        {
            TotalCount = 201
        };

        await viewModel.NextPageCommand.ExecuteAsync(null);

        Assert.Equal(2, viewModel.Page);
        Assert.Equal(2, facade.LastSearchFilter?.Page);
        Assert.True(viewModel.PreviousPageCommand.CanExecute(null));
        Assert.True(viewModel.NextPageCommand.CanExecute(null));
    }
}
