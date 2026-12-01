# Codex Proxy Manager v2.0.1 交接验收

基线：`main @ f3095d6`（v2.0.0）。补丁仍在本地工作区，等待 Antigravity 复审。未覆盖现用 v2.0.0 EXE、未更改真实用户配置或系统代理、未结束用户进程，未提交、创建标签、推送或发布。

## 修复内容

- **第三种启动方式：应用内置代理（`in-app`）。** 内置 Codex 仍固定 Chromium；自定义应用可选 Chromium / Electron、环境变量、应用内置代理。不注入 Chromium 代理或隐私启动参数；仅在管理器实际拉起客户端时保留子进程局部代理环境变量。已运行的客户端无需经管理器启动：管理器在当前 Windows 会话内核验完整 EXE 路径后显示“开启代理接入”，准备好核心后再核验一次；不读取其 Chromium 参数，也不替换进程。未运行时才从管理器启动客户端。无法核验的同名候选不能获得免重启路径。驻留托盘的目标仍有效；目标彻底退出后沿用既有宽限和自动清理状态机。
- **两套界面同步。** `ApplicationManagerForm` 和 Web 的 `views/apps.js` 禁用三个 Chromium 隐私开关但保留原偏好，提供手动配置指引和只读、可复制的本地入口；剪贴板不可用时引导手动复制。截图隐私模式不投递 Web 入口，WinForms 引导会清空地址并禁用复制。WinForms 表单保留固定保存区，新增指引滚动时不带走保存按钮。`apps.save` / `configuration.get` 沿用现有路由和字段，无新增权限或 RPC。
- **多子进程应用。** 两种界面都支持安全安装目录开关和最多 16 个附加 EXE 名称。旧设置默认为关闭、空列表。附加名称忽略大小写去重，拒绝非 EXE 名称及 Mihomo、管理器自身。自定义主进程匹配名称和精确路径；附加名称也要求位于应用安装目录树内，不会扩大为全系统同名匹配。目录开关开启时，才用锚定且带尾分隔的 [Mihomo 路径规则](https://wiki.metacubex.one/en/config/rules/#process-path-regex) 匹配树内其他 EXE。管理器拒绝盘符根、常见共享根、系统树、链接路径和不安全字符；保留原档案的 CN 直连及 `MATCH,DIRECT`，内置 Codex 规则不改。
- **控制接口测试。** 夹具以 `ManualResetEventSlim` 报告收到请求并等待放行。界面测试先确认消息循环仍在运行、按钮禁用且显示“测试中…”，再允许响应；关窗场景同样由显式信号控制。所有等待均有上限，退出会放行工作线程后再回收同步原语。

## Antigravity 复审重点

- 用真实 Telegram Desktop / qBittorrent 验证首次手动设置、正常启动后开启入口、托盘驻留、退出后清理、失去入口后重新连接；本轮真实核心测试使用独立原生夹具和本机 HTTP 上游，并未启动或改动真实客户端。TCP 转发通过不代表 SOCKS5 UDP、DNS、语音或所有客户端请求也遵循代理。
- 进程核验只证明当前会话内选定的 EXE 正在运行，不证明客户端已经配置或正在使用本地入口；有权限或进程身份问题时不会降级为按名称启用。未向入口发送的流量不受管理器控制。维持相同的名称／精确路径、可选目录和附加进程规则；目录匹配不是父进程关系检查。
- 仍建议在真实 Antigravity 安装中手工验证目标插件是否使用入口，并优先只添加已知名称。Web 剪贴板成功和异常分支用模拟 API 测试，未触碰真实剪贴板；若宿主权限拒绝，正常进入手动复制提示。截图隐私不追溯清除用户之前主动复制的内容。

## 实测命令与结果（2026-12-01，补齐 in-app 后）

| 命令 | 最终结果 |
| --- | --- |
| `./scripts/build.ps1 -OutputDirectory <隔离目录>` | 0；系统 Framework64 C# 5、`/warn:4 /warnaserror+`，0 错误、0 警告；EXE 文件版本 `2.0.1.0`。 |
| `./scripts/audit-release.ps1`、`./scripts/test-release-safety.ps1` | 0；`PASS release candidates`、`PASS release safety`。 |
| `./scripts/test.ps1 -UnitOnly -KeepArtifacts` | 0；`ALL UNIT TESTS PASSED`。新增 in-app 校验与旧模式隔离、无 Chromium 参数、未运行／后台运行／同名非目标状态、既有路由一致性、WinForms 保存及地址脱敏、实际 RPC 往返和 `CleanupPending` / 截图隐私回归。 |
| `RegressionTests.exe --webui-smoke <全新临时目录>` | 0；`WebView2 smoke assertions: 29`。覆盖选中原生示例、地址、禁用开关、模拟复制成功／失败、截图隐私；保留八张隔离截图。已目视检查 Web 管理应用页及 WinForms 浅色渲染，地址／复制按钮并排，WinForms 保存按钮未被滚动区域裁切。 |
| `./scripts/test-layout.ps1` | 0；`PASS layout migration`。 |
| `./scripts/test-package.ps1` | PowerShell 7 与 Windows PowerShell 5.1 均为 0；`PASS packaging`，包括中文路径下的随包源码重编译。未创建对外发布包。 |
| `RegressionTests.exe --process-scope-fixture <隔离夹具>`，接着 `app/runtime/mihomo.exe -t -d <临时目录> -f <临时 YAML>` | 0；由生产函数生成带中文、空格、逗号、括号、撇号和正则元字符的夹具；Mihomo v1.19.24 输出 `test is successful`，只读 YAML 的 SHA-256 校验前后相同。 |
| `./scripts/test.ps1` | 0；`ALL REGRESSIONS PASSED`。Chromium 和 in-app 分别完成两轮真实 Mihomo 开启／停止。in-app 夹具先于管理器启动，使用自身模拟设置，无 Chromium 参数或代理环境变量；流量到达本机测试上游、PID 不变，停止核心后测试请求断开。原始档案和 Windows 系统代理数据不变。 |

构建产物、烟测与离屏截图留在系统临时目录，便于复审；现用 EXE 仍是 `2.0.0.0`。未生成对外候选包。

## 改动清单和 Git 状态

`git status -s`（当前 HEAD 仍为 `f3095d6`，无暂存）：

```text
 M README.md
 M docs/RELEASE_NOTES.md
 M docs/USER_GUIDE.md
 M resources/package-README.md
 M src/CodexProxyManager/AppInfo.cs
 M src/CodexProxyManager/ApplicationConfiguration.cs
 M src/CodexProxyManager/ApplicationManagerForm.cs
 M src/CodexProxyManager/CodexProxyManager.cs
 M src/CodexProxyManager/DashboardForm.cs
 M src/CodexProxyManager/GettingStartedForm.cs
 M src/CodexProxyManager/LaunchReadiness.cs
 M src/CodexProxyManager/PrivacyProtection.cs
 M src/CodexProxyManager/ProcessProxyLauncher.cs
 M src/CodexProxyManager/ProxySessionService.cs
 M src/CodexProxyManager/RunningApplication.cs
 M src/CodexProxyManager/WebUiActions.cs
 M src/CodexProxyManager/WebUiBridge.cs
 M src/CodexProxyManager/webui/styles.css
 M src/CodexProxyManager/webui/views/apps.js
 M tests/CodexProxyManager.Tests/ControllerProbeTests.cs
 M tests/CodexProxyManager.Tests/LaunchUxTests.cs
 M tests/CodexProxyManager.Tests/PrivacyTests.cs
 M tests/CodexProxyManager.Tests/RegressionTests.cs
 M tests/CodexProxyManager.Tests/RunningApplicationTests.cs
 M tests/CodexProxyManager.Tests/WebUiBridgeTests.cs
?? docs/HANDOFF_v2.0.1.md
```
