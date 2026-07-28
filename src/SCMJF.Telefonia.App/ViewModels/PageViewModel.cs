using CommunityToolkit.Mvvm.ComponentModel;
using SCMJF.Telefonia.Core.Enums;

namespace SCMJF.Telefonia.App.ViewModels;

public abstract class PageViewModel : ObservableObject
{
    public abstract string Title { get; }

    public virtual TelephonyDataArea LiveRefreshAreas => TelephonyDataArea.None;

    public virtual TimeSpan? LiveRefreshInterval => null;

    public virtual Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public virtual Task RefreshLiveAsync(CancellationToken cancellationToken = default)
        => RefreshAsync(cancellationToken);
}
