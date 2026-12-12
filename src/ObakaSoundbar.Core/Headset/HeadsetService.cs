namespace ObakaSoundbar.Core.Headset;

/// <summary>
/// Polls the battery sources (SteelSeries HID first, then Bluetooth) every <see cref="Interval"/>
/// on a background task and reports changes. The first source that answers wins.
/// </summary>
public sealed class HeadsetService : IDisposable
{
    readonly IBatteryProvider[] providers = [new SteelSeriesHidProvider(), new BluetoothBatteryProvider()];
    readonly CancellationTokenSource stop = new();
    readonly SemaphoreSlim wake = new(0);
    string? lastRaw;

    public HeadsetState? Current { get; private set; }
    public TimeSpan Interval { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Raised on a background thread when battery, charging or connection change.</summary>
    public event Action<HeadsetState?>? Updated;
    /// <summary>Diagnostics: raw status bytes when they change, and errors.</summary>
    public event Action<string>? Log;

    public void Start() => _ = Task.Run(LoopAsync);

    public void RefreshNow() => wake.Release();

    async Task LoopAsync()
    {
        while (!stop.IsCancellationRequested)
        {
            var state = await ReadAsync();
            if (state?.Raw != lastRaw)
            {
                lastRaw = state?.Raw;
                if (state?.Raw != null) Log?.Invoke($"Headset-Rohdaten {state.Raw} → {Describe(state)}");
            }
            if (!Equals(Strip(state), Strip(Current)))
            {
                Current = state;
                Updated?.Invoke(state);
            }
            try { await wake.WaitAsync(Interval, stop.Token); }
            catch (OperationCanceledException) { return; }
        }
    }

    async Task<HeadsetState?> ReadAsync()
    {
        foreach (var provider in providers)
        {
            try
            {
                if (await provider.ReadAsync(stop.Token) is { } state) return state;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { Log?.Invoke($"{provider.Name}: {ex.Message}"); }
        }
        return null;
    }

    static HeadsetState? Strip(HeadsetState? s) => s == null ? null : s with { Raw = null };

    public static string Describe(HeadsetState? s) => s switch
    {
        null => "kein Headset",
        { Connected: false } => $"{s.Name} aus",
        { Charging: true } => $"{s.Name} {s.Battery} % lädt",
        _ => $"{s.Name} {s.Battery} %",
    };

    public void Dispose()
    {
        stop.Cancel();
        wake.Release();
    }
}
