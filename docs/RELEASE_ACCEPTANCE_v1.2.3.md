# v1.2.3 发布前全量验收报告

验收日期：2026-11-30。对象：Codex Proxy Manager，`d604220`（v1.2.2）加原有 9 项 UX 改动及本轮补丁。读者：维护者与 Antigravity。

**结论：GO（可发布）。** 已在 Windows x64 上验收最终的 manager-only ZIP、随包源码和本机隔离 Mihomo 集成。未发现仍敞开的 P0/P1；GO 是对下列实际验证范围的结论，不是发布授权。当前仅生成本地产物；没有提交、打标签、推送或发布 GitHub Release。没有替换本机原有 EXE，也没有停掉用户正在运行的应用、改系统代理或改真实用户数据。

## 1. 清单、审查与版本

- 对照 Git 状态、目录结构、忽略/归档规则及构建白名单：35 个产品 C# 文件、13 个测试 C# 文件、10 个项目脚本在对应清单中；加上独立网络恢复脚本，共 11 个 PowerShell 文件执行了语法检查。新增的 `UiChrome.cs` 已登记到 `ManagerSourceFiles`。
- 按模块交叉审查启动与会话、节点与策略组、导入与存储、诊断、隐私、WinForms 绘制、构建与打包；对全部清单文件执行静态扫描，重点复查路径、取消/失效、原子写入和资源所有权。未发现遗留 TODO/FIXME 标记、临时测试产物误入发布清单或已知私人数据混入最终包。
- 原临时交接文档已合并到 [REVIEW.md](REVIEW.md)，随后单独确认并删除原普通文件，再单独验证不存在。未删除其他仓库文件。清理了 14 个此前可安全移除的自有临时目录；另外 3 个以前的安全夹具已定向移除已知测试 junction，确认目标文件保留。由于遗留目录仍有受保护的 `.git` 内容，无强制删除，3 个夹具根目录仍在。本轮隔离构建、测试、渲染和解包记录有意保留，供终审复核。
- 当前版本声明、README 候选徽章、操作文档、包内说明和发布说明已同步；历史版本段落保留历史号。独立生产 EXE 与 ZIP 内 EXE 均为 `1.2.3.0`。本机既有程序仍为 1.2.2；未将候选版描述成线上已发布。

## 2. 已修复问题

下列定位为验收工作区行号。级别表示原始问题的影响，不代表已复现实际数据泄露、误杀或数据覆盖。

