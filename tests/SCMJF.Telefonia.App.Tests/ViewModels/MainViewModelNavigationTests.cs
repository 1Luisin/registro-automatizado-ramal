using SCMJF.Telefonia.App.ViewModels;

namespace SCMJF.Telefonia.App.Tests.ViewModels;

public sealed class MainViewModelNavigationTests
{
    [Fact]
    public async Task NavigateSelectsOnlyRequestedItemAndRefreshesItsPage()
    {
        var dashboard = new TestPage("Dashboard");
        var history = new TestPage("Histórico");
        using var viewModel = new MainViewModel([dashboard, history]);

        Assert.True(viewModel.NavigationItems[0].IsSelected);
        Assert.False(viewModel.NavigationItems[1].IsSelected);

        await viewModel.NavigateCommand.ExecuteAsync(viewModel.NavigationItems[1]);

        Assert.Same(history, viewModel.CurrentPage);
        Assert.False(viewModel.NavigationItems[0].IsSelected);
        Assert.True(viewModel.NavigationItems[1].IsSelected);
        Assert.Equal(1, history.RefreshCount);
    }

    [Fact]
    public void NavigationGlyphsUseWindowsIconFontCodePoints()
    {
        var pages = new[]
        {
            new TestPage("Dashboard"),
            new TestPage("Histórico"),
            new TestPage("Ligações ativas"),
            new TestPage("Telefones"),
            new TestPage("Contatos"),
            new TestPage("Diagnóstico"),
            new TestPage("Configurações")
        };
        using var viewModel = new MainViewModel(pages);

        Assert.All(viewModel.NavigationItems, item =>
        {
            var glyph = Assert.Single(item.Glyph);
            Assert.InRange(glyph, '\uE000', '\uF8FF');
        });
    }

    private sealed class TestPage(string title) : PageViewModel
    {
        public override string Title { get; } = title;
        public int RefreshCount { get; private set; }

        public override Task RefreshAsync(CancellationToken cancellationToken = default)
        {
            RefreshCount++;
            return Task.CompletedTask;
        }
    }
}
