# 自定义命令接口的长期兼容约定

本约定来自项目所有者在 2027-01-01 的开发要求。自定义命令子功能按当前行为保留，进入兼容性维护。后续开发主要围绕控制台 GUI、UI 和其他业务功能，默认避开下面列出的代码块，不为整理代码、统一风格或调整页面而改写它们。

用户自行通过本地 Configure-Custom-Patch.cmd 选择附件和填写命令。项目继续提供稳定挂钩点，不内置用户具体命令。现有安装、个人配置和旧工具保留，公开源码只含空配置默认值。

## 保留的源码选择约定

此约定同时覆盖独立工具的 Repository-Discovery.ps1、Source-SelectionDialog.ps1 和 Configure-Custom-Patch.ps1 中的源码选择入口。

1. 工具只适配 Auralis。核对解决方案对应用项目的引用、AssemblyName 为 Auralis、RootNamespace 为 Auralis.App，以及完整的构建和配置接口标记，不能仅凭目录名接受其他软件。
2. 交互启动先选择源码目录，再选择附件和填写命令。没有默认静默选中的源码位置。
3. 只搜索所选目录及其子目录，绝不向父目录、兄弟目录或其他位置补查。跳过目录链接及常见构建缓存，找到完整源码根目录后不继续深入其内部。
4. 列出每个结果的完整路径和源码版本。一个结果也显示确认界面，多个结果由用户选择；确认后才进入配置与构建。取消不得修改配置或触发构建。
5. 从目标 Auralis.App.csproj 静态读取声明的 Version 或字面量 VersionPrefix、VersionSuffix。扫描不运行项目或脚本，不用旧产物推测版本。无法可靠读取时显示未知及原因，供用户核对后确认。
6. 同时保留 OptionalLocal 和 LegacyGenerated 布局的目标路径与生成方式。不得在普通开发中删除旧布局兼容性。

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

如果任务确实涉及接口本身，或发现实际兼容性故障，在 noti.md 记录涉及的挂钩点和修改原因，保留旧配置兼容性。修改源码选择或版本识别时，运行本地 Verify-RepositoryDiscovery.ps1 和 Verify-LocalTools.ps1。修改配置或执行集成时，还需运行 tests/Verify-CustomPatch.ps1 以及对应的启动或恢复测试。不要静默更名字段、路径、阶段名、入口符号或改变命令执行次数。

新增兼容逻辑也应保持工具与项目的分离。配置工具、独立管理员注册入口和用户注入内容继续留在本地。按用户对 1.0.0 的最新要求，安装器内通用管理员自启动实现 scripts/Auralis.Startup.ps1 随公共源码和安装包发布。

## 安装更新与自启动的兼容约定

1. 已有安装使用覆盖更新入口，保留用户数据、场景、路由、通道上限和安装标识，不通过卸载来升级。
2. 已配置的管理员任务与当前用户启动开关在更新时保留；不勾选安装器的注册项不会移除它们，重新注册也不能把用户关闭的开关打开。
3. 新包内的命令配置及附件仍按上述 before-install、设备更新、设备就绪检查、after-install 流程执行。原有严格退出码和需重启时跳过收尾命令的行为保持。
4. 可选管理员启动登记在安装或更新事务提交后单独执行，失败时显示可见提示并尝试还原原有任务和启动偏好，不撤销已成功提交的应用更新。
5. 保留独立本地工具；安装器使用同一固定任务名、用户 SID、--startup 参数和控制台开关接口，避免重复启动。