| 级别／问题 | 定位 | 根因、修复与回归 |
| --- | --- | --- |
| P0 · 核心退出无法确认时可能误报已停止 | [ProxySessionService.cs:213](../src/CodexProxyManager/ProxySessionService.cs#L213)、[Diagnostics.cs:130](../src/CodexProxyManager/Diagnostics.cs#L130) | 停止路径曾使用读取异常即返回 false 的存活谓词。改为只有确证退出才允许丢弃进程引用；启动成功后才接管进程对象。诊断以清理等待为准，不再探测控制接口。[ServiceTests.cs:172](../tests/CodexProxyManager.Tests/ServiceTests.cs#L172) 用仍存活和读取抛错两类夹具验证保留所有权、重试成功，[DiagnosticsTests.cs:73](../tests/CodexProxyManager.Tests/DiagnosticsTests.cs#L73) 验证陈旧状态下仍跳过探测。 |
| P0 · 终止前身份复核与进程句柄未显式绑定 | [RunningApplication.cs:14](../src/CodexProxyManager/RunningApplication.cs#L14)、[ApplicationProcesses.cs:72](../src/CodexProxyManager/ApplicationProcesses.cs#L72)、[RecoveryWatchdog.cs:40](../src/CodexProxyManager/RecoveryWatchdog.cs#L40)、[ProxySessionService.cs:283](../src/CodexProxyManager/ProxySessionService.cs#L283) | 应用确认终止、孤儿核心处理和看门狗共用同一个实现：保有已打开句柄，重核 PID 所指实例的完整路径和启动时刻，再操作该实例。用正确身份、陈旧身份、同名与异常退出夹具验证；没有强制制造真实 PID 复用。 |
| P0 · 构建/打包输出目录可能经重解析点写出预期路径 | [build-common.ps1:30](../scripts/build-common.ps1#L30)、[build.ps1:23](../scripts/build.ps1#L23)、[package.ps1:9](../scripts/package.ps1#L9)、[package.ps1:59](../scripts/package.ps1#L59) | 写入前校验目录、祖先、叶子文件的路径形态和重解析属性，拦截设备/ADS 路径及不符类型；哈希仅可新建，不覆盖已有文件。[test-package.ps1:87](../scripts/test-package.ps1#L87) 两种 PowerShell 都验证嵌套目录及输出 junction 被拒绝、外部哨兵不变；安全门禁另测严格发布包和路径边界。 |
| P0 · Windows 通知中心可能跨截图模式保留私人名称 | [UiChrome.cs:182](../src/CodexProxyManager/UiChrome.cs#L182)、[CodexProxyManager.cs:1065](../src/CodexProxyManager/CodexProxyManager.cs#L1065) | 过去仅依赖发送时的遮罩，Windows 已接收的通知不受后续开关控制。后台常规通知改为固定、不含私人值的文本，截图模式下托盘还隐藏配置端口；前台内联保留既有遮罩策略。[LaunchUxTests.cs:340](../tests/CodexProxyManager.Tests/LaunchUxTests.cs#L340) 用合成哨兵验证安全文案；不承诺清除旧版已交给系统的通知。 |
| P1 · 对话框关闭与后台操作结束存在释放窗口，托盘/字体所有权不够统一 | [UiChrome.cs:15](../src/CodexProxyManager/UiChrome.cs#L15)、[DiagnosticsForm.cs:20](../src/CodexProxyManager/DiagnosticsForm.cs#L20)、[PrivacyCenterForm.cs:21](../src/CodexProxyManager/PrivacyCenterForm.cs#L21)、[UiTheme.cs:221](../src/CodexProxyManager/UiTheme.cs#L221)、[CodexProxyManager.cs:1141](../src/CodexProxyManager/CodexProxyManager.cs#L1141) | 关闭时取消，保留取消源直到在途任务返回，关闭后不更新控件。字体集中复用并在进程退出释放；托盘菜单、计时器和图标统一按所有权释放。回归覆盖在途取消源不会提前释放、结束后可确认释放、字体复用与动态图标路径。 |
| P1 · 日志路径校验未统一拒绝异常 Windows 路径形态 | [PrivacyLog.cs:71](../src/CodexProxyManager/PrivacyLog.cs#L71) | 限制驱动器相对、设备、ADS 与重解析路径；无法查明属性时拒绝，允许正常但还不存在的路径。隐私回归验证轮转/定向清理和异常形态，不触碰其他文件。 |
| P1 · 首次运行诊断、脱敏导出边界 | [Diagnostics.cs:58](../src/CodexProxyManager/Diagnostics.cs#L58)、[Diagnostics.cs:77](../src/CodexProxyManager/Diagnostics.cs#L77)、[DiagnosticsForm.cs:191](../src/CodexProxyManager/DiagnosticsForm.cs#L191) | 仅解压管理器时，诊断之前可能尝试读取另一份安装的设置或给出泛化错误。现在缺核心或设置时给首次配置说明，且不读外部档案、不探测端口；导出只写脱敏报告，先写同目录临时文件再替换/移动，拦截 ADS。[DiagnosticsTests.cs:14](../tests/CodexProxyManager.Tests/DiagnosticsTests.cs#L14) 验证损坏设置夹具未被读取或改写，以及中文/空格路径、BOM 和导出内容。 |
| P1 · 导入预览的 owner-draw 清底不一致 | [ImportPreviewForm.cs:85](../src/CodexProxyManager/ImportPreviewForm.cs#L85)、[ImportPreviewForm.cs:95](../src/CodexProxyManager/ImportPreviewForm.cs#L95) | 两个绘制入口显式按宿主不透明底色清底；原数据绑定、取消与确认快照不变。离线套件通过列表脏缓冲像素断言和导入预览渲染/取消/快照。未把此加固表述为已观察到的导入预览鬼影。 |

## 3. 实测证据

标注“两种”的命令分别在 PowerShell 7.6.9 与 Windows PowerShell 5.1.26100.9818 下执行；其它脚本在 PowerShell 7 中执行。保留产物的开关仅用于本地验收。

| 环境 | 命令或实际操作 | 结果 |
| --- | --- | --- |
| 两种 | 用各自的 `System.Management.Automation.Language.Parser.ParseFile` 解析 11 个脚本 | 0 个语法错误。 |
| PS 7 | `./scripts/build.ps1 -OutputDirectory <隔离目录>` | Windows 自带 Framework64 `csc.exe`，C# 5、`/warn:4 /warnaserror+`，0 错误、0 警告。测试源码同样以警告视为错误编译。未覆盖既有 EXE。 |
| PS 7 | `./scripts/audit-release.ps1`；`git diff --check` | 84 个非忽略的工作区候选文件通过发布审计，Git 差异检查通过。审计范围是工作区字节，不含 Git 历史。 |
| 两种 | `./scripts/test-release-safety.ps1 -KeepArtifacts` | 通过。覆盖受控发布输入、路径逃逸与安全门禁的拒绝路径。 |
| PS 7 | `./scripts/test.ps1 -UnitOnly -KeepArtifacts` | `ALL UNIT TESTS PASSED`。含首启诊断、状态机、导入、策略、进程、脱敏、UI、渲染与资源回归。 |
| PS 7 | `./scripts/test.ps1 -KeepArtifacts` | `ALL REGRESSIONS PASSED`。真实 Mihomo 仅连接隔离回环夹具：嵌套 fallback 主节点失效、转备用、恢复；两次恢复的目标夹具 PID 不变；看门狗正确区分陈旧身份；测试前后 Windows Internet Settings 字节一致。 |
| 两种 | `./scripts/test-package.ps1 -KeepArtifacts` | 通过。同一白名单产物、固定依赖、严格 ZIP 条目/哈希、输出 junction 哨兵、中文/空格路径随包源码重编译。 |
| 两种 | `./scripts/test-layout.ps1 -KeepArtifacts` | 通过。测试数据迁移、回退/备份、运行夹具保护；只处理测试夹具。 |
| PS 7 | `./scripts/package.ps1 -OutputDirectory artifacts/releases/public-v1.2.3 -KeepArtifacts` | 在门禁通过后产生最终 ZIP 与校验文件；未覆盖已有发布包。 |
| PS 7 | `Get-FileHash -Algorithm SHA256`、查 ZIP 清单并在中文/空格路径独立解包 | ZIP 哈希与 sidecar 一致；ZIP 使用正斜杠；`manifest.json` 的 102 项逐一验哈希，加清单自身共 103 个文件。校验随包源码/文档与验收时工作区字节一致，且没有捆绑代理核心或用户配置。 |
| PS 7 · 实际 WinForms | 用 ZIP 内 EXE 依次运行 `--guide`、`--diagnostics`、`--preview`、`--applications-preview`、`--profiles-preview`；检查窗口句柄/标题并关闭 | 5 个窗口都出现并以 0 退出，代理设置对照不变，未启动代理或目标应用。解包目录没有其它已安装副本的运行资源；不等同于全新 Windows 镜像。 |
| PS 7 · 解包源码 | 从解压后的随包源码独立编译、再跑 `./scripts/test.ps1 -UnitOnly -KeepArtifacts` | 独立编译成功；`ALL UNIT TESTS PASSED`。 |

产物（仓库相对位置）：

- `artifacts/releases/public-v1.2.3/CodexProxyManager-v1.2.3-manager-only.zip`，778,707 字节。
- `artifacts/releases/public-v1.2.3/CodexProxyManager-v1.2.3-manager-only.zip.sha256`，109 字节。
- ZIP SHA-256：`ae9ea3c857e9c1e9399de38e56f6da83de13de4f87e5beab3be23a1f81e8ffab`。

包为 **manager-only**：无自带 Mihomo 或代理节点。初次使用需按引导准备兼容核心，或连接已运行的本地 HTTP 代理/兼容控制接口，具体取决于所选档案。不应把压缩包冒烟误解为开箱附带代理服务。

## 4. 安全、隐私、资源与体验

- **依赖与写入边界。** 唯一随包第三方托管依赖 YamlDotNet 16.3.0（MIT），许可与第三方说明在包内；DLL 固定 SHA-256 校验通过：`9172f0758ed76963e0ede3b5ca9a1fb5b82f64c7e7a92cb3a6de39efa933a668`。用夹具覆盖路径穿越、重解析点、ADS、回环限定及日志定向清理，没有用真实订阅、控制密钥、节点或其他在用代理来验证。边界保持进程级，不启用 Windows 系统代理，不自动启动或关闭目标应用。
- **截图与日志隐私。** 用合成标记检查概览、节点、应用/档案弹窗、托盘文案、内联反馈、节点右键菜单、诊断摘要和导出；在受测界面和产物中没有出现对应的私人字段。另对最终 ZIP 的 103 个条目扫描已知私有标记，匹配数为 0。切换动作仍由 `ListViewItem.Tag` 取身份，不把遮罩名用作节点键。固定事件日志轮转与定向清理通过；没有将结论推广到 Windows 通知历史、其他应用的 UI 或使用者主动选择的真实导出文件名。
- **会话边界。** `CleanupPending` 显式保留清理所有权；主面板/托盘恢复动作、诊断跳过、隐私与配置入口保护仍在。免重启恢复只承诺原先已按匹配端口/隐私参数启动的兼容应用；测试保持的是受控夹具 PID，不是对任意运行中 Chromium/Electron 进程的接管。
- **绘制与资源。** [UiChrome.cs:52](../src/CodexProxyManager/UiChrome.cs#L52) 获取临时原生 HICON、克隆托管 `Icon`、在 `finally` 调用 `DestroyIcon`；托盘只在灰/绿/琥珀状态类别变更时换图标，释放旧图标，退出释放最后实例。DWM 先用属性 20，失败回退 19，缺 API 或错误静默降级；实测本机 20 的深/浅切换，旧值回退由注入回归覆盖。审查控件底色、画刷/画笔、菜单/字体、计时器、进程及 WMI 对象所有权；脏缓冲测试通过，未执行数小时的 GDI/USER 句柄压力基线。
- **档案、节点与输入。** 5 类档案来源按配置与 UI 夹具验收，使用合成 YAML、URI 与回环控制接口；实测有界导入、取消不落盘、确认按快照、保存异常保护和待处理时 Esc 防误触。节点夹具覆盖筛选/排序/收藏/延迟/切换、双击、Enter、右键、列头与搜索 Esc；Mihomo 集成另实测真实进程的嵌套组故障恢复，不把本地夹具结果当作外部服务的网络可用性结论。
- **目视抽查。** 检查了最终离屏截图的深/浅主面板样本、清理等待状态、节点页、诊断摘要与应用弹窗。检查点为状态圆点、反馈条、文字与布局、列表底色及遮罩，没有发现明显残影或截断；未把离屏窗口当成 DWM 标题栏和 Windows 托盘真机截图。加载态、诊断计数、关闭语义另有行为断言。

## 5. 保留 P2：建议 Antigravity 终审或后续验证

1. 在真实 Windows 10/11、多显示器混合 DPI、系统高对比度环境手查标题栏、菜单焦点、托盘通知显示及布局；加一轮长时间来回切主题、开关弹窗及三态反复切换的 GDI/USER 句柄曲线。当前只证明所测环境与资源所有权测试通过。
2. 若准备对外扩大支持声明，可用干净 Windows VM 走完整首次配置，并选受控真实 Chromium/Electron、订阅及节点各做一次手工场景；目前没有对真实外网节点、用户机器后台程序共存或每种 Electron 版本作出承诺。
3. 后续评估 Authenticode 签名、构建可复现性与版本验收归档；本轮用清单和 SHA-256 验证交付完整性，不以它们替代签名和来源信任。

## 6. Git 状态与发布交接

`git status --short --branch`：`main...origin/main`，HEAD 仍为 `d604220`；39 个已跟踪文件修改、无暂存和无已跟踪文件删除。两份新增未跟踪文件是产品源码 `src/CodexProxyManager/UiChrome.cs` 和本报告。已按仓库规则忽略二进制与验收临时产物，不纳入 Git。注意：后续正式提交时务必把 `UiChrome.cs` 明确纳入源码提交，避免只提交现有已跟踪差异。

`git diff --stat` 的末行（不含未跟踪文件）：`39 files changed, 1083 insertions(+), 211 deletions(-)`。其中 7 份说明、6 个脚本、20 个已跟踪产品源码和 6 个测试源码文件变更；本统计包含 Antigravity 已复审的 9 项 UX 基线，不等于本轮审查补丁独立体量。

本地验收与候选产物已就绪。**请维护者与 Antigravity 终审并明确确认后，再执行提交、`v1.2.3` 标签、推送与 GitHub Release 发布。**
