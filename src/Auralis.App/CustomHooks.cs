using System.IO;
using System.Text.Json;

namespace Auralis.App;

internal static class CustomHooks
{
    internal static void ValidateFiles()
    {
        if (CustomHooksData.Encoded.Length == 0) return;
        using var json = JsonDocument.Parse(Convert.FromBase64String(CustomHooksData.Encoded));
        var root = Directory.GetParent(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar))?.FullName
            ?? throw new InvalidOperationException("无法定位安装根目录。");
        foreach (var entry in json.RootElement.GetProperty("files").EnumerateArray())
        {
            var name = entry.GetProperty("name").GetString() ?? "";
            if (string.IsNullOrWhiteSpace(name) || Path.GetFileName(name) != name) throw new InvalidOperationException("自定义文件名无效。");
            var path = Path.Combine(root, name);
            if (!File.Exists(path)) throw new FileNotFoundException($"缺少自定义文件：{name}", path);
        }
    }
}
