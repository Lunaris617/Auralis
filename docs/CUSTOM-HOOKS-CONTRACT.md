# 自定义命令接口的长期兼容约定

本约定来自项目所有者在 2027-01-01 的开发要求。自定义命令子功能按当前行为保留，进入兼容性维护。后续开发主要围绕控制台 GUI、UI 和其他业务功能，默认避开下面列出的代码块，不为整理代码、统一风格或调整页面而改写它们。

用户自行通过本地 Configure-Custom-Patch.cmd 选择附件和填写命令。项目继续提供稳定挂钩点，不内置用户具体命令。现有安装、个人配置和旧工具保留，公开源码只含空配置默认值。

## 保留的配置约定

- schemaVersion 继续为 1。
- before 和 after 保持字符串字段，允许空字符串。
- files 继续是包含 name 的数组，附件按文件名复制和检查。
- 配置路径保持 custom-patch/config.json，运行时副本保持 app/custom-hooks/config.json。
- 公开默认定义保持 src/Auralis.App/CustomHooksData.cs。
- 本地生成定义保持 src/Auralis.App/CustomHooksData.local.g.cs，并由 Git 忽略。
- 项目文件在本地生成定义存在时排除公开默认定义，避免同时编译两个同名类型。

## 保留的执行行为

1. 安装或更新先完成附件检查，再执行 before-install 阶段的用户命令。
2. 两段用户命令各自以退出码 1 表示成功。0 和其他值报错。空命令跳过。
3. 命令在安装根目录执行，保留 AURALIS_INSTALL_DIR 与 AURALIS_PHASE 环境变量。
4. Windows 设备助手沿用自己的退出码约定，成功码仍为 0。整个驱动恢复脚本成功也返回 0。
5. 确认本次设备全部存在、已启动、没有问题码和错误且无需重启后，执行 after-install 阶段的用户命令。
6. 需要重启时保持跳过 after-install 的行为，失败时保留现有中止与回滚处理。
7. 强制自启动中的自定义恢复继续复用同一运行器。设备已正常启动时不重复执行用户命令。
8. 登录后的端点等待、设备状态刷新、单次引擎重连和托盘模式保持现有行为，不额外增加命令执行次数。

## 默认不改动的文件或代码块

| 位置 | 保留内容 |
| --- | --- |
| ../local-tools/custom-patch | 独立 CMD 和 PowerShell 配置工具、生成格式和原有导出流程 |
| scripts/Custom-Hooks.ps1 | 配置读取、附件检查、阶段选择、环境变量和用户命令退出码判定 |
| scripts/Recover-Driver.ps1 | 自定义命令、设备重载、就绪确认和成功后命令的顺序 |
| src/Auralis.App/CustomHooks.cs | 配置解码与附件检查 |
| src/Auralis.App/CustomHooksData.cs | 空配置默认定义 |
| src/Auralis.App/Auralis.App.csproj | 本地生成定义与默认定义的互斥编译条件 |
| scripts/Package-Auralis.ps1 | 可选配置校验、生成数据匹配、钩子脚本和附件复制代码块 |
| scripts/Build-Installer.ps1 | 自定义配置一致性检查及 beforeInstall、afterInstall 元数据代码块 |
| scripts/Install-Auralis.ps1 | Get-AuralisCustomRunner、Complete-AuralisCustomInstall 及前后调用位置 |
| scripts/Auralis.Update.ps1 | 安装更新时的同等前后调用位置 |
| src/Auralis.App/DriverRecovery.cs | RestartWithCustomHooksAsync 的固定恢复入口 |
| src/Auralis.App/MainWindow.DriverRecovery.cs | 强制自启动与自定义恢复的选择条件 |

表中属于大型文件的条目只约束对应代码块。该文件中的其他 GUI 或业务逻辑仍可按任务正常维护。驱动代码不因普通 GUI 开发而顺带修改。

## 后续开发方式

开始任务时阅读 AGENTS.md 和共享 noti.md。只修改任务相关代码，避免触碰本约定覆盖的区域。普通 GUI 改动保持这些文件和代码块不变即可。

如果任务确实涉及接口本身，或发现实际兼容性故障，在 noti.md 记录涉及的挂钩点和修改原因，保留旧配置兼容性。修改后运行本地 Verify-LocalTools.ps1、tests/Verify-CustomPatch.ps1，以及对应的启动或恢复测试。不要静默更名字段、路径、阶段名、入口符号或改变命令执行次数。

新增兼容逻辑也应保持工具与项目的分离。配置工具、管理员注册脚本和用户注入内容继续留在本地，不推送 GitHub。
