using Auralis.Core;

namespace Auralis.DeviceSetup;

internal static class ChannelRename
{
    internal static void Apply(DeviceReceipt receipt, ChannelEdit[] edits, IDriverLifecycleBackend driver,
        Func<IReadOnlyList<ChannelLabel>> read, Action<ChannelLabel, string> write, int attempts = 30)
    {
        if (receipt.TransactionState != "complete") throw new InvalidOperationException("Incomplete installation.");
        // Verify the whole receipt, hardware identities and current endpoint names before the first write.
        if (!Ready(DriverLifecycle.Read(receipt, driver))) throw new InvalidOperationException("Driver is not ready.");
        var labels = read();
        var plan = new List<(ChannelLabel Label, string Next, DeviceEntry Entry)>();
        foreach (var edit in edits)
        {
            edit.Validate();
            var role = edit.Role == VirtualDeviceRole.Input ? "input" : "bus";
            var device = receipt.Devices.Single(d => d.Role == role && d.Index == edit.Index);
            var label = labels.Single(x => x.Role == edit.Role && x.Index == edit.Index);
            if (label.Description != edit.Before || plan.Any(item => item.Entry == device))
                throw new InvalidOperationException("Duplicate or stale channel name.");
            if (edit.Before != edit.After) plan.Add((label, edit.After, device));
        }
        if (plan.Count == 0) return;
        var attempted = 0;
        try
        {
            foreach (var item in plan)
            {
                attempted++;
                write(item.Label, item.Next);
            }
            // A normal recovery intentionally skips healthy devices. Here each changed
            // instance needs one explicit DICS_PROPCHANGE even if it was already healthy.
            foreach (var item in plan)
            {
                driver.Restart(item.Entry);
                if (driver.RebootRequired) throw new InvalidOperationException("Windows requires a reboot.");
            }
            for (var i = 0; i < attempts; i++)
            {
                if (i > 0) Thread.Sleep(350);
                var status = DriverLifecycle.Read(receipt, driver);
                if (status.RebootRequired) throw new InvalidOperationException("Windows requires a reboot.");
                if (!Ready(status)) continue;
                try
                {
                    var current = read();
                    if (plan.All(item => current.Any(x => x.Role == item.Label.Role && x.Index == item.Label.Index &&
                        x.Description == item.Next && x.WindowsName.StartsWith(item.Next, StringComparison.Ordinal)))) return;
                }
                catch (Exception) when (i + 1 < attempts) { /* AudioEndpointBuilder is still publishing the endpoints. */ }
            }
            throw new InvalidOperationException("Windows did not confirm all changed names and started devices.");
        }
        catch (Exception error)
        {
            var errors = new List<Exception> { error };
            for (int i = attempted - 1; i >= 0; i--)
            {
                var item = plan[i];
                try
                {
                    var current = read().Single(x => x.Role == item.Label.Role && x.Index == item.Label.Index);
                    if (current.Description == item.Label.Description) continue;
                    if (current.Description != item.Next) throw new InvalidOperationException("Concurrent name change.");
                    write(current, item.Label.Description);
                }
                catch (Exception rollback) { errors.Add(rollback); }
            }
            if (errors.Count != 1) throw new AggregateException("Channel rename rollback incomplete.", errors);
            throw;
        }
    }

    private static bool Ready(DriverLifecycleStatus state) => state.AllStarted && !state.RebootRequired &&
        state.Devices.Count != 0 && state.Devices.All(x => x.Present && x.Started && x.ProblemCode == 0 && string.IsNullOrEmpty(x.Error));
}
