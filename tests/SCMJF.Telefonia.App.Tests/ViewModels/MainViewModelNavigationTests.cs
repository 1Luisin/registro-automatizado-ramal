using SCMJF.Telefonia.App.ViewModels;
using SCMJF.Telefonia.Core.Abstractions;
using SCMJF.Telefonia.Core.Enums;
using SCMJF.Telefonia.Core.Models;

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

    [Fact]
    public void DataChangeRefreshesOnlyVisiblePageWhoseAreaMatches()
    {
        var dashboard = new TestPage("Dashboard", TelephonyDataArea.Calls);
        var contacts = new TestPage("Contatos", TelephonyDataArea.Contacts);
        var changes = new TestChangeSource();
        using var viewModel = new MainViewModel([dashboard, contacts], changes);

        changes.Publish(TelephonyDataArea.Contacts);

        Assert.Equal(0, dashboard.LiveRefreshCount);
        Assert.Equal(0, contacts.LiveRefreshCount);

        changes.Publish(TelephonyDataArea.Calls);

        Assert.Equal(1, dashboard.LiveRefreshCount);
        Assert.Equal(0, contacts.LiveRefreshCount);
    }

    private sealed class TestPage(
        string title,
        TelephonyDataArea liveRefreshAreas = TelephonyDataArea.None) : PageViewModel
    {
        public override string Title { get; } = title;
        public override TelephonyDataArea LiveRefreshAreas { get; } = liveRefreshAreas;
        public int RefreshCount { get; private set; }
        public int LiveRefreshCount { get; private set; }

        public override Task RefreshAsync(CancellationToken cancellationToken = default)
        {
            RefreshCount++;
            return Task.CompletedTask;
        }

        public override Task RefreshLiveAsync(CancellationToken cancellationToken = default)
        {
            LiveRefreshCount++;
            return Task.CompletedTask;
        }
    }

    private sealed class TestChangeSource : ITelephonyDataChangeSource
    {
        public event EventHandler<TelephonyDataChangedEventArgs>? DataChanged;

        public void Publish(TelephonyDataArea areas)
            => DataChanged?.Invoke(this, new TelephonyDataChangedEventArgs(areas));
    }
}
