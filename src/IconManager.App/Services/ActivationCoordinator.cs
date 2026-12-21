using System.Collections.Concurrent;
using IconManager.Core.Services;
using IconManager.Windows;
using Microsoft.UI.Dispatching;

namespace IconManager.App.Services;

/// <summary>Потокобезопасная очередь папок, пришедших от вторичных экземпляров через канал.</summary>
public sealed class ActivationInbox
{
    private readonly ConcurrentQueue<IReadOnlyList<string>> _queue = new();

    /// <summary>Возникает при добавлении новых папок (может вызываться из фонового потока).</summary>
    public event Action? Changed;

    public void Enqueue(IReadOnlyList<string> folders)
    {
        if (folders.Count == 0)
        {
            return;
        }

        _queue.Enqueue(folders);
        Changed?.Invoke();
    }

    /// <summary>Забирает все накопленные пути папок.</summary>
    public List<string> DrainFolders()
    {
        var result = new List<string>();
        while (_queue.TryDequeue(out var batch))
        {
            result.AddRange(batch);
        }

        return result;
    }
}

/// <summary>
/// Объединяет несколько запусков из контекстного меню (в т.ч. мультивыбор папок) в одну пачку:
/// папки копятся ~280 мс после последнего поступления, но не дольше ~1 с с первой папки.
/// Все методы, кроме Enqueue, вызываются в UI-потоке.
/// </summary>
public sealed class ActivationCoordinator
{
    private const int DebounceMs = 280;
    private const int MaxDelayMs = 1000;

    private readonly DispatcherQueue _dispatcher;
    private readonly List<string> _pending = new();
    private readonly DispatcherQueueTimer _timer;
    private DateTime _firstQueuedAt;

    /// <summary>Готовая пачка путей (вызывается в UI-потоке).</summary>
    public event Action<IReadOnlyList<string>>? FoldersReady;

    public ActivationCoordinator(DispatcherQueue dispatcher)
    {
        _dispatcher = dispatcher;
        _timer = dispatcher.CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(DebounceMs);
        _timer.IsRepeating = false;
        _timer.Tick += OnTimerTick;
    }

    /// <summary>Добавляет папки; можно вызывать из любого потока.</summary>
    public void Enqueue(IReadOnlyList<string> folders)
    {
        if (folders.Count == 0)
        {
            return;
        }

        if (_dispatcher.HasThreadAccess)
        {
            EnqueueCore(folders);
        }
        else
        {
            _dispatcher.TryEnqueue(() => EnqueueCore(folders));
        }
    }

    private void EnqueueCore(IReadOnlyList<string> folders)
    {
        if (_pending.Count == 0)
        {
            _firstQueuedAt = DateTime.UtcNow;
        }

        foreach (var raw in folders)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            string full;
            try
            {
                full = FolderGuard.NormalizeFolderPath(raw);
            }
            catch
            {
                continue;
            }

            if (!_pending.Any(p => string.Equals(p, full, StringComparison.OrdinalIgnoreCase)))
            {
                _pending.Add(full);
            }
        }

        if (_pending.Count == 0)
        {
            return;
        }

        _lastEnqueueAt = DateTime.UtcNow;
        _timer.Stop();
        var elapsed = (_lastEnqueueAt - _firstQueuedAt).TotalMilliseconds;
        var remaining = Math.Max(0, MaxDelayMs - elapsed);
        var interval = Math.Min(DebounceMs, remaining);
        if (interval <= 0)
        {
            Flush();
            return;
        }

        _timer.Interval = TimeSpan.FromMilliseconds(Math.Max(20, interval));
        _timer.Start();
    }

    private void OnTimerTick(DispatcherQueueTimer sender, object args)
    {
        sender.Stop();

        // Если с первой папки прошло меньше MaxDelayMs, а новые папки продолжают приходить — ждём ещё немного.
        var elapsed = (DateTime.UtcNow - _firstQueuedAt).TotalMilliseconds;
        if (elapsed < MaxDelayMs && _lastEnqueueAt > _firstQueuedAt && (DateTime.UtcNow - _lastEnqueueAt).TotalMilliseconds < DebounceMs - 30)
        {
            var wait = Math.Min(DebounceMs, Math.Max(20, MaxDelayMs - elapsed));
            sender.Interval = TimeSpan.FromMilliseconds(wait);
            sender.Start();
            return;
        }

        Flush();
    }

    private DateTime _lastEnqueueAt;

    /// <summary>Немедленно отправляет накопленные папки получателю.</summary>
    public void Flush()
    {
        _timer.Stop();
        if (_pending.Count == 0)
        {
            return;
        }

        var batch = _pending.ToList();
        _pending.Clear();
        _firstQueuedAt = default;
        _lastEnqueueAt = default;
        FoldersReady?.Invoke(batch);
    }
}
