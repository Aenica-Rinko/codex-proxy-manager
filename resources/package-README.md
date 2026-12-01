# Codex Proxy Manager

Windows 应用专用代理管理器 · v2.0.1 本地候选 · Rinko · GPL-3.0-only（含 WebView2 链接附加许可）。

双击本目录的 **CodexProxyManager.exe** 打开管理面板。打开面板不会自动启动代理或目标应用；主按钮按检查结果显示“启动应用并连接”“恢复代理”或处理说明。只有主动点击启动／恢复才开启会话。

## 第一次使用

1. 完整解压，保留 EXE 旁的 `YamlDotNet.dll`；需要 .NET Framework 4.7.2 或更高版本，不要在 ZIP 中直接运行。
2. 按 [快速入门](docs/QUICKSTART.md) 自行准备 `runtime/mihomo.exe`、`runtime/data/GeoSite.dat` 和 `runtime/data/geoip.metadb`。
3. 在管理器中导入自己的代理来源；本包不提供节点、订阅、账号或代理核心。
4. 在「管理应用」选择模式并按主面板提示开启。Chromium 或环境变量模式首次启动前，请先保存工作并完全退出普通方式打开的应用。

本地文件入口：代理档案 → 节点来源 → 本地文件导入 → 选择 YAML/YML/TXT → 校验并预览导入 → 确认导入。取消不会新增档案，确认保存同一份已校验快照。保留内联节点、策略组及引用，不采用源文件的 TUN、DNS、监听端口和全局规则。依赖远程／外部文件 provider 的组需要先展开；其他客户端 JSON 不支持。原文件不修改，旧档案需重新导入才能采用新功能。详见 [策略组与故障切换](docs/STRATEGY_GROUPS.md)。

- **Chromium / Electron**：内置 Codex 固定此模式。先从管理器启动；兼容应用保持运行且原入口和隐私参数匹配时，可免重启恢复。
- **环境变量**：用于会读取代理环境变量的应用；不能对运行中的进程补加变量，需从管理器启动。
- **应用内置代理**：适用于 Telegram Desktop、qBittorrent 等能手动设置代理的客户端。在客户端内填入管理器所示本地 SOCKS5 / HTTP 入口后，即使应用已在运行，也可点击“开启代理接入”，无需重启。截图隐私模式会隐藏入口。管理器不会替你改写客户端设置。

停止代理不关闭应用，也不自动直连。本地入口可用不代表客户端已走代理或隐私验证通过。详见 [使用手册](docs/USER_GUIDE.md)。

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

v2.0.1 候选可在应用设置中选择独立安装目录的子进程范围。配置前请先退出该应用和残留的后台子进程。见 `docs/USER_GUIDE.md`。

[详细手册](docs/USER_GUIDE.md) · [版本说明](docs/RELEASE_NOTES.md) · [项目与反馈](https://github.com/Aenica-Rinko/codex-proxy-manager)
