using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SCMJF.Telefonia.Core.Abstractions;
using SCMJF.Telefonia.Core.Enums;
using SCMJF.Telefonia.Core.Models;

namespace SCMJF.Telefonia.App.ViewModels;

public partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly PeriodicTimer _clockTimer = new(TimeSpan.FromSeconds(1));
    private readonly PeriodicTimer _liveRefreshTimer = new(TimeSpan.FromSeconds(1));
    private readonly CancellationTokenSource _clockCancellation = new();
    private readonly CancellationTokenSource _liveRefreshCancellation = new();
    private readonly ITelephonyDataChangeSource? _dataChanges;
    private PageViewModel? _lastLiveRefreshPage;
    private DateTimeOffset _lastLiveRefreshUtc = DateTimeOffset.MinValue;
    private int _liveRefreshRequested;
    private int _liveRefreshLoopActive;
    private int _liveRefreshDispatchPending;
    private int _disposed;

    [ObservableProperty]
    private PageViewModel _currentPage;

    [ObservableProperty]
    private string _currentTime = DateTime.Now.ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.GetCultureInfo("pt-BR"));

    [ObservableProperty]
    private bool _listenerRunning;

    [ObservableProperty]
    private string _receiverAddress = "172.18.2.6:8088";

    public MainViewModel(
        IEnumerable<PageViewModel> pages,
        ITelephonyDataChangeSource? dataChanges = null)
    {
        var pageList = pages.ToList();
        if (pageList.Count == 0)
        {
            throw new InvalidOperationException("Nenhuma página foi registrada.");
        }

        NavigationItems = new ObservableCollection<NavigationItem>(pageList.Select(CreateNavigationItem));
        _currentPage = pageList[0];
        NavigationItems[0].IsSelected = true;
        _dataChanges = dataChanges;
        if (_dataChanges is not null)
        {
            _dataChanges.DataChanged += OnDataChanged;
        }

        _ = UpdateClockAsync(_clockCancellation.Token);
        _ = UpdateLiveDataAsync(_liveRefreshCancellation.Token);
    }

    public ObservableCollection<NavigationItem> NavigationItems { get; }
    public string CurrentTitle => CurrentPage.Title;
    public string ListenerStatusText => ListenerRunning ? "Receptor ativo" : "Receptor parado";
    public Brush ListenerStatusBrush => ListenerRunning ? Brushes.LightGreen : Brushes.IndianRed;
    public bool MinimizeToTray { get; set; } = true;

    [RelayCommand]
    private async Task NavigateAsync(NavigationItem? item)
    {
        if (item is null)
        {
            return;
        }

        foreach (var navigationItem in NavigationItems)
        {
            navigationItem.IsSelected = ReferenceEquals(navigationItem, item);
        }

        CurrentPage = item.Page;
        OnPropertyChanged(nameof(CurrentTitle));
        await CurrentPage.RefreshAsync();
        MarkLiveRefresh(CurrentPage);
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        await CurrentPage.RefreshAsync();
        MarkLiveRefresh(CurrentPage);
    }

    partial void OnListenerRunningChanged(bool value)
    {
        OnPropertyChanged(nameof(ListenerStatusText));
        OnPropertyChanged(nameof(ListenerStatusBrush));
    }

    private static NavigationItem CreateNavigationItem(PageViewModel page) => page.Title switch
    {
        "Dashboard" => new(page.Title, "\uE80F", page),
        "Histórico" => new(page.Title, "\uE81C", page),
        "Ligações ativas" => new(page.Title, "\uE717", page),
        "Telefones" => new(page.Title, "\uE8EA", page),
        "Contatos" => new(page.Title, "\uE77B", page),
        "Diagnóstico" => new(page.Title, "\uE90F", page),
        "Configurações" => new(page.Title, "\uE713", page),
        _ => new(page.Title, "\uE8A5", page)
    };

    private async Task UpdateClockAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (await _clockTimer.WaitForNextTickAsync(cancellationToken))
            {
                CurrentTime = DateTime.Now.ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.GetCultureInfo("pt-BR"));
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    private async Task UpdateLiveDataAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (await _liveRefreshTimer.WaitForNextTickAsync(cancellationToken))
            {
                var page = CurrentPage;
                if (page.LiveRefreshInterval is not { } interval)
                {
                    continue;
                }

                var now = DateTimeOffset.UtcNow;
                if (!ReferenceEquals(page, _lastLiveRefreshPage) || now - _lastLiveRefreshUtc >= interval)
                {
                    RequestLiveRefresh();
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    private void OnDataChanged(object? sender, TelephonyDataChangedEventArgs change)
    {
        if (Volatile.Read(ref _disposed) != 0 ||
            (CurrentPage.LiveRefreshAreas & change.Areas) == TelephonyDataArea.None)
        {
            return;
        }

        RequestLiveRefresh();
    }

    private void RequestLiveRefresh()
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        Interlocked.Exchange(ref _liveRefreshRequested, 1);
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            StartLiveRefreshLoop();
            return;
        }

        if (Interlocked.CompareExchange(ref _liveRefreshDispatchPending, 1, 0) != 0)
        {
            return;
        }

        try
        {
            _ = dispatcher.BeginInvoke(new Action(() =>
            {
                Interlocked.Exchange(ref _liveRefreshDispatchPending, 0);
                StartLiveRefreshLoop();
            }));
        }
        catch (InvalidOperationException) when (dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
        {
            Interlocked.Exchange(ref _liveRefreshDispatchPending, 0);
        }
    }

    private void StartLiveRefreshLoop() => _ = ProcessLiveRefreshRequestsAsync(_liveRefreshCancellation.Token);

    private async Task ProcessLiveRefreshRequestsAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.CompareExchange(ref _liveRefreshLoopActive, 1, 0) != 0)
        {
            return;
        }

        try
        {
            while (Interlocked.Exchange(ref _liveRefreshRequested, 0) != 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var page = CurrentPage;
                while (page is OperationPageViewModel { IsBusy: true })
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(200), cancellationToken);
                    page = CurrentPage;
                }

                await page.RefreshLiveAsync(cancellationToken);
                MarkLiveRefresh(page);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        finally
        {
            Interlocked.Exchange(ref _liveRefreshLoopActive, 0);
            if (Volatile.Read(ref _disposed) == 0 && Volatile.Read(ref _liveRefreshRequested) != 0)
            {
                RequestLiveRefresh();
            }
        }
    }

    private void MarkLiveRefresh(PageViewModel page)
    {
        _lastLiveRefreshPage = page;
        _lastLiveRefreshUtc = DateTimeOffset.UtcNow;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        if (_dataChanges is not null)
        {
            _dataChanges.DataChanged -= OnDataChanged;
        }

        _clockCancellation.Cancel();
        _liveRefreshCancellation.Cancel();
        _clockCancellation.Dispose();
        _liveRefreshCancellation.Dispose();
        _clockTimer.Dispose();
        _liveRefreshTimer.Dispose();
        GC.SuppressFinalize(this);
    }
}
