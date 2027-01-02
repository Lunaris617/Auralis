using System.Text.Json;
using Auralis.Core;

namespace Auralis.DeviceSetup;

internal sealed class ChannelNameHistory
{
    public int SchemaVersion { get; set; } = 1;
    public bool Pending { get; set; }
    public List<SavedChannelName> Names { get; set; } = [];
}

internal sealed record SavedChannelName(VirtualDeviceRole Role, int Index, string Name);
internal sealed record ChannelNameCaptureResult(bool Captured, bool Pending, int Observed);
internal sealed record ChannelNameRestoreResult(int Restored, bool Pending, int Observed, bool RebootRequired = false);

/// <summary>Names are retained by role and number, independently of replaceable Windows endpoint IDs.</summary>
internal sealed class ChannelNamePreservation(string receiptPath)
{
    internal string HistoryPath => Path.Combine(Path.GetDirectoryName(Path.GetFullPath(receiptPath))!, "channel-names.json");
    private byte[]? original;

    internal bool Pending => Read().Pending;

    internal void MarkPending()
    {
        var state = Read();
        if (original is null) return;
        state.Pending = true;
        Save(state);
    }

    internal ChannelNameCaptureResult Capture(DeviceReceipt receipt, Func<IReadOnlyList<ChannelLabel>> read, bool devicesReady = true)
    {
        Program.ValidateReceipt(receipt);
        var state = Read();
        // Complete the read and validation before changing a previously valid backup.
        var labels = ValidateLabels(receipt, read());
        foreach (var label in labels)
        {
            var saved = Find(state, label);
            if (IsDefault(label))
            {
                // A pending default can be a reset caused by an interrupted update.
                if (!state.Pending && devicesReady && labels.Count == receipt.Devices.Count && saved is not null) state.Names.Remove(saved);
            }
            else Put(state, label);
        }
        state.Pending = true;
        Save(state);
        return new(true, true, labels.Count);
    }

    internal void RecordSuccessfulEdits(DeviceReceipt receipt, ChannelEdit[] edits, Func<IReadOnlyList<ChannelLabel>> read)
    {
        var state = Read();
        var labels = ValidateLabels(receipt, read());
        foreach (var edit in edits)
        {
            var label = labels.Single(x => x.Role == edit.Role && x.Index == edit.Index);
            if (label.Description != edit.After) throw new InvalidOperationException("The successful channel name changed before it could be saved.");
            var previous = Find(state, label);
            if (IsDefault(label)) { if (previous is not null) state.Names.Remove(previous); }
            else Put(state, label);
        }
        Save(state);
    }

    internal ChannelNameRestoreResult Restore(DeviceReceipt receipt, IDriverLifecycleBackend driver,
        Func<IReadOnlyList<ChannelLabel>> read, Action<ChannelLabel, string> write, int attempts = 30, Action? wait = null)
    {
        Program.ValidateReceipt(receipt);
        var state = Read();
        if (!state.Pending) return new(0, false, 0);
        wait ??= () => Thread.Sleep(350);
        IReadOnlyList<ChannelLabel>? labels = null;
        for (int attempt = 0; attempt < attempts; attempt++)
        {
            if (attempt > 0) wait();
            var status = DriverLifecycle.Read(receipt, driver);
            if (status.RebootRequired) throw new InvalidOperationException("Windows requires a reboot. Saved channel names remain pending.");
            if (!Ready(status)) continue;
            try
            {
                var current = ValidateLabels(receipt, read());
                if (current.Count == receipt.Devices.Count) { labels = current; break; }
            }
            catch (Exception) when (attempt + 1 < attempts) { /* EndpointBuilder can lag behind PnP. */ }
        }
        if (labels is null) throw new InvalidOperationException("Auralis endpoints are not ready. Saved channel names remain pending; retry after the devices are ready.");
        int restored = 0;
        foreach (var label in labels)
        {
            var saved = Find(state, label);
            if (saved is null || saved.Name == label.Description) continue;
            // A non-default name is a newer system edit and must win over the backup.
            if (!IsDefault(label)) { Put(state, label); continue; }
            write(label, saved.Name);
            restored++;
        }
        var verified = ValidateLabels(receipt, read());
        if (verified.Count != receipt.Devices.Count) throw new InvalidOperationException("An endpoint disappeared while verifying restored names. Saved names remain pending.");
        foreach (var label in verified)
        {
            var saved = Find(state, label);
            if (saved is not null && IsDefault(label) && saved.Name != label.Description)
                throw new InvalidOperationException("Windows did not confirm a restored name. Saved names remain pending.");
            if (!IsDefault(label)) Put(state, label);
        }
        state.Pending = false;
        Save(state);
        return new(restored, false, verified.Count);
    }

