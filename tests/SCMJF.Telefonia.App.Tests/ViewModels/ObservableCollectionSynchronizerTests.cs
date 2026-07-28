using System.Collections.ObjectModel;
using SCMJF.Telefonia.App.ViewModels;

namespace SCMJF.Telefonia.App.Tests.ViewModels;

public sealed class ObservableCollectionSynchronizerTests
{
    [Fact]
    public void SynchronizePreservesUnchangedItemsAndAppliesOrderUpdatesAndRemovals()
    {
        var unchanged = new Row(1, "um");
        var changed = new Row(2, "antigo");
        var removed = new Row(3, "remover");
        var target = new ObservableCollection<Row>([unchanged, changed, removed]);
        var replacement = new Row(2, "novo");
        var added = new Row(4, "quatro");

        ObservableCollectionSynchronizer.SynchronizeByKey(
            target,
            [replacement, unchanged, added],
            row => row.Id);

        Assert.Collection(
            target,
            first => Assert.Same(replacement, first),
            second => Assert.Same(unchanged, second),
            third => Assert.Same(added, third));
    }

    private sealed record Row(int Id, string Value);
}
