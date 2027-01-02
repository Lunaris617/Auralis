using System.Text.Json;
using Auralis.Core;

namespace Auralis.DeviceSetup;

internal static class ChannelNamePreservationVerification
{
    internal static void Run(Action<bool, string> check, Action<Action, string, string?> reject)
    {
        string folder = Path.Combine(Path.GetTempPath(), "Auralis.NameVerification-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string receiptPath = Path.Combine(folder, "driver-receipt.json");
            var history = new ChannelNamePreservation(receiptPath);
            check(!history.Pending, "A 1.2 installation with no name history has no pending recovery");
            var receipt = Program.CreatePlan(10, 10);
            receipt.TransactionState = "complete";
            var driver = new FakeDriver(receipt);
            ChannelLabel Label(DeviceEntry entry, string? name = null) => new(
                entry.Role == "input" ? VirtualDeviceRole.Input : VirtualDeviceRole.Bus, entry.Index,
                name ?? (entry.Role == "input" ? "播放" : "录音"),
                $"{name ?? (entry.Role == "input" ? "播放" : "录音")} ({entry.FriendlyName})");
            var labels = receipt.Devices.Select(entry => Label(entry, $"自定义 {entry.Role} {entry.Index} 🎧")).ToList();
            IReadOnlyList<ChannelLabel> Read() => labels.ToArray();
            int writes = 0;
            void Write(ChannelLabel expected, string value)
            {
                int index = labels.FindIndex(x => x.Role == expected.Role && x.Index == expected.Index);
                if (index < 0 || labels[index] != expected) throw new InvalidOperationException("Concurrent name edit fixture.");
                labels[index] = expected with { Description = value, WindowsName = $"{value} ({expected.AdapterName})" };
                writes++;
            }
            ChannelNameHistory State() => JsonSerializer.Deserialize<ChannelNameHistory>(File.ReadAllText(history.HistoryPath), Program.JsonOptions)!;
            var direct = ChannelLabel.FromWindowsProperties(VirtualDeviceRole.Input, 3, "播放", "QQ音乐", "Auralis Input 3");
            check(direct.Description == "QQ音乐" && direct.AdapterName == "Auralis Input 3",
                "Windows manual FriendlyName wins over stale DeviceDesc while interface identity remains exact");
            var composed = ChannelLabel.FromWindowsProperties(VirtualDeviceRole.Bus, 3, "录音", "聊天（Auralis Output 3）", "Auralis Output 3");
            check(composed.Description == "聊天" && composed.AdapterName == "Auralis Output 3",
                "Chinese Windows name parentheses keep the output role separate from equal-number input");
            reject(() => ChannelLabel.FromWindowsProperties(VirtualDeviceRole.Bus, 3, "录音", "聊天", "Auralis Input 3"),
                "A mismatched fixed Windows interface cannot redirect a name write", null);
            foreach (string name in new[] { "播放", "SinkDescription Sample", "Auralis Input 1", "Auralis Input 01", "虚拟输入 1" })
                check(ChannelNamePreservation.IsDefault(new(VirtualDeviceRole.Input, 1, name, name)), "Known released default recognized: " + name);
            check(!ChannelNamePreservation.IsDefault(new(VirtualDeviceRole.Input, 1, "Auralis Output 1", "Auralis Output 1")) &&
                !ChannelNamePreservation.IsDefault(new(VirtualDeviceRole.Input, 1, "播放音乐", "播放音乐")),
                "Default recognition preserves custom labels and opposite-role reserved text");

            var configuration = MixerConfiguration.CreateDefault(10, 10);
            for (int index = 0; index < 10; index++)
            {
                configuration.Outputs[index].BusAddress = $"B{index + 1}";
                configuration.Outputs[index].DeviceId = null;
            }
            var renamedDevices = receipt.Devices.Select(e => new AudioDeviceInfo("endpoint-" + e.Role + e.Index,
                "Windows 手动名字 " + e.Role + e.Index, e.Role == "bus", true, 48000, 2, false) { InterfaceName = e.FriendlyName }).ToArray();
            string configurationBefore = JsonSerializer.Serialize(configuration);
            var resolvedInputs = InputDeviceRouting.ResolveInputs(configuration, renamedDevices);
            var resolvedOutputs = OutputBusRouting.ResolveOutputs(configuration, renamedDevices);
            check(Enumerable.Range(1, 10).All(i => resolvedInputs[$"in-{i}"] == "endpoint-input" + i && resolvedOutputs[$"out-{i}"] == "endpoint-bus" + i),
                "Arbitrary Windows FriendlyNames preserve all ten input and ten output routes through fixed interface identities");
            check(JsonSerializer.Serialize(configuration) == configurationBefore && renamedDevices.All(d => d.Name.StartsWith("Windows 手动名字")),
                "Identity-based routing changes neither user profile bytes nor the real Windows display names");
            check(VirtualDeviceNaming.TryParseEndpointIdentity(null, "播放 (虚拟输入 1)", false, out var fallbackRole, out int fallbackIndex) &&
                fallbackRole == VirtualDeviceRole.Input && fallbackIndex == 1,
                "A temporarily missing interface property retains released display-name enumeration compatibility");
            check(!VirtualDeviceNaming.TryParseEndpointIdentity("USB Audio Device", "Auralis Input 1", false, out _, out _) &&
                !VirtualDeviceNaming.TryParseEndpointIdentity("Auralis Input 1", "QQ音乐", true, out _, out _),
                "An unrelated interface or wrong endpoint direction cannot masquerade as an Auralis cable");
            check(VirtualDeviceNaming.MatchesExpectedName(renamedDevices[0], "手动名字") &&
                VirtualDeviceNaming.MatchesExpectedName(renamedDevices[0], "Auralis Input 1"),
                "Custom display-name aliases and fixed virtual aliases both retain profile matching");

            var captured = history.Capture(receipt, Read);
            check(captured.Captured && captured.Pending && captured.Observed == 20 && history.Pending && State().Names.Count == 20,
                "First upgrade captures all twenty real names with distinct role and number keys");
            labels = receipt.Devices.Select(entry => Label(entry)).ToList();
            var restored = history.Restore(receipt, driver, Read, Write, attempts: 1);
            check(restored.Restored == 20 && !restored.Pending && writes == 20 && driver.Restarts.Count == 0,
                "Twenty reset endpoints restore after readiness without a second device reload");
            check(State().Names.All(x => labels.Any(l => l.Role == x.Role && l.Index == x.Index && l.Description == x.Name)),
                "Restored names retain role/index identity independently from endpoint IDs");
            int beforeWrites = writes;
            history.Restore(receipt, driver, Read, Write, attempts: 1);
            check(writes == beforeWrites && !history.Pending, "Completed name restoration is idempotent");

            var small = Program.CreatePlan(1, 1); small.TransactionState = "complete";
            labels = labels.Where(x => x.Index == 1).ToList();
            history.Capture(small, Read);
            history.Restore(small, new FakeDriver(small), Read, Write, attempts: 1);
            check(State().Names.Count == 20 && !history.Pending, "Shrinking channels keeps all retired names without permanent active recovery");
            history.Capture(small, Read);
            labels = receipt.Devices.Select(entry => Label(entry)).ToList();
            restored = history.Restore(receipt, driver, Read, Write, attempts: 1);
            check(restored.Restored == 20 && labels.Where(x => x.Index > 1).All(x => x.Description.StartsWith("自定义")),
                "Expanding restores retired input and output names by their original channel numbers");

            labels = receipt.Devices.Select(entry => Label(entry)).ToList();
            history.Capture(receipt, () => labels.Take(1).ToArray());
            check(State().Names.Count == 20, "A partial default endpoint snapshot cannot clear any valid custom-name backup");
            history.Restore(receipt, driver, Read, Write, attempts: 1);
            labels = receipt.Devices.Select(entry => Label(entry)).ToList();
            history.Capture(receipt, Read, devicesReady: false);
            check(State().Names.Count == 20, "Unhealthy driver defaults cannot erase a valid saved custom name");
            history.Restore(receipt, driver, Read, Write, attempts: 1);

            history.Capture(receipt, Read);
            labels[0] = labels[0] with { Description = "Windows newer manual name", WindowsName = "Windows newer manual name" };
            beforeWrites = writes;
            history.Restore(receipt, driver, Read, Write, attempts: 1);
            check(writes == beforeWrites && State().Names.Single(x => x.Role == VirtualDeviceRole.Input && x.Index == 1).Name == "Windows newer manual name",
                "A newer non-default system rename wins over the saved pre-update name");
            labels[0] = Label(receipt.Devices[0]);
            history.Capture(receipt, Read);
            check(!State().Names.Any(x => x.Role == VirtualDeviceRole.Input && x.Index == 1),
                "A system reset to defaults observed before the next update clears its old custom record");
            history.Restore(receipt, driver, Read, Write, attempts: 1);
            check(labels[0].Description == "播放", "Cleared names are never resurrected by subsequent restoration");

            var priorLabel = labels[1];
            labels[1] = priorLabel with { Description = "Software saved", WindowsName = "Software saved (Auralis Input 2)" };
            history.RecordSuccessfulEdits(receipt, [new(VirtualDeviceRole.Input, 2, priorLabel.Description, "Software saved")], Read);
            check(State().Names.Single(x => x.Role == VirtualDeviceRole.Input && x.Index == 2).Name == "Software saved",
                "A successful software edit immediately synchronizes persistent name history");
            labels[1] = Label(receipt.Devices[1], "Auralis Input 2");
            history.RecordSuccessfulEdits(receipt, [new(VirtualDeviceRole.Input, 2, "Software saved", "Auralis Input 2")], Read);
            check(!State().Names.Any(x => x.Role == VirtualDeviceRole.Input && x.Index == 2),
                "The software restore-default action removes the saved custom name");

            history.Capture(receipt, Read);
            byte[] prior = File.ReadAllBytes(history.HistoryPath);
            reject(() => history.Capture(receipt, () => throw new IOException("Read fixture failed")),
                "A failed Windows read cannot replace a valid backup", "Read fixture");
            check(prior.SequenceEqual(File.ReadAllBytes(history.HistoryPath)), "Failed capture preserves exact history bytes");
            reject(() => history.Capture(receipt, () => [labels[0] with { Description = "" }]),
                "An empty name cannot erase valid history", null);
            reject(() => history.Capture(receipt, () => [labels[0], labels[0]]), "Duplicate Windows endpoints are rejected before persistence", null);
            history.Capture(receipt, () => []);
            check(State().Names.Count == 18 && history.Pending, "Temporarily missing endpoints preserve all valid saved names");
            prior = File.ReadAllBytes(history.HistoryPath);
            reject(() => history.Restore(receipt, driver, () => labels.Take(1).ToArray(), Write, attempts: 1),
                "Partial endpoint publication remains pending instead of claiming successful recovery", "not ready");
            check(prior.SequenceEqual(File.ReadAllBytes(history.HistoryPath)), "Readiness failure leaves pending backup bytes intact");
            var reboot = new FakeDriver(receipt) { RebootRequired = true };
            reject(() => history.Restore(receipt, reboot, Read, Write, attempts: 1),
                "A current Windows restart requirement defers name restoration", "reboot");
            receipt.RebootRequired = true;
            history.Restore(receipt, driver, Read, Write, attempts: 1);
            check(!history.Pending, "A stale receipt reboot flag does not block restoration after Windows has restarted");

            history.Capture(receipt, Read);
            labels = receipt.Devices.Select(entry => Label(entry)).ToList();
            prior = File.ReadAllBytes(history.HistoryPath);
            int attemptWrites = 0;
            reject(() => history.Restore(receipt, driver, Read, (label, name) =>
            {
                if (++attemptWrites == 2) throw new IOException("Write fixture failed");
                Write(label, name);
            }, attempts: 1), "A partial name-write failure reports failure", "Write fixture");
            check(prior.SequenceEqual(File.ReadAllBytes(history.HistoryPath)) && history.Pending,
                "A partially restored batch retains the complete durable pending history");
            history.Restore(receipt, driver, Read, Write, attempts: 1);
            check(!history.Pending, "Retry after a partial write completes without undoing already restored names");
            history.MarkPending();
            check(history.Pending && State().Names.Count == 18,
                "A rollback rebind re-arms pending restoration without recapturing or deleting valid names");
            history.Restore(receipt, driver, Read, Write, attempts: 1);

            history.Capture(receipt, Read);
            var known = State().Names.First();
            var target = labels.Single(x => x.Role == known.Role && x.Index == known.Index);
            labels[labels.IndexOf(target)] = Label(receipt.Devices.Single(e => e.Role == (known.Role == VirtualDeviceRole.Input ? "input" : "bus") && e.Index == known.Index));
            prior = File.ReadAllBytes(history.HistoryPath);
            reject(() => history.Restore(receipt, driver, Read, (expected, value) =>
            {
                labels[labels.FindIndex(x => x.Role == expected.Role && x.Index == expected.Index)] = expected with { Description = "Concurrent user edit", WindowsName = "Concurrent user edit" };
                Write(expected, value);
            }, attempts: 1), "A concurrent Windows name edit rejects a stale restore write", "Concurrent");
            check(history.Pending && prior.SequenceEqual(File.ReadAllBytes(history.HistoryPath)),
                "A concurrent system edit cannot destroy the durable backup");
            history.Restore(receipt, driver, Read, Write, attempts: 1);
            check(State().Names.Any(x => x.Name == "Concurrent user edit"), "A retry adopts the newer concurrent name instead of overwriting it");

            history.Capture(receipt, Read);
            var beforeConcurrent = File.ReadAllBytes(history.HistoryPath);
            reject(() => history.Restore(receipt, driver, () =>
            {
                var newState = JsonSerializer.Deserialize<ChannelNameHistory>(beforeConcurrent, Program.JsonOptions)!;
                newState.Names[0] = newState.Names[0] with { Name = "Concurrent saved record" };
                File.WriteAllText(history.HistoryPath, JsonSerializer.Serialize(newState, Program.JsonOptions));
                return Read();
            }, Write, attempts: 1), "A concurrent persistent history update blocks stale backup replacement", "concurrently");
            check(State().Names[0].Name == "Concurrent saved record" && history.Pending,
                "Concurrent durable name history remains intact and pending");

            File.WriteAllText(history.HistoryPath, "{broken");
            prior = File.ReadAllBytes(history.HistoryPath);
            reject(() => history.Capture(receipt, Read), "Corrupt name history is reported and preserved for recovery", null);
            check(prior.SequenceEqual(File.ReadAllBytes(history.HistoryPath)), "Malformed JSON is never silently replaced by an empty history");

            var twenty = new FakeDriver(receipt);
            var result = DriverLifecycle.Reload(receipt, twenty);
            check(result.AllStarted && twenty.Restarts.Count == 20 && twenty.Restarts.Distinct().Count() == 20 && result.Devices.All(x => x.RestartAttempted),
                "One update reload covers all twenty healthy receipt nodes once each");
            check(receipt.Devices.All(x => twenty.Events.IndexOf("verify:" + x.InstanceId) < twenty.Events.IndexOf("restart:" + receipt.Devices[0].InstanceId)),
                "Update reload verifies every identity before changing any node");
            var beforeReboot = new FakeDriver(receipt) { RebootRequired = true };
            result = DriverLifecycle.Reload(receipt, beforeReboot);
            check(result.RebootRequired && beforeReboot.Restarts.Count == 0, "An existing restart requirement skips the entire online reload");
            var duringReboot = new FakeDriver(receipt);
            duringReboot.OnRestart = _ => duringReboot.RebootRequired = true;
            result = DriverLifecycle.Reload(receipt, duringReboot);
            check(result.RebootRequired && duringReboot.Restarts.Count == 1,
                "A restart requirement raised during reload stops all remaining restart requests");
            var problemReboot = new FakeDriver(receipt) { ProblemAfterRestart = 14 };
            result = DriverLifecycle.Reload(receipt, problemReboot);
            check(result.RebootRequired && problemReboot.Restarts.Count == 1,
                "A new Code 14 status stops remaining reloads even before a native reboot flag is seen");
            var stoppedReload = new FakeDriver(receipt) { ProblemAfterRestart = 31 };
            result = DriverLifecycle.Reload(receipt, stoppedReload);
            check(!result.AllStarted && stoppedReload.Restarts.Count == 1,
                "An unstarted post-reload device fails the batch and stops further reloads");
            var failedReload = new FakeDriver(receipt) { OnRestart = _ => throw new IOException("reload fixture") };
            result = DriverLifecycle.Reload(receipt, failedReload);
            check(!result.AllStarted && failedReload.Restarts.Count == 1 && result.Devices[0].Error!.Contains("reload fixture"),
                "A reload failure reports its native failure and never repeats the batch");
            var mismatch = new FakeDriver(receipt) { RejectIdentity = receipt.Devices[^1].InstanceId };
            reject(() => DriverLifecycle.Reload(receipt, mismatch), "A foreign final device blocks the whole forced reload", "identity");
            check(mismatch.Restarts.Count == 0, "Foreign ownership cannot leave an earlier device reloaded");
            var journal = new DeviceUpdateRecovery
            {
                State = "bound", PreviousReceipt = receipt, TargetReceipt = receipt,
                NewInfPath = @"C:\Auralis\driver\AuralisCable.inf", PreviousInfPath = @"C:\Auralis.Backup-fixture\driver\AuralisCable.inf"
            };
            Program.AssertMaintenanceJournal(receipt, journal);
            check(true, "A bound update permits final reload and names only with its exact target receipt");
            journal.State = "prepared";
            reject(() => Program.AssertMaintenanceJournal(receipt, journal), "An interrupted unbound update cannot start maintenance", null);
            journal.State = "bound";
            reject(() => Program.AssertMaintenanceJournal(small, journal), "A stale update target cannot authorize unrelated channel maintenance", null);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    private sealed class FakeDriver : IDriverLifecycleBackend
    {
        internal readonly List<string> Restarts = [];
        internal readonly List<string> Events = [];
        internal Action<DeviceEntry>? OnRestart;
        internal string? RejectIdentity;
        internal uint ProblemAfterRestart;
        public bool RebootRequired { get; set; }
        internal FakeDriver(DeviceReceipt receipt) { }
        public void VerifyIdentity(DeviceEntry entry)
        {
            Events.Add("verify:" + entry.InstanceId);
            if (entry.InstanceId == RejectIdentity) throw new InvalidOperationException("foreign identity fixture");
        }
        public DriverDeviceStatus ReadStatus(DeviceEntry entry) => ProblemAfterRestart != 0 && Restarts.Contains(entry.InstanceId)
            ? new(entry.InstanceId, true, false, ProblemAfterRestart, 0x400, "Problem fixture")
            : new(entry.InstanceId, true, true, 0, 8);
        public void Restart(DeviceEntry entry)
        {
            Events.Add("restart:" + entry.InstanceId);
            Restarts.Add(entry.InstanceId);
            OnRestart?.Invoke(entry);
        }
    }
}
