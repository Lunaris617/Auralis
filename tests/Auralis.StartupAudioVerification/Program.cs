using Auralis.App;

int passed = 0;
void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); passed++; }
async Task<(StartupAudioRecoveryResult Result, int Restarts, int Delays)> Scenario(
    int[] available, bool driverReady = true, bool reboot = false, int expected = 10,
    bool engineRunning = true, int stopAfter = int.MaxValue, bool observationFailure = false,
    bool restartFailure = false, int maxAttempts = 7)
{
    int observations = 0, restarts = 0, delays = 0;
    var result = await StartupAudioRecovery.RunAsync(
        () =>
        {
            int index = observations++;
            if (observationFailure && index == 0) throw new InvalidOperationException("Audio service initializing");
            return Task.FromResult(new StartupAudioState(driverReady, reboot, expected, available[Math.Min(index, available.Length - 1)]));
        },
        () => { restarts++; if (restartFailure) throw new InvalidOperationException("Open failed"); return Task.CompletedTask; },
        () => engineRunning, () => observations >= stopAfter,
        duration => { Check(duration == TimeSpan.FromMilliseconds(500), "Polling is paced at 500 ms"); delays++; return Task.CompletedTask; }, maxAttempts);
    return (result, restarts, delays);
}
var delayed = await Scenario([0, 5, 10, 10]);
Check(delayed.Result.Status == "ready" && delayed.Result.Polls == 4 && delayed.Restarts == 1, "Late endpoints cause exactly one reconnect after stable discovery");
var ready = await Scenario([10]);
Check(ready.Restarts == 1 && ready.Delays == 1, "Ready endpoints receive one settling interval and one reconnect");
var unstable = await Scenario([10, 2, 10, 10]);
Check(unstable.Result.Polls == 4 && unstable.Restarts == 1, "A disappearing endpoint resets the stability check");
var timeout = await Scenario([0]);
Check(timeout.Result.Status == "endpoints-timeout" && timeout.Restarts == 0 && timeout.Delays == 6, "Missing endpoints have a bounded wait and cannot repeatedly restart the engine");
var partial = await Scenario([9]);
Check(partial.Result.Status == "endpoints-timeout" && partial.Restarts == 0, "Partial endpoint discovery is not treated as ready");
var unavailable = await Scenario([10], driverReady: false);
Check(unavailable.Result.Status == "driver-unavailable" && unavailable.Restarts == 0, "A failed driver blocks engine reconnect");
var reboot = await Scenario([10], reboot: true);
Check(reboot.Result.Status == "reboot-required" && reboot.Restarts == 0, "A required Windows reboot blocks reconnect");
var appOnly = await Scenario([0], expected: 0);
Check(appOnly.Result.Status == "not-required" && appOnly.Delays == 0 && appOnly.Restarts == 0, "An app-only installation does not wait for virtual endpoints");
var closing = await Scenario([10], stopAfter: 0);
Check(closing.Result.Status == "cancelled" && closing.Restarts == 0, "An application already closing never observes or reconnects");
var stopped = await Scenario([0, 10], stopAfter: 2);
Check(stopped.Result.Status == "cancelled" && stopped.Restarts == 0, "A user stop during endpoint discovery cancels reconnect");
var transient = await Scenario([0, 10, 10], observationFailure: true);
Check(transient.Result.Status == "ready" && transient.Restarts == 1, "A transient audio enumeration error is retried");
var failedEngine = await Scenario([10], engineRunning: false);
Check(failedEngine.Result.Status == "engine-failed" && failedEngine.Restarts == 1, "An engine initialization failure is reported after one attempt");
var thrown = await Scenario([10], restartFailure: true);
Check(thrown.Result.Status == "engine-failed" && thrown.Result.Error == "Open failed" && thrown.Restarts == 1, "Reconnect exceptions are retained without another restart");
Console.WriteLine($"{passed} startup audio checks passed. No devices or real processes were opened.");
