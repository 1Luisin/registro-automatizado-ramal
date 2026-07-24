using CommunityToolkit.Mvvm.ComponentModel;

namespace SCMJF.Telefonia.App.ViewModels;

public abstract class PageViewModel : ObservableObject
{
    public abstract string Title { get; }

    public virtual Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
}
