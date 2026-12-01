# Codex Proxy Manager v2.0.0 · Antigravity 验收交接

## 2026-12-01 · 视觉抛光复核

**只改 Web UI、对应烟测和本交接文档。** 52px 左右的顶栏改为应用／档案／本地入口状态组，截图模式会隐藏并清空入口、遮罩名称。标题切页仍获程序化焦点，只移除标题本身的外框。四套主题统一为饱和品牌色配白字的主按钮，补上卡片边缘光、连接状态微光、SVG 徽标、侧栏选中条和控件过渡。

流量图忽略预览初始化空样本、保留停止时的零样本，新增虚线网格和双序列悬停圆点。快切卡只有一处当前节点名，并显示协议和延迟；策略组只在钻取时显示路径。外观页改用保留原生键盘行为的单选分段组，四张色板同时预览深浅窗口。

- `audit-release.ps1`、`test.ps1 -UnitOnly -KeepArtifacts`、新编译的 `RegressionTests.exe --webui-smoke <全新临时目录>`、`test-package.ps1` 均退出 0；打包回归在 PowerShell 7 和 Windows PowerShell 5.1 各通过一次。
- WebView2 烟测 24 项通过。逐张目视复核八张 PNG：六个工作区、浅色紧凑外观、窄窗口截图隐私。另核查了初始零样本与停止零样本、悬停双标记、面包屑、标题焦点、正常及截图模式下的顶栏、两组分段控件和窄窗无横向溢出。
- 四套主题深浅共八组抽样：正文／辅助／强调／语义色对基础表面最低约 **5.23∶1**；启用主按钮白字对正常、悬停底色最低约 **4.57∶1**。未新增页面外部请求、内联脚本／样式块或 HTML 注入点；C# 安全边界和打包白名单保持原样。
- **旧候选 ZIP 保留，未重打。** 下文的 ZIP 与 SHA-256 是抛光前的已验收快照，不包含本节改动；等 Antigravity 最终截图复核和维护者确认后再重打。未覆盖现用 EXE、提交或推送。

## 此前 v2.0.0 候选验收记录

**状态：本地候选，自动化与本机冒烟已通过，等待独立复审。** 基线是 `2012f83`（v1.2.3）。没有提交、创建标签、推送或发布 GitHub Release。现用管理器 EXE 仍是 1.2.3.0；没有读取或修改真实管理器配置、变更 Windows 系统代理或终止用户进程。

## 架构与行为

- **一套会话逻辑、两个界面。** `IManagerShell` 连接 WebView2 和原 `DashboardForm`；`ManagerContext` 仍掌管原会话协调器、工作线程、托盘和清理。关闭、启动失败、缺 Runtime、初始化超时和渲染进程失败均有显式路径；`--legacy-ui` 可跳过新宿主。托盘快捷项按会话与隐私状态生成。预览只使用临时目录和合成数据，不连接实际核心。
- **无 UI HTTP 服务。** 前端 13 个可读资产经 C# 编译器内嵌。宿主拦截全部资源请求，仅从 `https://app.codexproxy.local/` 返回白名单静态文件；不让未匹配请求落到网络。严格 CSP 禁止内联脚本和浏览器直连；同时阻断外域导航、子框架、弹窗、浏览器下载、宿主对象与权限请求。正常运行时 WebView2 缓存在用户数据根下的 `webview2-cache`；不接受已知的进程环境覆盖，并核对 SDK 返回的有效缓存位置。
- **C# 负责授权，不依赖禁用按钮。** `WebUiBridge` 注册明确 RPC、验证来源与参数类型，并处理忙碌、截图隐私和 `CleanupPending`。C# 投影抹除节点/应用/档案身份与路径；不序列化异常和原始服务对象。用不透明节点 ID 处理切换；终止进程的令牌单次有效，只引用最近扫描缓存中的 PID、启动时间和完整路径，最终由原核验服务执行，并再次要求原生确认。导入和诊断导出由原生文件对话框控制。
- **共享业务与外观。** `ProfileService` 统一档案持久化、激活/移除、连通测试、分析与原子提交；两套界面共用。本地导入确认保存的是已验证的快照，取消或保存失败不修改选中的源文件。`UiPreferencesStore` 支持三种色彩模式、四种预设、两种密度和节点视图，兼容旧主题；限制 4096 字节，拒绝损坏或重解析路径。新增概览、节点与策略、应用、档案、隐私与诊断、外观与帮助六页，以及 Ctrl+K、双线图、键盘导航与前台通知。
- **核心保持。** `ProxySessionService`、`SessionCoordinator`、`NodeControlService`、策略图、隐私检测与日志、进程确认终止、诊断核心未被替换。进程级代理仍须显式启动/恢复；不会把其他应用或系统代理纳入默认接管范围。

