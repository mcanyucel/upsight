// SPDX-License-Identifier: GPL-3.0-or-later

namespace UPSight.App;

/// <summary>
/// Keeps one copy of the app per user session. A second copy asks the first to show its window
/// and then exits.
/// </summary>
/// <remarks>
/// A named mutex marks the first copy; a named event carries "show your window". Named events are
/// Windows only in .NET, so elsewhere a second copy just exits.
/// </remarks>
internal sealed class SingleInstance : IDisposable
{
    private readonly string _name;
    private Mutex? _mutex;
    private readonly EventWaitHandle? _show;
    private RegisteredWaitHandle? _listening;

    private SingleInstance(string name, Mutex mutex, bool isFirst, EventWaitHandle? show)
    {
        _name = name;
        _mutex = mutex;
        IsFirst = isFirst;
        _show = show;
    }

    /// <summary>True for the first copy, which should run; false for a later one, which should exit.</summary>
    public bool IsFirst { get; }

    /// <param name="name">Unique per app mode, such as "UPSight" or "UPSight.Mock".</param>
    public static SingleInstance Acquire(string name)
    {
        // "Local\" scopes the names to this user's session.
        var mutex = new Mutex(initiallyOwned: true, $"Local\\{name}", out bool createdNew);
        EventWaitHandle? show = OperatingSystem.IsWindows()
            ? new EventWaitHandle(false, EventResetMode.AutoReset, $"Local\\{name}.Show")
            : null;
        return new SingleInstance(name, mutex, createdNew, show);
    }

    /// <summary>Asks the first copy to show its window.</summary>
    public void ShowFirst() => _show?.Set();

    /// <summary>
    /// Calls <paramref name="onShow"/> each time a later copy asks. It runs on a thread-pool thread,
    /// so post to the UI thread from it.
    /// </summary>
    public void ListenForShow(Action onShow)
    {
        ArgumentNullException.ThrowIfNull(onShow);
        if (_show is null)
        {
            return;
        }

        _listening = ThreadPool.RegisterWaitForSingleObject(
            _show, (_, _) => onShow(), null, Timeout.Infinite, executeOnlyOnce: false);
    }

    /// <summary>
    /// Lets go of the mutex while the app closes for an update: the silent installer gives up when
    /// it finds the mutex. Call it on the thread that called <see cref="Acquire"/>.
    /// </summary>
    public void Release()
    {
        if (_mutex is { } mutex)
        {
            if (IsFirst)
            {
                mutex.ReleaseMutex();
            }

            mutex.Dispose();
            _mutex = null;
        }
    }

    /// <summary>
    /// Takes the mutex again after <see cref="Release"/>: the installer did not start, so the app
    /// stays open. Call it on the thread that called <see cref="Acquire"/>.
    /// </summary>
    public void Hold() => _mutex ??= new Mutex(initiallyOwned: true, $"Local\\{_name}", out _);

    /// <remarks>Call it on the thread that called <see cref="Acquire"/>: a mutex belongs to a thread.</remarks>
    public void Dispose()
    {
        _listening?.Unregister(null);
        Release();
        _show?.Dispose();
    }
}
