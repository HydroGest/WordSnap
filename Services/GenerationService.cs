using System.Threading.Channels;

namespace WordSnap.Services;

public sealed class GenerationService : IDisposable
{
    private readonly WordBookStore _store;
    private readonly LlmClient _llmClient;
    private readonly SettingsStore _settings;
    private readonly Channel<Guid> _queue = Channel.CreateUnbounded<Guid>();
    private readonly CancellationTokenSource _cts = new();
    private readonly object _sync = new();
    private readonly HashSet<Guid> _queued = new();
    private readonly List<Task> _workers = new();
    private bool _started;

    public GenerationService(
        WordBookStore store,
        LlmClient llmClient,
        SettingsStore settings)
    {
        _store = store;
        _llmClient = llmClient;
        _settings = settings;
    }

    public event Action? TermUpdated;

    public void Start()
    {
        if (_started)
        {
            return;
        }

        _started = true;
        var workerCount = Math.Clamp(_settings.Current.MaxConcurrency, 1, 4);
        for (var i = 0; i < workerCount; i++)
        {
            _workers.Add(Task.Run(() => RunWorkerAsync(_cts.Token)));
        }
    }

    public void Enqueue(Guid termId)
    {
        lock (_sync)
        {
            if (!_queued.Add(termId))
            {
                return;
            }
        }

        _queue.Writer.TryWrite(termId);
    }

    public void EnqueuePending()
    {
        foreach (var term in _store.GetGenerationQueue())
        {
            Enqueue(term.Id);
        }
    }

    private async Task RunWorkerAsync(CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var termId in _queue.Reader.ReadAllAsync(cancellationToken))
            {
                await ProcessAsync(termId, cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
    }

    private async Task ProcessAsync(Guid termId, CancellationToken cancellationToken)
    {
        try
        {
            _store.SetGenerating(termId);
            var term = _store.GetTerm(termId);
            if (term is null)
            {
                return;
            }

            var info = await _llmClient.GenerateAsync(term, cancellationToken);
            _store.SetReady(termId, info);
        }
        catch (OperationCanceledException)
        {
            _store.SetFailed(termId, "生成已取消。");
        }
        catch (Exception ex)
        {
            _store.SetFailed(termId, ex.Message);
        }
        finally
        {
            lock (_sync)
            {
                _queued.Remove(termId);
            }

            TermUpdated?.Invoke();
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _queue.Writer.TryComplete();
        try
        {
            Task.WaitAll(_workers.ToArray(), TimeSpan.FromSeconds(2));
        }
        catch
        {
            // Best effort shutdown.
        }

        _cts.Dispose();
    }
}
