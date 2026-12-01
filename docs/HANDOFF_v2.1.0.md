# v2.1.0 · 交给 Antigravity 的本地验收报告

- 基线：`main @ dc0e06d`（v2.0.1）。本轮未提交、打标签、推送或发布；未安装候选 EXE。所有构建与网络夹具使用隔离临时目录，未修改用户真实设置，也未关闭用户的应用进程。
- 实测日期：2026-12-01（UTC+8）。候选文件版本 `2.1.0.0`。

## 架构改动

1. **多个应用共享一个核心和当前档案。** `ApplicationConfiguration` 与 `OpenSourceFoundation` 迁移旧的应用选择和有效档案：旧设置只启用旧版选中的应用，工作模式默认为 `app-isolation`；仅读取不落盘，后来所有启用项均可显式取消。核心启动时生成独立会话 YAML，不覆盖档案，保留节点、组和 provider；规则置顶保护 Mihomo/管理器，保留局域网及 CN 直连。应用隔离按启用项生成内置 Codex、精确路径/进程名称、按需附加进程或安装目录规则，去重后结尾 `MATCH,DIRECT`。系统代理不使用应用名单过滤，CN 直连、其余走档案策略。两类均经 YamlDotNet 和真实 Mihomo 校验，额外拒绝非预期监听、TUN/DNS 开启及非法规则。
2. **启停与带代理启动分离。** `ManagerContext`、`ProxySessionService`、`SessionCoordinator` 移除单应用退出计数与应用就绪检查对核心启动的门禁。核心独立启停；仅核心意外丢失时触发清理。经空闲/活动状态与已启用 ID 校验后方可显式启动应用；Chromium/环境变量客户端只接收局部启动参数或变量，已运行只确认或给出退出指导，不关闭进程。`in-app` 核实已运行客户端的完整路径，但不宣称它已经配置了内置代理。
3. **显式系统代理使用可恢复记录。** `SystemProxyAdapter.cs` 抽象 HKCU 对应值与 WinINet 刷新；核心监听和认证接口均就绪后，先落盘原 `ProxyEnable`、`ProxyServer`、`AutoConfigURL` 的值与缺省状态，再接管，并记录实际回环地址。管理器与看门狗按记录标识串行化；停止、退出、启动回滚和异常恢复统一走 `Program.RestoreProxy`。对已发生的外部变更不写回旧值；任何还原或刷新失败均保留重试记录。恢复期锁住启动、应用启动和配置改动；看门狗身份验证失败或恢复失败不会改写下一次会话。旧恢复脚本遇见新版记录时引导打开新版管理器，不直接写入注册表。
4. **交互统一。** WebView2 顶栏显示工作模式、启用数、档案和本地入口；概览可在空闲时选择工作模式并显式应用，系统代理另有确认。概览、管理应用、命令面板和托盘可带代理启动应用。WinForms 可在应用管理中勾选启用项和保存工作模式，从托盘带代理启动。截图隐私不投递私人名称/路径/端点，禁止应用启动或模式切换；严格 CSP、一次性进程终止令牌与 `CleanupPending` 护栏保持有效。

## 验证记录

| 验收入口 | 最终结果 |
| --- | --- |
| `./scripts/build.ps1 -OutputDirectory <临时目录>` | 0。Framework64 `csc.exe /langversion:5 /warn:4 /warnaserror+`，0 错误、0 警告；文件版本 `2.1.0.0`。 |
| `./scripts/audit-release.ps1` / `./scripts/test-release-safety.ps1` | 0。工作树发布审计、凭据识别、路径/链接及发布白名单安全门禁通过。 |
| `./scripts/test.ps1 -UnitOnly -KeepArtifacts` | 0。`ALL UNIT TESTS PASSED (no real Internet Settings reads or writes)`。覆盖启用迁移、多应用规则、内存注册表备份/还原/外部变更/中途失败/看门狗重试、RPC 活动状态/隐私/输入形状。 |
| `RegressionTests.exe --webui-smoke <全新目录>` | 0，`WebView2 smoke assertions: 35`。实际进入两种模式、执行模拟快捷启动 RPC、验证隐私与管理应用控件。已目视复核新概览和管理应用截图：工作模式文字完整，启用项、进程徽标、内置代理入口与复制按钮均无横向溢出。 |
| `./scripts/test-layout.ps1` | 0，`PASS layout migration`。 |
| `./scripts/test-package.ps1` | PowerShell 7.6.9 和 Windows PowerShell 5.1.26100.9818 均为 0，`PASS packaging`。包含中文路径随包源码离线重编及完整测试、白名单和泄露探针。 |
| `RegressionTests.exe --multi-app-fixtures <全新目录>`，再对两份 YAML 执行 `app/runtime/mihomo.exe -t -d <隔离数据目录> -f <配置>` | 0。 `app-isolation.yaml` 与 `system-proxy.yaml` 均输出 `test is successful`，配置 SHA-256 校验前后相同。 |
| `./scripts/test.ps1` | 0，`ALL REGRESSIONS PASSED`。两个真实测试进程同时经同一个 Mihomo 到达回环上游；一个退出后另一个仍可转发，全部退出后核心 PID 不变。真实核心配合内存模拟系统代理完成启用及恢复。真实 Windows Internet Settings 前后字节一致。 |

保留了隔离的测试构建和 8 张 WebView2 截图；没有创建对外正式发布包。

## 重点复审

- **真实系统代理没有在用户机器上写入实测。** 建议在隔离 Windows 用户或 VM 验证 WinINet 通知、真实 Chrome/Store 的代理采纳、既有 PAC 和 VPN 共存、断电/杀掉测试管理器、权限失败及再次启动后的恢复。Windows 注册表的不同值并非单个外部原子事务；恢复会拒绝已观察到的外部更改，仍不建议两个代理工具同时争用这三个值。WinHTTP、自动发现、非默认连接的独立设置及 TUN 不在本轮范围内。
- **应用隔离只对进入本地端口的连接分流。** 确认真实 Codex、Antigravity、Telegram 等各自配置和 DNS/UDP 范围；同安装目录范围是对目录树授权，并非父子 PID 限制。入口已监听或检测到进程不代表客户端已使用代理。
- **恢复与升级。** 安装新版前先停止旧会话。新版系统代理恢复记录不要交给旧版程序或脚本处理。启动恢复在成功读取启动配置后执行；同时损坏代理档案和恢复记录的场景需要先恢复档案或用隔离环境排障。核心启动极早期若在记录落盘前崩溃，尚未写入 Windows 代理；无法核对身份的核心不会被盲目结束。

## 文件分组

- 核心与设置：`AppInfo.cs`、`ApplicationConfiguration.cs`、`OpenSourceFoundation.cs`、`ProfileService.cs`、`ProxySessionService.cs`、`SystemProxyAdapter.cs`、`RecoveryWatchdog.cs`、`SessionCoordinator.cs`、`CodexProxyManager.cs`、`Diagnostics.cs`。
- UI 和桥接：`ApplicationManagerForm.cs`、`DashboardForm.cs`、`GettingStartedForm.cs`、`WebUiActions.cs`、`WebUiBridge.cs`、`WebUiShellForm.cs` 及 `webui/` 中的概览、应用、设置、命令面板与公共资源。
- 验证与交付：`RegressionTests.cs`、`RunningApplicationTests.cs`、`ServiceTests.cs`、`WebUiBridgeTests.cs`；构建白名单登记新增 C# 文件；更新旧恢复脚本保护及 README、架构、快速入门、使用、隐私、发行说明和包内文档。
