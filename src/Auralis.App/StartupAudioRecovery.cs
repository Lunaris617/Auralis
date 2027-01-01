namespace Auralis.App;

internal readonly record struct StartupAudioState(bool DriverReady, bool RebootRequired, int ExpectedEndpoints, int AvailableEndpoints);
internal sealed record StartupAudioRecoveryResult(string Status, int Polls, bool RestartAttempted, string? Error = null);

internal static class StartupAudioRecovery
{
    internal static async Task<StartupAudioRecoveryResult> RunAsync(
        Func<Task<StartupAudioState>> observe, Func<Task> restart, Func<bool> engineRunning,
        Func<bool> shouldStop, Func<TimeSpan, Task>? delay = null, int maxAttempts = 61)
    {
        ArgumentNullException.ThrowIfNull(observe); ArgumentNullException.ThrowIfNull(restart);
        ArgumentNullException.ThrowIfNull(engineRunning); ArgumentNullException.ThrowIfNull(shouldStop);
        if (maxAttempts < 2) throw new ArgumentOutOfRangeException(nameof(maxAttempts));
        delay ??= duration => Task.Delay(duration);
        int stable = 0;
        string? lastError = null;
        for (int attempt = 1; attempt <= maxAttempts; attempt++)
        {
            if (shouldStop()) return new("cancelled", attempt - 1, false);
            StartupAudioState state;
            try { state = await observe(); lastError = null; }
            catch (Exception error)
            {
                stable = 0; lastError = error.Message;
                if (attempt < maxAttempts) await delay(TimeSpan.FromMilliseconds(500));
                continue;
            }
            if (shouldStop()) return new("cancelled", attempt, false);
            if (state.RebootRequired) return new("reboot-required", attempt, false);
            if (!state.DriverReady) return new("driver-unavailable", attempt, false);
            if (state.ExpectedEndpoints == 0) return new("not-required", attempt, false);
            stable = state.AvailableEndpoints >= state.ExpectedEndpoints ? stable + 1 : 0;
            if (stable >= 2)
            {
                if (shouldStop()) return new("cancelled", attempt, false);
                try
                {
                    await restart();
                    return new(engineRunning() ? "ready" : "engine-failed", attempt, true);
                }
                catch (Exception error) { return new("engine-failed", attempt, true, error.Message); }
            }
            if (attempt < maxAttempts) await delay(TimeSpan.FromMilliseconds(500));
        }
        return new("endpoints-timeout", maxAttempts, false, lastError);
    }
}
