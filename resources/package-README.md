# Codex Proxy Manager

Windows 多应用代理管理器 · v2.1.0 · Rinko · GPL-3.0-only（含 WebView2 链接附加许可）。

双击本目录的 **CodexProxyManager.exe** 打开管理面板。点击“启动代理”只启动核心，再按需选择“带代理启动应用”。退出应用不会停止核心。

## 第一次使用

1. 完整解压，保留 EXE 旁的 `YamlDotNet.dll`；需要 .NET Framework 4.7.2 或更高版本，不要在 ZIP 中直接运行。
2. 按 [快速入门](docs/QUICKSTART.md) 自行准备 `runtime/mihomo.exe`、`runtime/data/GeoSite.dat` 和 `runtime/data/geoip.metadb`。
3. 在管理器中导入自己的代理来源；本包不提供节点、订阅、账号或代理核心。
4. 默认「应用隔离」：在「管理应用」勾选需要放行的多个应用，它们共享当前代理档案。若手动改选「系统代理」，则核心就绪后接管 Windows 手动代理；该模式影响所有遵循系统代理的程序，不使用启用列表限制流量。

本地文件入口：代理档案 → 节点来源 → 本地文件导入 → 选择 YAML/YML/TXT → 校验并预览导入 → 确认导入。取消不会新增档案，确认保存同一份已校验快照。保留内联节点、策略组及引用，不采用源文件的 TUN、DNS、监听端口和全局规则。依赖远程／外部文件 provider 的组需要先展开；其他客户端 JSON 不支持。原文件不修改，旧档案需重新导入才能采用新功能。详见 [策略组与故障切换](docs/STRATEGY_GROUPS.md)。

- **Chromium / Electron**：内置 Codex 固定此方式。首次通过“带代理启动应用”启动；兼容应用保持运行且原入口与参数匹配时，重新开启核心无需重启应用。
- **环境变量**：用于会读取代理环境变量的应用；不能对运行中的进程补加变量，需从管理器启动。
- **应用内置代理**：在 Telegram Desktop、qBittorrent 等客户端中填入管理器显示的本地 SOCKS5 / HTTP 入口，不需要重启已在运行的客户端。截图隐私模式隐藏入口；管理器不替你改写客户端设置。

停止代理不关闭应用；系统代理模式仅在恢复条件满足时恢复原 Windows 设置。若出现“清理未完成”，点击“重试停止代理”。本地入口可用不证明客户端已经走代理。详见 [使用手册](docs/USER_GUIDE.md)。

## 目录说明

- `CodexProxyManager.exe`：唯一启动入口，版本更新不再更改文件名。
- `YamlDotNet.dll`：随包提供的固定版本 YAML 解析库；许可证位于 `third_party/YamlDotNet/LICENSE.txt`。
- `Microsoft.Web.WebView2.Core.dll`、`Microsoft.Web.WebView2.WinForms.dll`、`WebView2Loader.dll`：随包提供的固定版 x64 SDK 文件。许可证位于 `third_party/WebView2/LICENSE.txt`；系统 Runtime 不随包。
- `runtime/`：用户自行准备的核心和规则文件。
- `docs/`：使用、隐私、升级及技术文档。
- `tools/`：需要时手动使用的网络恢复工具，不会自动执行。
- `source/`：发布 ZIP 随附的完整对应源码与构建脚本；本地源码构建时，源码仍在仓库中，不重复复制进 app。
- `LICENSE`：完整 GPL 许可证；`manifest.json`：发布 ZIP 的文件校验清单。

个人设置、节点和日志仍保存在 `%LOCALAPPDATA%\CodexProxyManager`，不会随 EXE 改名而迁移或删除。不要上传这个私人数据目录。

## 注意

“管理应用”可保存 WebRTC 直连限制请求，以及可选浏览器 DNS 限制和关闭 QUIC。保存后完全退出目标应用，再手动启动。效果依赖应用支持，Electron/Codex 可能忽略参数；详见 [隐私说明](docs/PRIVACY.md)。

v0.11.0 使用固定左侧导航与顶部启动/停止操作。“隐私保护”中查看请求状态、运行兼容浏览器的隔离本地测试、管理日志；右下角“截图隐私模式”隐藏界面私人信息。新日志默认减少留存，但旧日志没有被追溯脱敏。没有凭据加密或系统级防直连保证。

v2.0 默认打开 WebView2 工作区。按 Ctrl+K 打开命令面板；节点可双击或按 Enter 切换，右键打开操作。若显示“清理未完成”，请点击“重试停止代理”。没有 Runtime 时自动使用旧版界面，也可传入 `--legacy-ui`；`--preview` 只加载模拟数据。没有安装器、自动更新或代码签名；不要为了运行本项目关闭系统安全保护。

v2.1.0 支持多应用同时隔离代理、核心独立常驻与可选系统代理，并可在应用设置中为 Antigravity / VS Code / Cursor 等开启同安装目录子进程范围，或为 Telegram 等选择应用内置代理模式。配置子进程范围前请先退出该应用和残留的后台子进程。详见 `docs/USER_GUIDE.md`。

[详细手册](docs/USER_GUIDE.md) · [版本说明](docs/RELEASE_NOTES.md) · [项目与反馈](https://github.com/Aenica-Rinko/codex-proxy-manager)
