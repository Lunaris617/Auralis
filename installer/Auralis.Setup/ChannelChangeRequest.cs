namespace Auralis.Setup;

public static class ChannelChangeRequest
{
    public static bool IsChanged(ExistingInstallation existing, SetupOptions selected) =>
        existing.InputCount != selected.InputCount || existing.OutputCount != selected.OutputCount;

    public static SetupOptions? Confirm(ExistingInstallation existing, SetupOptions selected, Func<string, bool> prompt)
    {
        if (!IsChanged(existing, selected)) return selected with { ConfirmedInputCount = null, ConfirmedOutputCount = null };
        var message = $"当前已安装配置\n输入通道：{existing.InputCount}\n输出总线：{existing.OutputCount}\n\n" +
            $"本次选择配置\n输入通道：{selected.InputCount}\n输出总线：{selected.OutputCount}\n\n" +
            "本次将按所选数量重新配置虚拟驱动，同版本也会执行。减少数量会移除多出的虚拟设备，相关应用可能需要重新选择设备。" +
            "用户配置将保留，控制台保留仍存在通道的设置，完整原配置会备份。\n\n是否继续？";
        return prompt(message) ? selected with { ConfirmedInputCount = existing.InputCount, ConfirmedOutputCount = existing.OutputCount } : null;
    }
}
