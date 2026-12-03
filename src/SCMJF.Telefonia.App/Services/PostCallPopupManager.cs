using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.Logging;
using SCMJF.Telefonia.App.ViewModels;
using SCMJF.Telefonia.App.Views;

namespace SCMJF.Telefonia.App.Services;

public sealed class PostCallPopupManager : IDisposable
{
    private readonly ITelefoniaFacade _facade;
    private readonly ILogger<PostCallPopupManager> _logger;
    private readonly object _sync = new();
    private readonly HashSet<Guid> _knownCallIds = [];
    private readonly Queue<PreparedPostCall> _queue = [];
    private readonly CancellationTokenSource _cancellation = new();
    private PostCallFormWindow? _activeWindow;
    private int _disposed;

    public PostCallPopupManager(ITelefoniaFacade facade, ILogger<PostCallPopupManager> logger)
    {
        _facade = facade;
        _logger = logger;
        _facade.PostCallRequired += OnPostCallRequired;
    }

    private void OnPostCallRequired(object? sender, PostCallContext context)
    {
        lock (_sync)
        {
            if (Volatile.Read(ref _disposed) != 0 || !_knownCallIds.Add(context.CallId))
            {
                return;
            }
        }

        _ = PrepareAsync(context, _cancellation.Token);
    }

    private async Task PrepareAsync(PostCallContext context, CancellationToken cancellationToken)
    {
        try
        {
            var options = await _facade.GetPostCallFormOptionsAsync(cancellationToken).ConfigureAwait(false);
            await DispatchToUiAsync(() =>
            {
                _queue.Enqueue(new PreparedPostCall(context, options));
                ShowNext();
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            lock (_sync)
            {
                _knownCallIds.Remove(context.CallId);
            }
            _logger.LogWarning(
                "Não foi possível preparar o formulário pós-atendimento da chamada {CallId}: {ExceptionType}",
                context.CallId,
                exception.GetType().Name);
        }
    }

    private void ShowNext()
    {
        if (_activeWindow is not null || _queue.Count == 0 || Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        var prepared = _queue.Dequeue();
        PostCallFormWindow? window = null;
        var viewModel = new PostCallFormViewModel(prepared.Context, prepared.Options, _facade, () => window?.Close());
        window = new PostCallFormWindow { DataContext = viewModel };
        _activeWindow = window;
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_activeWindow, window))
            {
                _activeWindow = null;
            }
            ShowNext();
        };
        window.Show();
        window.UpdateLayout();
        var workArea = SystemParameters.WorkArea;
        window.Left = workArea.Left + Math.Max(0, (workArea.Width - window.ActualWidth) / 2);
        window.Top = workArea.Top + Math.Max(0, (workArea.Height - window.ActualHeight) / 2);
        window.Activate();
    }

    private static async Task DispatchToUiAsync(Action action, CancellationToken cancellationToken)
    {
        if (Application.Current?.Dispatcher is not { } dispatcher ||
            dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
        {
            return;
        }

        await dispatcher.InvokeAsync(action, DispatcherPriority.Background, cancellationToken)
            .Task.ConfigureAwait(false);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _facade.PostCallRequired -= OnPostCallRequired;
        _cancellation.Cancel();
        _activeWindow?.Close();
        _activeWindow = null;
        _queue.Clear();
        lock (_sync)
        {
            _knownCallIds.Clear();
        }
        _cancellation.Dispose();
    }

    private sealed record PreparedPostCall(PostCallContext Context, PostCallFormOptions Options);
}
