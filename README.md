<div align="center">

# Codex Proxy Manager

**面向 Windows 的轻量级应用隔离代理管理器**  
让 Codex 及兼容桌面应用走独立代理入口，而不改动 Windows 系统代理或全局环境变量。

[![Release v2.0.0](https://img.shields.io/badge/release-v2.0.0-2563EB?style=flat-square)](https://github.com/Aenica-Rinko/codex-proxy-manager/releases/tag/v2.0.0)
[![Platform](https://img.shields.io/badge/platform-Windows%20x64-0F172A?style=flat-square)](#-快速上手)
[![Runtime](https://img.shields.io/badge/.NET%20Framework-4.7.2%2B-2563EB?style=flat-square)](#-快速上手)
[![License](https://img.shields.io/badge/license-GPL--3.0--only-16A34A?style=flat-square)](LICENSE)

[快速入门](docs/QUICKSTART.md) · [详细手册](docs/USER_GUIDE.md) · [策略组说明](docs/STRATEGY_GROUPS.md) · [隐私与安全](docs/PRIVACY.md) · [架构设计](docs/ARCHITECTURE.md) · [更新日志](docs/RELEASE_NOTES.md)

</div>

---

> [!NOTE]
> 本项目由 **Rinko** 独立维护，采用 **GPL-3.0-only** 开源许可。它**不是 OpenAI 官方产品**，不提供任何代理节点、订阅、账号或第三方代理核心。

## 为什么选择它？

日常使用 Codex 或其他桌面 AI 客户端时，启用系统全局代理往往会影响浏览器、商店、游戏或内网软件的网络路径。**Codex Proxy Manager** 采用**应用级进程启动隔离**方案：

- **零系统侵入**：通过应用启动参数与子进程环境变量指定本地独立代理入口，正常启停**不修改 Windows 系统代理与全局环境变量**。
- **极简原生桌面**：原生 Windows 桌面程序，零重型框架依赖，一套统一的深/浅双主题 Bento 卡片界面，支持全键盘快捷操作。
- **开箱可审计**：无需安装 Visual Studio 或第三方构建链，直接用 Windows 自带 `.NET Framework` 编译器即可从源码重建，附带完整的安全扫描与回归测试。
- **诚实的安全边界**：不伪装“全局透明拦截”，也不把参数请求宣称为“零泄漏认证”；所有状态、连通性与隐私边界均如实展示。

---

## 核心特性

### 界面与桌面体验
- **一体化 WebView2 现代工作区**：六大内嵌工作区（连接概览、节点与策略、管理应用、代理档案、隐私与诊断、外观与帮助），告别高频弹窗；支持 60fps 实时上下行流量波形图（Sparkline）、节点卡片/表格双视图与策略组内嵌钻取。
- **四套主题预设 × 系统深浅同步**：支持「曜石靛蓝 / 翡翠终端 / 北欧灰蓝 / 温润纸墨」与跟随 Windows 系统 / 深色 / 浅色三态切换、舒适/紧凑密度，自动同步 Windows 原生 DWM 标题栏。
- **高效键盘流与托盘遥控**：新增全局 `Ctrl+K` 命令面板（直达切页、切节点、切应用/档案、测速与主题切换），托盘右键支持收藏节点与空闲应用快切；缺失 WebView2 Runtime 或传入 `--legacy-ui` 时自动回退到 WinForms 界面。
- **启动前就绪检查与会话记录**：自动识别缺失组件、未运行、可免重启恢复或后台残留进程状态，保留仅驻留内存的最近 100 条脱敏会话事件；打开管理器绝不自动拉起目标应用。

### 代理接入与策略管理
- **五种代理来源**：支持订阅 URL、分享链接 / Base64、本地 YAML/YML/TXT 文件导入、本地 HTTP/SOCKS5 上游以及外部 Clash / Mihomo 控制接口。
- **本地 YAML 完整拓扑保留**：离线校验与预览确认后再保存快照；保留内联节点、`select` / `fallback` / `url-test` / `load-balance` 策略组及组间引用，同时隔离源文件的 TUN、DNS、端口与全局规则。
- **自动化运维**：支持节点延迟并行测速、手动切换、收藏筛选、可选启动后自动选优、远程订阅刷新以及嵌套选择组防抖自动故障切换。

### 应用管理、进程核查与隐私控制
- **多应用独立配置**：内置 Codex 自动定位，支持添加其他兼容 Chromium / Electron 或代理环境变量的桌面应用，各自绑定独立代理档案（当前每次运行一个应用会话）。
- **后台进程检测与确认结束**：内置每 5 秒只读扫描，区分主窗口与后台残留进程；仅在用户二次确认后按 **PID + 启动时间 + 完整路径** 三重核验结束快照中的进程，保护管理器自身与代理核心。
- **分级隐私与脱敏诊断**：按应用可选请求 WebRTC 非代理 UDP 限制、浏览器 DNS 限制与关闭 QUIC；支持一键隐藏敏感信息的**截图隐私模式**、固定模板轮转日志、隔离本地浏览器 WebRTC 行为测试以及可导出的只读脱敏诊断报告。

---

## 接入方式对照

| 你已有的资源 | 在管理器中选择 | 是否需要运行其他代理软件 | 节点在哪里切换 |
| :--- | :--- | :---: | :--- |
| 订阅地址 | **订阅 URL** | 不需要 | 本管理器 |
| 单个或多个节点链接 | **分享链接 / Base64** | 不需要 | 本管理器 |
| 本机 Clash / Mihomo 配置文件 | **本地文件导入** | 不需要（上游指向本机除外） | 本管理器 |
| 现有代理软件的本地端口 | **本地 HTTP / SOCKS5** | 需要 | 上游代理软件 |
| 现有软件的本机控制接口 | **外部 Clash / Mihomo API** | 需要 | 本管理器可控制其策略组 |

> 协议解析交由用户自行准备的 Mihomo 核心处理（如 VLESS、VMess、Shadowsocks、Trojan、Hysteria2、TUIC 等）。即使连接外部客户端，当前版本仍需在 `runtime/` 准备好核心与规则库。

---

## 快速上手

### 方式一：下载预编译管理器包

前往 [GitHub Releases](https://github.com/Aenica-Rinko/codex-proxy-manager/releases/tag/v2.0.0) 下载 `CodexProxyManager-v2.0.0-manager-only.zip` 与同名 `.sha256` 校验文件：

- v2.0 默认使用 Edge WebView2 界面，含六个工作区、命令面板与系统/深/浅主题。无 Runtime 或初始化失败时回退到 WinForms；可用 `--legacy-ui` 主动选择旧界面。
- `--preview` 使用隔离的模拟数据，不读取真实配置、不启动代理；`--preview --legacy-ui` 预览旧界面。`--ui-devtools` 仅用于开发，日常不要开启。
- 前端文件编译进 EXE，不启动 HTTP 服务，不需要 Node、npm 或 .NET SDK。解压后保留全部同级 DLL；可用 `source/scripts/build.ps1` 离线重新编译。

1. 完整解压到可写目录（保留 EXE 同级的 `YamlDotNet.dll`，切勿在压缩包内直接运行）。
2. 参考 [快速入门](docs/QUICKSTART.md) 自行准备 Windows x64 版 **Mihomo 核心**（`runtime/mihomo.exe`）及规则库（`runtime/data/GeoSite.dat`、`runtime/data/geoip.metadb`）。
3. 双击 `CodexProxyManager.exe`，完成组件检查并在「代理档案」中导入你自己的代理来源。
4. 先保存工作并完全退出普通方式打开的目标应用，再点击顶部 **“启动应用并连接”**。

### 方式二：从源码直接构建

环境要求：**Windows x64** 与 **.NET Framework 4.7.2+**（无需安装 .NET SDK 或 Visual Studio）。

```powershell
# 编译输出到 app/CodexProxyManager.exe
.\scripts\build.ps1

# 运行离线单元测试（含 UI、安全与状态机回归）
.\scripts\test.ps1 -UnitOnly
```

构建完成后，运行 `app/CodexProxyManager.exe`（或双击根目录快捷方式）即可启动。

---

## 运行机制与重要边界

<details open>
<summary><strong>点击展开 / 收起：免重启恢复前提与使用限制</strong></summary>

1. **免重启恢复代理的前提**：首次必须从本管理器点击 **“启动应用并连接”**。之后在应用保持运行时，点击 **“停止代理”**，再次点击即可显示 **“恢复代理”** 而无需重启应用（要求应用为兼容的 Chromium / Electron 主进程，且代理端口与隐私启动参数未变化）。
2. **不支持中途接管普通启动的进程**：通过开始菜单或桌面图标直接打开的应用无法在运行途中补上启动参数；环境变量模式或参数无法核实时仍需退出后由管理器重新启动。若关闭窗口后仍有后台进程驻留，可在「连接概览」中使用 **“检测 / 结束应用进程”** 核查。
3. **停止代理 ≠ 自动直连**：点击“停止代理”仅停止本项目的独立核心，不会强制关闭目标应用，也不会清除应用已有的代理启动参数。
4. **速度与延迟说明**：面板“速度”指当前实时流量速率而非线路最大带宽；“测试延迟”不代表下载测速或目标站点一定可登录。
5. **共存与环境边界**：此前反馈的 Microsoft Store / 游戏变慢已解决；维护者确认当时是本地网速问题（对照排障方法仍保留于 [COEXISTENCE_TEST.md](docs/COEXISTENCE_TEST.md)）。如本机同时运行其他代理软件的系统代理或 TUN，本项目不会替你修改它们；独立干净 Windows 与真实多屏高 DPI 专项验证仍在持续完善中。

</details>

---

## 目录结构与隐私存储

| 路径 | 用途 | 是否进入 Git 仓库 |
| :--- | :--- | :---: |
| `src/` · `tests/` · `scripts/` · `docs/` | 产品源码、测试套件、自动化构建/安全脚本与文档 | 是 |
| `app/` | 本地编译生成的可执行文件与随附文档 | 否（本地运行） |
| `artifacts/` | 本地打包产物与历史可恢复归档 | 否（本地产物） |
| `%LOCALAPPDATA%\CodexProxyManager` | 真实设置、订阅、节点档案、收藏、主题与运行日志 | **严禁上传** |

> [!WARNING]
> 本地用户数据目录中的配置与日志**并非加密保险箱**，订阅地址、节点名称与控制密钥均属于敏感信息。反馈问题前请使用内置的**脱敏诊断报告**与**截图隐私模式**，切勿上传私人目录或原始日志。

---

## 文档导航

| 文档 | 内容说明 |
| :--- | :--- |
| [docs/QUICKSTART.md](docs/QUICKSTART.md) | 首次运行组件准备、目录摆放与常见排障 |
| [docs/USER_GUIDE.md](docs/USER_GUIDE.md) | 界面操作、快捷键、后台进程管理与自动化策略 |
| [docs/STRATEGY_GROUPS.md](docs/STRATEGY_GROUPS.md) | 本地 YAML 策略组保留、引用关系与自动故障切换 |
| [docs/PRIVACY.md](docs/PRIVACY.md) | 隐私参数边界、日志策略、截图模式与隔离浏览器测试 |
| [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) | 模块划分、进程隔离机制、状态协调器与后端演进方向 |
| [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md) | 构建脚本、测试矩阵与贡献流程 |
| [docs/RELEASE_NOTES.md](docs/RELEASE_NOTES.md) | 完整版本更新历史与升级说明 |

---

## 反馈与许可证

- **问题反馈**：请先阅读 [排障指南](docs/QUICKSTART.md)，确认未解决后在 [GitHub Issues](https://github.com/Aenica-Rinko/codex-proxy-manager/issues) 提交版本号、复现步骤与脱敏诊断报告。
- **开源许可**：Copyright (c) 2026 **Rinko**。本项目自研源码、脚本与文档遵循 **GNU GPL v3.0（GPL-3.0-only）**，详见 [LICENSE](LICENSE)。第三方组件版权与许可见 [THIRD_PARTY_NOTICES.md](docs/THIRD_PARTY_NOTICES.md)。
