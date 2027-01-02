using Auralis.Core;

namespace Auralis.DeviceSetup;

internal static class ChannelRenameVerification
{
    internal static void Run(Action<bool, string> check, Action<Action, string, string?> reject)
    {
        var receipt = Program.CreatePlan(2, 2);
        receipt.TransactionState = "complete";
        ChannelLabel[] initial = [new(VirtualDeviceRole.Input, 1, "播放", "播放 (虚拟输入 1)"),
            new(VirtualDeviceRole.Bus, 2, "录音", "录音 (虚拟总线 2)")];
        ChannelEdit a = new(VirtualDeviceRole.Input, 1, "播放", "游戏 + 语音 🎧");
        ChannelEdit b = new(VirtualDeviceRole.Bus, 2, "录音", "直播");
        var edits = ChannelEdit.Decode(ChannelEdit.Encode([a, b]));
        check(edits.SequenceEqual([a, b]), "Unicode names round-trip across elevation");
        check(initial.All(l => l.DescriptionFor(l.DisplayName) == l.DefaultDescription && l.DisplayName == l.DefaultName && l.DescriptionFor(l.DefaultName, true) == l.DefaultName),
            "Untouched channel names resolve to the original endpoint descriptions");
        reject(() => ChannelEdit.Decode(ChannelEdit.Encode([a, a])), "Duplicate channel IDs rejected", null);
        reject(() => ChannelEdit.Encode([a with { Index = 11 }]), "Out of range channel rejected", null);
        reject(() => ChannelEdit.Encode([a with { After = " " }]), "Empty channel name rejected", null);
        reject(() => ChannelEdit.Encode([a with { After = "虚拟总线 2" }]), "Other channel's reserved name rejected", null);
        reject(() => ChannelEdit.Encode([a with { After = new string('a', 49) }]), "Excessive name rejected", null);
        var backend = new Fake();
        var labels = initial.ToArray();
        var changes = 0;
        void Write(ChannelLabel old, string next)
        {
            changes++;
            labels[Array.IndexOf(labels, old)] = old with { Description = next, WindowsName = $"{next} ({old.AdapterName})" };
        }
        void Apply(params ChannelEdit[] items) => ChannelRename.Apply(receipt, items, backend, () => labels, Write, 1);
        Apply(a with { After = a.Before });
        check(changes == 0 && backend.Reloads.Count == 0, "No edit produces no writes or reloads");
        reject(() => Apply(a, b with { Before = "其他" }), "Stale endpoint data checked before any write", null);
        reject(() => Apply(a, b with { Index = 3 }), "Cannot rename channels beyond the installed count", null);
        backend.Mismatch = true;
        reject(() => Apply(a), "Identity mismatch blocks the entire batch", null);
        backend.Mismatch = false;
        check(changes == 0 && backend.Reloads.Count == 0, "Preflight failures leave every name untouched");
        Apply(edits);
        check(backend.Reloads.SequenceEqual([receipt.Devices[0], receipt.Devices[3]]) && changes == 2,
            "Healthy edited devices reload exactly once, untouched devices stay up");
        check(VirtualDeviceNaming.MatchesExpectedName(labels[0].WindowsName, "虚拟输入 1") &&
            VirtualDeviceNaming.MatchesExpectedName(labels[1].WindowsName, "虚拟总线 2"), "Both custom labels retain routing aliases");
        Apply(a with { Before = a.After, After = a.Before }, b with { Before = b.After, After = b.Before });
        check(labels.SequenceEqual(initial), "Restore defaults reloads original labels");
        backend.FailOn = "bus";
        reject(() => Apply(edits), "Partial restart failure reported", null);
        check(labels.SequenceEqual(initial), "A second device restart failure rolls both labels back");
        backend.FailOn = null;
        backend.RequiresReboot = true;
        reject(() => Apply(edits), "A pending reboot interrupts a batch", null);
        check(labels.SequenceEqual(initial), "Pending reboot never reports successful names");
    }

    private sealed class Fake : IDriverLifecycleBackend
    {
        public List<DeviceEntry> Reloads { get; } = [];
        public bool Mismatch, RequiresReboot;
        public string? FailOn;
        public bool RebootRequired { get; private set; }
        public void VerifyIdentity(DeviceEntry entry) { if (Mismatch && entry.Role == "bus") throw new InvalidOperationException(); }
        public DriverDeviceStatus ReadStatus(DeviceEntry e) => new(e.InstanceId, true, true, 0, 8);
        public void Restart(DeviceEntry entry)
        {
            Reloads.Add(entry);
            RebootRequired = RequiresReboot;
            if (entry.Role == FailOn) throw new InvalidOperationException();
        }
    }
}