    internal static bool IsDefault(ChannelLabel label) => label.Description == label.DefaultDescription ||
        label.Description == "SinkDescription Sample" ||
        (VirtualDeviceNaming.TryParse(label.Description, out var role, out int index) &&
         role == label.Role && index == label.Index && !label.Description.Contains('(') && !label.Description.Contains('（'));

    private static bool Ready(DriverLifecycleStatus state) => state.AllStarted && !state.RebootRequired &&
        state.Devices.Count > 0 && state.Devices.All(x => x.Present && x.Started && x.ProblemCode == 0 && string.IsNullOrEmpty(x.Error));
    private static SavedChannelName? Find(ChannelNameHistory state, ChannelLabel label) =>
        state.Names.SingleOrDefault(x => x.Role == label.Role && x.Index == label.Index);
    private static void Put(ChannelNameHistory state, ChannelLabel label)
    {
        var old = Find(state, label);
        if (old is not null) state.Names.Remove(old);
        state.Names.Add(new(label.Role, label.Index, label.Description));
    }

    private static IReadOnlyList<ChannelLabel> ValidateLabels(DeviceReceipt receipt, IReadOnlyList<ChannelLabel> labels)
    {
        if (labels is null || labels.Count > 20 || labels.DistinctBy(x => (x.Role, x.Index)).Count() != labels.Count)
            throw new InvalidDataException("Duplicate or invalid Auralis endpoint names.");
        foreach (var label in labels)
        {
            _ = VirtualDeviceNaming.GetName(label.Role, label.Index);
            if (!receipt.Devices.Any(x => x.Role == (label.Role == VirtualDeviceRole.Input ? "input" : "bus") && x.Index == label.Index))
                throw new InvalidDataException("Auralis endpoint is outside the installed receipt.");
            ValidateName(label.Description);
        }
        return labels;
    }

    private static void ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 255 || name.Any(char.IsControl))
            throw new InvalidDataException("Invalid saved Windows channel name.");
    }

    private ChannelNameHistory Read()
    {
        AssertSafePath();
        if (!File.Exists(HistoryPath)) { original = null; return new(); }
        if (new FileInfo(HistoryPath).Length > 131072) throw new InvalidDataException("Channel name history is too large; it was preserved.");
        original = File.ReadAllBytes(HistoryPath);
        var state = JsonSerializer.Deserialize<ChannelNameHistory>(original, Program.JsonOptions)
            ?? throw new InvalidDataException("Channel name history is empty; it was preserved.");
        Validate(state);
        return state;
    }

    private static void Validate(ChannelNameHistory state)
    {
        if (state.SchemaVersion != 1 || state.Names is null || state.Names.Count > 20 ||
            state.Names.Any(x => x is null) || state.Names.DistinctBy(x => (x.Role, x.Index)).Count() != state.Names.Count)
            throw new InvalidDataException("Unrecognized channel name history; it was preserved.");
        foreach (var name in state.Names) { _ = VirtualDeviceNaming.GetName(name.Role, name.Index); ValidateName(name.Name); }
    }

    private void Save(ChannelNameHistory state)
    {
        Validate(state);
        AssertSafePath();
        var current = File.Exists(HistoryPath) ? File.ReadAllBytes(HistoryPath) : null;
        if (original is null ? current is not null : current is null || !original.AsSpan().SequenceEqual(current))
            throw new IOException("Channel name history changed concurrently. The existing file was preserved.");
        string temporary = HistoryPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, state, Program.JsonOptions);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, HistoryPath, overwrite: original is not null);
            original = File.ReadAllBytes(HistoryPath);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private void AssertSafePath()
    {
        for (string? path = HistoryPath; path is not null; path = Path.GetDirectoryName(path))
            if ((File.Exists(path) || Directory.Exists(path)) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Channel name history cannot use a reparse point.");
    }
}
