# 参与贡献

1. 从本仓库根目录运行 `./build.ps1 all`。测试在 `build/fixture-*` 创建合成数据，不允许使用真实可移动介质作为夹具。演示数据可通过 `./build.ps1 preview` 生成。
2. 新增包格式或分类时，在 `tests/Tests.cs` 同时覆盖允许的文件、形似受保护目录的输入、异常状态和回退。保持默认行为保守；不要让未知内容默认为可写。
3. 涉及文件的提交需说明写入范围、发生异常时的处理及兼容性。不要提交外部程序、游戏资源、主机密钥、个人压缩包或机器绑定标识。
4. PR 前运行 `./release.ps1`，检查 `dist` 产物清单。若系统缺少 7Z 支持，请在报告中注明测试是否跳过该项。

目录导航：`src/Rules.cs` 文件分类与路径边界，`Package.cs` 输入读取，`Card.cs` 设备探测与变更计划，`Store.cs` 提交及恢复记录，`Backup.cs` 导出，`Shell.cs` / `Dialogs.cs` / `Main.xaml` 桌面界面。`Diagnostics.cs` 负责体检、模块核对和脱敏摘要，`Comparison.cs` 比较两套包，`BackupAudit.cs` 处理备份清单与另存，`Tools.cs` / `ToolPages.cs` 提供侧栏与工具页。新增文件请同步 `release.ps1` 的显式清单。