## 新增、修改与删除

| 分类 | 文件 |
| --- | --- |
| 新增 C# | `IManagerShell.cs`、`WebUiResources.cs`、`WebUiShellForm.cs`、`WebUiBridge.cs`、`WebUiActions.cs`、`ProfileService.cs`（位于产品源目录）；`tests/CodexProxyManager.Tests/WebUiBridgeTests.cs` |
| 新增 Web 资源 | `index.html`、`styles.css`、`js/{theme-init,main,ui}.js`、`components/{sparkline,command-palette}.js`、`views/{overview,nodes,apps,profiles,privacy,settings}.js`（均位于 `src/CodexProxyManager/webui/`） |
| 新增第三方文件 | `third_party/WebView2/` 下三个 DLL、官方 `LICENSE.txt`、溯源与哈希 `README.md` |
| 新增文档 | 本报告；本地验收记录，不列入发布包白名单 |
| 修改产品与测试 | `AppInfo.cs`、`CodexProxyManager.cs`、`DashboardForm.cs`、`DesktopExperience.cs`、`OpenSourceFoundation.cs`、`PrivacyCenterForm.cs`、`ProfileManager.cs`、`RegressionTests.cs` |
| 修改构建与文档 | `scripts/{build-common,build,release-safety,test-release-safety,test,test-package}.ps1`、`.gitignore`、`.gitattributes`、`LICENSE`、`README.md`、`docs/{ARCHITECTURE,RELEASE_NOTES,THIRD_PARTY_NOTICES}.md`、`resources/package-README.md` |
| 删除 | 无 |

## SDK、许可和产物

固定版本：[Microsoft.Web.WebView2 1.0.4370.26](https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.4370.26)；[官方 NuGet 包](https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/1.0.4370.26/microsoft.web.webview2.1.0.4370.26.nupkg)。SDK 组件随包且固定 SHA-256。原版许可证逐字节保留；Rinko 授予的 GPLv3 第 7 条链接附加许可在项目 LICENSE 末尾，不改变微软组件条款。系统 Runtime 不随包；构建、打包不依赖 Node、npm、.NET SDK 或 NuGet 还原。

| 上游文件 | SHA-256 |
| --- | --- |
| `lib/net462/Microsoft.Web.WebView2.Core.dll` | `43319abb99f77a74cc7e05c987e8e3dc9029bfd95bb2bbb9eef61c4976998313` |
| `lib/net462/Microsoft.Web.WebView2.WinForms.dll` | `ad7fa76950f997368c17e8cc83cbaa2e75f8f9b4e66ad793ced7db82cb66caec` |
| `runtimes/win-x64/native/WebView2Loader.dll` | `37996d81f0f3a13e93549f74f722fce25d70b00e93e4a470c34b75d7231bfd1d` |

本地包：`artifacts/releases/candidate-v2.0.0/CodexProxyManager-v2.0.0-manager-only.zip`，1,435,070 字节。SHA-256：
`e88a3c8570e3c206396da184c94b34bef7e007fa98e478a45de61a9b1618341b`。不含 Mihomo、规则库、节点订阅或用户档案。

## 实测命令与结果

路径已用占位符替代；下面的结果摘自命令实际输出。环境为 Windows x64；PS 7.6.9、Windows PowerShell 5.1.26100.9818，系统 WebView2 Runtime 158.0.4370.45。带 “两种 PowerShell” 的命令分别执行。

