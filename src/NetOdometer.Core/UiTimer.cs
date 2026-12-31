namespace NetOdometer.Core;

/// <summary>A repeating timer that ticks on the thread it was made on, for any UI toolkit.</summary>
internal sealed class UiTimer : IDisposable
{
    private readonly Timer _timer;
    private TimeSpan _interval;
    private bool _running;

    public UiTimer(TimeSpan interval, SynchronizationContext? ui, Action tick)
    {
        _interval = interval;
        // Without the caller's context, which would carry the language in use when the timer was made into every tick.
        using (ExecutionContext.SuppressFlow()) _timer = new Timer(_ =>
        {
            // The timer may have been stopped while a tick was on its way.
            if (ui is null) { if (_running) tick(); }
            else ui.Post(_ => { if (_running) tick(); }, null);
        });
    }

    public TimeSpan Interval { get => _interval; set { _interval = value; if (_running) Start(); } }
    public void Start() { _running = true; _timer.Change(_interval, _interval); }
    public void Stop() { _running = false; _timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan); }
    public void Dispose() => _timer.Dispose();
}
