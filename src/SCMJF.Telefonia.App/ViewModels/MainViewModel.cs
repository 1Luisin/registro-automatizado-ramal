using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace SCMJF.Telefonia.App.ViewModels;

public partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly PeriodicTimer _clockTimer = new(TimeSpan.FromSeconds(1));
    private readonly CancellationTokenSource _clockCancellation = new();
    private int _disposed;

    [ObservableProperty]
    private PageViewModel _currentPage;

    [ObservableProperty]
    private string _currentTime = DateTime.Now.ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.GetCultureInfo("pt-BR"));

    [ObservableProperty]
    private bool _listenerRunning;

    [ObservableProperty]
    private string _receiverAddress = "172.18.2.6:8088";

    public MainViewModel(IEnumerable<PageViewModel> pages)
    {
        var pageList = pages.ToList();
        if (pageList.Count == 0)
        {
            throw new InvalidOperationException("Nenhuma página foi registrada.");
        }

        NavigationItems = new ObservableCollection<NavigationItem>(pageList.Select(CreateNavigationItem));
        _currentPage = pageList[0];
        NavigationItems[0].IsSelected = true;
        _ = UpdateClockAsync(_clockCancellation.Token);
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
    }

    [RelayCommand]
    private Task RefreshAsync() => CurrentPage.RefreshAsync();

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

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _clockCancellation.Cancel();
        _clockCancellation.Dispose();
        _clockTimer.Dispose();
        GC.SuppressFinalize(this);
    }
}
