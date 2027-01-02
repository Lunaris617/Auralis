using System.Runtime.InteropServices;
using System.Text.Json;

namespace Auralis.Core;

public sealed record ChannelLabel(VirtualDeviceRole Role, int Index, string Description, string WindowsName)
{
    public string DefaultName => VirtualDeviceNaming.GetName(Role, Index);
    public string DefaultDescription => Role == VirtualDeviceRole.Input ? "播放" : "录音";
    public string AdapterName
    {
        get
        {
            int start = WindowsName.LastIndexOfAny(['(', '（']);
            return start < 0 ? WindowsName : WindowsName[(start + 1)..^1];
        }
    }
    public bool LegacyDefault => Description == DefaultDescription && AdapterName != DefaultName;
    public string DisplayName => Description == DefaultDescription ? DefaultName : Description;
    public string DescriptionFor(string text, bool reset = false) => !reset && text.Trim() == DisplayName ? Description :
        text.Trim() == AdapterName && AdapterName == DefaultName ? DefaultDescription : text.Trim();
}

// Only a role, number and the expected old/new endpoint descriptions cross the elevation boundary.
public sealed record ChannelEdit(VirtualDeviceRole Role, int Index, string Before, string After)
{
    public void Validate()
    {
        string standard = VirtualDeviceNaming.GetName(Role, Index);
        if (string.IsNullOrWhiteSpace(Before) || Before.Length > 255 || Before.Any(char.IsControl) ||
            string.IsNullOrWhiteSpace(After) || After.Length > 48 || After != After.Trim() || After.Any(char.IsControl))
            throw new ArgumentException($"{standard} 的名称应为 1 到 48 个字符，不能包含控制字符。");
        if (VirtualDeviceNaming.TryParse(After, out var role, out var index) && (role != Role || index != Index))
            throw new ArgumentException($"{standard} 不能使用其他通道的保留名称。");
    }

    public static string Encode(ChannelEdit[] edits)
    {
        foreach (var edit in edits) edit.Validate();
        var data = Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(edits));
        if (data.Length > 24576) throw new ArgumentException("名称数据过长，请分批修改。");
        return data;
    }

    public static ChannelEdit[] Decode(string data)
    {
        if (string.IsNullOrEmpty(data) || data.Length > 24576) throw new ArgumentException("无效的名称数据。");
        var edits = JsonSerializer.Deserialize<ChannelEdit[]>(Convert.FromBase64String(data));
        if (edits is not { Length: >= 1 and <= 20 } || edits.Any(e => e is null) ||
            edits.DistinctBy(e => (e.Role, e.Index)).Count() != edits.Length) throw new ArgumentException("无效或重复的通道。");
        foreach (var edit in edits) edit.Validate();
        return edits;
    }
}

public static class WindowsChannelLabels
{
    // Edit only the endpoint description. Windows composes the friendly name from this
    // and the fixed KS interface name. Never change the adapter, IDs, INF or receipt.
    private static readonly PropertyKey DescriptionKey = new(new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 2);
    private static readonly PropertyKey InterfaceKey = new(new Guid("026E516E-B814-414B-83CD-856D6FEF4822"), 2);

    public static IReadOnlyList<ChannelLabel> Read() => Visit(null);

    public static void Write(ChannelLabel expected, string description)
    {
        if (string.IsNullOrWhiteSpace(description) || description.Length > 255 || description.Any(char.IsControl))
            throw new ArgumentException("无效的 Windows 端点名称。");
        Visit((expected, description));
    }

    private static List<ChannelLabel> Visit((ChannelLabel Expected, string Value)? edit)
    {
        bool owns = WasapiNative.InitializeCom();
        IMMDeviceEnumerator? enumerator = null;
        var result = new List<ChannelLabel>();
        var ids = new Dictionary<(VirtualDeviceRole, int), string>();
        try
        {
            enumerator = WasapiNative.CreateEnumerator();
            for (int flow = 0; flow < 2; flow++)
            {
                WasapiNative.Check(enumerator.EnumAudioEndpoints(flow, WasapiNative.DeviceStateActive, out var devices), "枚举端点");
                try
                {
                    WasapiNative.Check(devices.GetCount(out uint count), "读取端点数量");
                    for (uint i = 0; i < count; i++)
                    {
                        WasapiNative.Check(devices.Item(i, out var device), "读取音频端点");
                        try
                        {
                            var label = Identify(device, flow);
                            if (label is null) continue;
                            WasapiNative.Check(device.GetId(out string id), "读取端点 ID");
                            if (!ids.TryAdd((label.Role, label.Index), id))
                                throw new InvalidOperationException($"{label.DefaultName} 对应多个端点，无法确定目标。");
                            result.Add(label);
                        }
                        finally { WasapiNative.Release(device); }
                    }
                }
                finally { WasapiNative.Release(devices); }
            }
            if (edit is { } request)
            {
                var expected = request.Expected;
                if (!ids.TryGetValue((expected.Role, expected.Index), out string? id))
                    throw new InvalidOperationException($"{expected.DefaultName} 不可用。");
                WasapiNative.Check(enumerator.GetDevice(id, out var device), "重新定位端点");
                try
                {
                    if (Identify(device, expected.Role == VirtualDeviceRole.Input ? 0 : 1) != expected)
                        throw new InvalidOperationException("端点已变化，请刷新后再试。");
                    WasapiNative.Check(device.OpenPropertyStore(2, out var store), "打开端点名称属性");
                    try
                    {
                        var key = DescriptionKey;
                        var value = new PropVariant { Type = 31, Pointer = Marshal.StringToCoTaskMemUni(request.Value) };
                        try
                        {
                            WasapiNative.Check(store.SetValue(ref key, ref value), "设置端点名称");
                            WasapiNative.Check(store.Commit(), "保存端点名称");
                        }
                        finally { WasapiNative.PropVariantClear(ref value); }
                    }
                    finally { WasapiNative.Release(store); }
                }
                finally { WasapiNative.Release(device); }
            }
            return result;
        }
        finally
        {
            WasapiNative.Release(enumerator);
            if (owns) WasapiNative.CoUninitialize();
        }
    }

    private static ChannelLabel? Identify(IMMDevice device, int flow)
    {
        if (device.OpenPropertyStore(0, out var store) < 0) return null;
        try
        {
            string Read(PropertyKey key)
            {
                if (store.GetValue(ref key, out var value) < 0) return "";
                try { return value.Type == 31 ? Marshal.PtrToStringUni(value.Pointer) ?? "" : ""; }
                finally { WasapiNative.PropVariantClear(ref value); }
            }
            if (!VirtualDeviceNaming.TryParse(Read(InterfaceKey), out var role, out var index) ||
                (role == VirtualDeviceRole.Input) != (flow == 0)) return null;
            var friendly = Read(WasapiNative.FriendlyNameKey);
            if (!VirtualDeviceNaming.TryParse(friendly, out var namedRole, out var number) || namedRole != role || number != index)
                throw new InvalidOperationException("端点名称与接口标识不匹配，无法安全改名。");
            var desc = Read(DescriptionKey);
            if (string.IsNullOrWhiteSpace(desc)) throw new InvalidOperationException("无法读取虚拟端点描述。");
            return new(role, index, desc, friendly);
        }
        finally { WasapiNative.Release(store); }
    }
}
