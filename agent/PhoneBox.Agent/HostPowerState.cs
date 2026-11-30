namespace PhoneBox.Agent;

/// <summary>The host's last Windows power transition, available to paired phones on a short authenticated wait.</summary>
public sealed class HostPowerState
{
    internal const string Path = "/api/host-power";
    internal sealed record Snapshot(long Version, bool Sleeping);

    private readonly Lock _gate = new();
    private Snapshot _state = new(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), false);
    private TaskCompletionSource _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private TaskCompletionSource<bool>? _sent;
    private int _listeners;

    internal Task<bool> Report(bool sleeping)
    {
        lock (_gate)
        {
            if (_state.Sleeping == sleeping) return Task.FromResult(false);
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            _state = new(Math.Max(now, _state.Version + 1), sleeping);
            _sent?.TrySetResult(false);
            _sent = sleeping && _listeners != 0 ? new(TaskCreationOptions.RunContinuationsAsynchronously) : null;
            _changed.SetResult();
            _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
            return _sent?.Task ?? Task.FromResult(false);
        }
    }

    internal async Task ReplyAsync(long? since, HttpContext context)
    {
        Snapshot snapshot;
        Task next;
        lock (_gate)
        {
            _listeners++;
            snapshot = _state;
            next = _changed.Task;
        }
        try
        {
            if (since == snapshot.Version)
            {
                try { await next.WaitAsync(TimeSpan.FromSeconds(5), context.RequestAborted); }
                catch (TimeoutException) { }
                // A slow response may span both suspend and resume. Send the current value instead of stale sleep.
                lock (_gate) snapshot = _state;
            }
            await context.Response.WriteAsJsonAsync(snapshot, context.RequestAborted);
            await context.Response.Body.FlushAsync(context.RequestAborted);
            lock (_gate)
            {
                if (snapshot.Version == _state.Version) _sent?.TrySetResult(true);
            }
        }
        finally
        {
            lock (_gate) _listeners--;
        }
    }
}