| 命令 | 退出码与关键输出 |
| --- | --- |
| `./scripts/build.ps1 -OutputDirectory <隔离目录>` | 0；Framework64 系统 `csc.exe`，`/langversion:5 /warn:4 /warnaserror+`，0 错误 / 0 警告，产物版本 `2.0.0.0`。 |
| `./scripts/audit-release.ps1`；`git diff --check` | 0；110 个工作区发布候选通过已知凭据模式与危险输入类型扫描。不代表 Git 历史已扫描。 |
| `./scripts/test-release-safety.ps1`（两种 PowerShell） | 0、0；`PASS release safety`。包含三个被篡改的 SDK 二进制拒绝、路径穿越、ADS、凭据、重解析点与输出脱敏。 |
| `./scripts/test.ps1 -UnitOnly -KeepArtifacts` | 0；`ALL UNIT TESTS PASSED (network integration tests not run)`。保留原回归入口；新增 13 个资源、来源/CSP、偏好损坏/重解析、RPC 清理/隐私/异步结果、进程令牌、五类档案提交及回滚。 |
| `./scripts/test.ps1` | 0；`ALL REGRESSIONS PASSED`。回环真实 Mihomo 测试含嵌套组故障恢复、两次同 PID 恢复、看门狗身份、Windows Internet Settings 字节一致；只操作夹具。最终离线门禁另在最后资产修改后重跑。 |
| `./scripts/test-layout.ps1`（两种 PowerShell） | 0、0；`PASS layout migration`。验证冲突/链接拒绝、备份、幂等、应用运行保护。 |
| `./scripts/test-package.ps1`（两种 PowerShell） | 0、0；`PASS packaging: GPL and attribution, Chinese-path source rebuild, exact allowlist, private/runtime canaries, ZIP hashes, linked destination rejection, overwrite refusal and redacted credential gate`。分别从解压的中文/空格路径重编并跑单测。编译链无需网络工具，未关闭这台机器的网络。 |
| 隔离 EXE：`--preview`；`--preview --legacy-ui`；另用子进程环境注入未经批准缓存位置运行 `--preview` | 0、0、0；默认窗口显示 WebView2 且保持到初始化看门狗时限之后；显式兼容模式和受拒缓存位置都显示 WinForms，缓存哨兵未创建。没有卸载本机 Runtime。 |
| 隔离回归程序：`RegressionTests.exe --webui-smoke <全新临时目录>` | 0；`WebView2 smoke assertions: 13`。覆盖 6 个页面、概览四项指标和 Canvas、应用/档案选项、节点过滤和 Esc、命令面板打开、浅色切换、截图模式、外域导航拒绝、窄宿主无横向溢出。 |
| `./scripts/package.ps1 -OutputDirectory artifacts/releases/candidate-v2.0.0` | 0；生成本地 ZIP 与 `.sha256`，未上传。独立验证 132 个 ZIP 条目、131 项清单哈希及包内对应源码与工作区一致。 |
| 最终 ZIP 从含中文和空格的目录解包，运行 `--preview` 与 `--preview --legacy-ui` | 0、0；分别确认 WebView2 和 WinForms 窗口，正常退出，解包目录没有新增 WebView2 缓存。 |

## 视觉核对、已知限制与终审建议

- 用真实嵌入式 WebView2 的 `CapturePreviewAsync` 获取离屏截图；普通浏览器无法加载仅由 Windows 宿主提供的内部源，因此没有临时开启开发服务器。烟测分别保存六页、浅色设置和窄窗口隐私共八张图。概念稿只作参考，不随包。对照核查导航、首屏文案与主控层级、等宽数字、边框/色彩、图表、两栏表单和行间距。修正了 Canvas 接收到 CSS `light-dark()` 表达式导致的渲染中断、应用页默认未选中及过宽焦点框。没有把概念稿里的示例产品、日志、自动启动或系统代理功能照搬到产品。
- 4 套主题的深浅组合做了已用文字、辅助文字、语义色和主按钮对比度抽样，最小约 **5.23∶1**。这不是完整的 WCAG 评估；应独立复核教程文案、屏幕阅读器、高对比度、不同 DPI、不同字体环境和 200% 缩放。
- 请在另一个 Windows 环境实测未安装 Runtime、较旧 Runtime、企业策略限制、实际托盘子菜单、原生文件选择/保存、真实启动/恢复与线上订阅。此机测试未操作真实用户档案。预览、底层回环和桥接单测不是所有真实 RPC/原生对话框的逐项端到端验收。Canvas 使用帧调度和 DPR 适配，未跑长时间 FPS/功耗基准。
- 另请复核 10,000 节点渲染性能上限、浏览器宿主长时间资源释放、以及桌面系统级互操作；截图隐私承诺针对本项目加载的 UI 数据，不是 OS 或第三方应用的零泄漏保证。

## Git 交接

HEAD `2012f83`，`main...origin/main [ahead 1]`（这 1 个提交是已有基线）。`git status -s`：22 个已跟踪文件修改，26 个新增未跟踪文件（含本报告，目录项展开计算），无暂存、无删除。`git diff --stat`：`22 files changed, 593 insertions(+), 309 deletions(-)`，Git 默认未包含新增文件；本轮明确保留未提交状态。候选 ZIP、截图、隔离测试产物不应纳入源码提交。
