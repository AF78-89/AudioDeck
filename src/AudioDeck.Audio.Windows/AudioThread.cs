using System.Collections.Concurrent;
using AudioDeck.Core.Diagnostics;

namespace AudioDeck.Audio.Windows;

/// <summary>
/// Dedicated MTA thread that owns every Core Audio COM object. Session notifications only
/// work reliably when registered from an MTA thread, and keeping all COM calls here means
/// the UI thread never blocks on the audio service.
/// Also runs a periodic tick (meter polling + housekeeping).
/// </summary>
internal sealed class AudioThread : IDisposable
{
    private readonly BlockingCollection<Action> _queue = new();

    // Pending one-shot timers must stay rooted until they fire, or the GC may collect them.
    private readonly ConcurrentDictionary<Timer, byte> _timers = new();
    private readonly Thread _thread;
    private readonly Action _tick;
    private readonly Func<int> _tickIntervalMs;
    private volatile bool _stopping;

    public AudioThread(Action tick, Func<int> tickIntervalMs)
    {
        _tick = tick;
        _tickIntervalMs = tickIntervalMs;
        _thread = new Thread(Run)
        {
            Name = "AudioDeck.Audio",
            IsBackground = true,
            Priority = ThreadPriority.AboveNormal,
        };
        _thread.SetApartmentState(ApartmentState.MTA);
        _thread.Start();
    }

    public bool IsCurrent => Thread.CurrentThread == _thread;

    public void Post(Action action)
    {
        if (!_stopping)
        {
            try
            {
                _queue.Add(action);
            }
            catch (InvalidOperationException)
            {
                // Completed during shutdown.
            }
        }
    }

    public void PostDelayed(TimeSpan delay, Action action)
    {
        Timer? timer = null;
        timer = new Timer(
            state =>
            {
                Post(action);
                if (timer is not null && _timers.TryRemove(timer, out _))
                {
                    timer.Dispose();
                }
            },
            null,
            Timeout.InfiniteTimeSpan,
            Timeout.InfiniteTimeSpan);
        _timers[timer] = 0;
        timer.Change(delay, Timeout.InfiniteTimeSpan);
    }

    private void Run()
    {
        var nextTick = Environment.TickCount64;
        while (true)
        {
            var interval = Math.Max(1, _tickIntervalMs());
            var wait = (int)Math.Clamp(nextTick - Environment.TickCount64, 0, interval);

            Action? action;
            try
            {
                if (!_queue.TryTake(out action, wait))
                {
                    action = null;
                }
            }
            catch (InvalidOperationException)
            {
                return; // CompleteAdding + empty.
            }

            if (action is not null)
            {
                Execute(action);
            }
            else if (_queue.IsCompleted)
            {
                return;
            }

            var now = Environment.TickCount64;
            if (now >= nextTick && !_stopping)
            {
                Execute(_tick);
                nextTick = now + interval;
            }
        }
    }

    private static void Execute(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            // A single failed COM call must never kill the audio thread.
            Log.Error("Audio thread action failed", ex);
        }
    }

    /// <summary>Runs <paramref name="shutdown"/> on the audio thread, then stops it.</summary>
    public void Stop(Action shutdown, TimeSpan timeout)
    {
        Post(shutdown);
        _stopping = true;
        _queue.CompleteAdding();
        if (!_thread.Join(timeout))
        {
            Log.Warn("Audio thread did not stop in time.");
        }
    }

    public void Dispose()
    {
        foreach (var timer in _timers.Keys)
        {
            timer.Dispose();
        }

        _timers.Clear();
        _queue.Dispose();
    }
}
