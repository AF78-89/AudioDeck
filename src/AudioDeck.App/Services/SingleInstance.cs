using System.Windows;
using AudioDeck.Core.Diagnostics;

namespace AudioDeck.App.Services;

/// <summary>
/// Only one AudioDeck per user session. Launching it again (shortcut, Start menu) brings the running
/// instance to the front instead of starting a second engine that would fight over hotkeys.
/// </summary>
public static class SingleInstance
{
    private const string MutexName = @"Local\AudioDeck.SingleInstance.v1";
    private const string EventName = @"Local\AudioDeck.Activate.v1";
    private static Mutex? _mutex;
    private static EventWaitHandle? _activate;

    public static bool TryAcquire()
    {
        _mutex = new Mutex(initiallyOwned: true, MutexName, out var createdNew);
        if (!createdNew)
        {
            _mutex.Dispose();
            _mutex = null;
            return false;
        }

        _activate = new EventWaitHandle(false, EventResetMode.AutoReset, EventName);
        return true;
    }

    /// <summary>Asks the running instance to show its window.</summary>
    public static void SignalExisting()
    {
        try
        {
            using var handle = EventWaitHandle.OpenExisting(EventName);
            handle.Set();
        }
        catch (WaitHandleCannotBeOpenedException)
        {
            // The other instance is still starting or just exited.
        }
    }

    public static void ListenForActivation(Action onActivate)
    {
        if (_activate is null)
        {
            return;
        }

        var thread = new Thread(() =>
        {
            while (_activate?.WaitOne() == true)
            {
                Application.Current?.Dispatcher.InvokeAsync(onActivate);
            }
        })
        {
            IsBackground = true,
            Name = "AudioDeck.SingleInstance",
        };
        thread.Start();
    }

    /// <summary>Releases the lock early (restart after importing settings).</summary>
    public static void Release()
    {
        try
        {
            _mutex?.ReleaseMutex();
        }
        catch (ApplicationException ex)
        {
            Log.Warn($"Mutex release failed: {ex.Message}");
        }

        _mutex?.Dispose();
        _mutex = null;
    }
}
