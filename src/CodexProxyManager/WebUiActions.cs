// Copyright (c) 2026 Rinko
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CodexProxyManager
{
    internal sealed class WebUiActions
    {
        private readonly WebUiShellForm host;
        private readonly string project, root;
        private readonly Func<StartupProfile> startup;
        private readonly Func<NodeControlService> nodeService;
        private readonly Func<DiagnosticInput> diagnostic;
        private readonly Action<Action<ManagerSettings>> change;
        private readonly Action<ProfileDraft> add;
        private readonly Func<Action, Task> groupChange;
        private readonly Func<string, Task<string>> launch;
        private readonly ProfileService profiles;
        private readonly ReviewedProcessCache processes = new ReviewedProcessCache();
        private readonly UiOperation operation = new UiOperation();
        private string selectedExecutable, importToken, processAppId;
        private LocalImportPreview importPreview;
        private DiagnosticReport lastReport;
        private int importRevision;

        internal WebUiActions(WebUiShellForm host, string project, string root, Func<StartupProfile> startup,
            Func<NodeControlService> nodeService, Func<DiagnosticInput> diagnostic, Action<Action<ManagerSettings>> change,
            Action<ProfileDraft> add, Func<Action, Task> groupChange, Func<string, Task<string>> launch)
        {
            this.host = host; this.project = project; this.root = root; this.startup = startup;
            this.nodeService = nodeService; this.diagnostic = diagnostic; this.change = change; this.add = add;
            this.groupChange = groupChange; this.launch = launch; profiles = new ProfileService(project, root);
            host.ScreenshotEnabled += ClearPrivate;
            host.Disposed += delegate { ClearPrivate(); operation.Dispose(); };
        }
        private void ClearPrivate()
        { selectedExecutable = null; CancelImport(); ClearProcesses(); }
        private void CancelImport() { importRevision++; importPreview = null; importToken = null; }
        private void ClearProcesses() { processAppId = null; processes.Clear(); }

        internal void Register()
        {
            WebUiBridge bridge = host.Bridge;
            RegisterAppConfiguration(bridge, () => profiles.Read(), () => startup().ProfileId, change,
                () => selectedExecutable, delegate { selectedExecutable = null; ClearProcesses(); });
            RegisterAppLaunch(bridge, launch);
            bridge.AddAsync("apps.status", async delegate
            {
                var snapshot = startup().Applications;
                return await Task.Run(() => AppStatuses(snapshot));
            }, true);
            bridge.Add("apps.pickExe", delegate
            {
                selectedExecutable = Pick("应用程序 (*.exe)|*.exe", "选择应用程序");
                return selectedExecutable;
            }, true, idle: true, work: true);
            bridge.Add("apps.activate", delegate(RpcArgs args)
            {
                string id = args.Text("id", 128);
                change(value => SetActiveApplication(value, id)); ClearProcesses(); return null;
            }, true, idle: true, work: true);
            bridge.Add("apps.delete", delegate(RpcArgs args)
            {
                string id = args.Text("id", 128);
                if (id == "codex" || !Confirm("删除应用", "从本管理器移除此应用？不会卸载或结束该应用。")) return false;
                change(value =>
                {
                    if (value.Applications.RemoveAll(item => item.Id == id) != 1) throw new InvalidDataException();
                    if (value.ActiveApplicationId == id) value.ActiveApplicationId = "codex";
                });
                ClearPrivate(); return true;
            }, true, idle: true, work: true);
            bridge.AddAsync("apps.scan", async delegate(RpcArgs args)
            {
                ClearProcesses();
                string id = args.Text("id", 128);
                ManagedApplication selected = ReadApplication(id);
                ApplicationProcessScan result = await Task.Run(() => ApplicationProcesses.Scan(ApplicationConfiguration.ResolveExecutable(selected)));
                if (host.IsDisposed || host.ScreenshotPrivacy) return null;
                processAppId = id;
                return processes.Replace(result);
            }, true, idle: true, work: true);
            bridge.Add("apps.terminateProcess", delegate(RpcArgs args)
            {
                string app = args.Text("app", 128);
                if (processAppId != app) throw new InvalidOperationException();
                string path = ApplicationConfiguration.ResolveExecutable(ReadApplication(app));
                ApplicationProcess item = processes.Consume(args.Text("token", 32), args.Number("pid", 1, Int32.MaxValue), path);
                if (!Confirm("结束应用进程", "请先保存工作。仅结束下列已核验进程，不结束进程树：\r\nPID " + item.Id + " · " +
                    new DateTime(item.Started, DateTimeKind.Utc).ToLocalTime().ToString("G") + "\r\n" + path)) return "已取消";
                if (!host.CanApplyConfiguration || processAppId != app || !String.Equals(path,
                    ApplicationConfiguration.ResolveExecutable(ReadApplication(app)), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException();
                return ApplicationProcesses.Terminate(item, path, Path.Combine(project, "runtime", "mihomo.exe")).ToString();
            }, true, idle: true, work: true);
            bridge.Add("profiles.activate", delegate(RpcArgs args)
            {
                string id = args.Text("id", 128);
                change(value => ProfileService.Activate(value, id)); return null;
            }, true, idle: true, work: true);
            bridge.Add("profiles.delete", delegate(RpcArgs args)
            {
                string id = args.Text("id", 128);
                if (!Confirm("移除代理档案", "将档案从列表移除，保留原文件。是否继续？")) return false;
                change(value => ProfileService.Delete(value, id)); return true;
            }, true, idle: true, work: true);
            bridge.Add("profiles.automation", delegate(RpcArgs args)
            {
                bool fastest = args.Flag("fastest"), failover = args.Flag("failover");
                change(value => { value.AutoSelectFastest = fastest; value.AutoFailover = failover; }); return null;
            }, true, idle: true, work: true);
            bridge.AddAsync("profiles.probePort", async delegate(RpcArgs args)
            {
                string hostName = args.Text("host", 256); int port = args.Number("port", 1, 65535);
                return await Task.Run(() => ProfileService.ProbePort(hostName, port));
            }, true, idle: true, work: true);
            bridge.AddAsync("profiles.probeController", async delegate(RpcArgs args)
            {
                string url = args.Text("controller", 512), secret = args.Text("secret", 4096);
                return await Task.Run(() => ProfileService.ProbeController(url, secret));
            }, true, idle: true, work: true);
            bridge.AddAsync("profiles.previewImport", async delegate
            {
                CancelImport();
                int requested = importRevision;
                string filename = Pick("代理档案 (*.yaml;*.yml;*.txt)|*.yaml;*.yml;*.txt", "选择本地代理档案");
                if (filename == null) return null;
                LocalImportPreview snapshot = await Task.Run(() => profiles.Analyze(filename));
                if (!host.CanApplyConfiguration || requested != importRevision) return null;
                importPreview = snapshot; importToken = Guid.NewGuid().ToString("N");
                return new { token = importToken, nodes = snapshot.NodeCount, groups = snapshot.GroupCount, entry = snapshot.EntryGroup,
                    rows = snapshot.Topology == null ? new string[0][] : snapshot.Topology.DescribeGroups().ToArray() };
            }, true, idle: true, work: true);
            bridge.Add("profiles.cancelImport", delegate { CancelImport(); return null; }, true);
            bridge.Add("profiles.add", delegate(RpcArgs args)
            {
                string kind = args.Text("kind", 20);
                var draft = new ProfileDraft { Name = args.Text("name", 120), Kind = kind };
                switch (kind)
                {
                    case "subscription": draft.Value = args.Text("value", 16384).Trim(); break;
                    case "share-links": draft.Value = args.Text("value", LocalFileImport.MaximumBytes).Trim(); break;
                    case "local-upstream": case "external-mihomo":
                        draft.Host = args.Text("host", 256).Trim(); draft.Port = args.Number("port", 1, 65535);
                        draft.Protocol = args.Text("protocol", 10, true); draft.Username = args.Text("username", 512, true);
                        draft.Password = args.Text("password", 4096, true); draft.Controller = args.Text("controller", 512, true);
                        draft.Group = args.Text("group", 512, true); draft.Secret = args.Text("secret", 4096, true);
                        break;
                    case "local-file":
                        if (importPreview == null || importToken != args.Text("token", 32)) throw new InvalidOperationException();
                        draft.Preview = importPreview; break;
                    default: throw new InvalidOperationException();
                }
                add(draft); CancelImport(); return null;
            }, true, idle: true, work: true);
            bridge.AddAsync("groups.get", async delegate
            {
                NodeControlService client = nodeService();
                return await Task.Run(() => Groups(client.ReadGroups()));
            }, true, active: true, work: true);
            bridge.AddAsync("groups.select", async delegate(RpcArgs args)
            {
                NodeControlService client = nodeService();
                string group = args.Text("group", 4096), member = args.Text("member", 4096);
                await groupChange(() => client.Switch(group, member));
                return await Task.Run(() => Groups(client.ReadGroups()));
            }, true, active: true, work: true);
            bridge.Add("privacy.status", delegate
            {
                ManagedApplication app = startup().Application;
                return new { description = PrivacyProtection.Describe(app, diagnostic().SessionActive), canProbe = BrowserPrivacyProbe.Supports(app) };
            });
            bridge.AddAsync("privacy.probe", async delegate
            {
                ManagedApplication app = startup().Application;
                if (!BrowserPrivacyProbe.Supports(app)) throw new InvalidOperationException();
                var report = await operation.Run(token => BrowserPrivacyProbe.Run(app, token));
                return report.Message;
            }, true, idle: true, work: true);
            bridge.Add("privacy.clearLogs", delegate
            {
                if (!Confirm("清理本项目日志", "仅删除本管理器的固定日志文件，是否继续？")) return null;
                if (!host.CanApplyConfiguration) throw new InvalidOperationException();
                return (object)PrivacyLog.Clear(startup().LogsDirectory);
            }, true, idle: true, work: true);
            bridge.Add("privacy.openLogs", delegate
            {
                string directory = startup().LogsDirectory;
                if (!PrivacyLog.SafePath(directory) || !Directory.Exists(directory)) throw new IOException();
                using (var process = Process.Start(new ProcessStartInfo(directory) { UseShellExecute = true })) { }
                return null;
            }, true, work: true);
            bridge.AddAsync("diagnostics.collect", async delegate(RpcArgs args)
            {
                bool probe = args.Flag("probe");
                DiagnosticInput input = diagnostic();
                lastReport = await operation.Run(token => Task.FromResult(Diagnostics.Collect(input, probe, token)));
                return Report(lastReport);
            }, work: true);
            bridge.Add("diagnostics.export", delegate
            {
                if (lastReport == null) throw new InvalidOperationException();
                using (var dialog = new SaveFileDialog { Filter = "文本报告 (*.txt)|*.txt", DefaultExt = "txt",
                    FileName = "CodexProxyManager-diagnostics.txt", RestoreDirectory = true })
                {
                    if (dialog.ShowDialog(host) != DialogResult.OK) return false;
                    Diagnostics.WriteExport(dialog.FileName, lastReport);
                    return true;
                }
            }, work: true);
            bridge.Add("settings.components", delegate
            {
                List<string> missing = InstallationCheck.Missing(project, root);
                return new { mihomo = !missing.Any(x => x.EndsWith("mihomo.exe", StringComparison.Ordinal)),
                    geosite = !missing.Any(x => x.EndsWith("GeoSite.dat", StringComparison.Ordinal)),
                    geoip = !missing.Any(x => x.EndsWith("geoip.metadb", StringComparison.Ordinal)) };
            });
        }
        private string Pick(string filter, string title)
        {
            using (var dialog = new OpenFileDialog { Filter = filter, Title = title, CheckFileExists = true,
                Multiselect = false, RestoreDirectory = true, DereferenceLinks = false })
            {
                if (dialog.ShowDialog(host) != DialogResult.OK) return null;
                if (!PrivacyLog.SafePath(dialog.FileName)) throw new IOException();
                return dialog.FileName;
            }
        }
        private bool Confirm(string title, string message)
        { return !host.IsDisposed && MessageBox.Show(host, message, title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes; }
        private ManagedApplication ReadApplication(string id)
        {
            ManagedApplication app = profiles.Read().Applications.Find(value => value.Id == id);
            if (app == null) throw new InvalidDataException();
            return app;
        }
        internal static void RegisterAppConfiguration(WebUiBridge bridge, Func<ManagerSettings> read, Func<string> activeProfile,
            Action<Action<ManagerSettings>> change, Func<string> pickedExecutable, Action afterSave)
        {
            bridge.Add("configuration.get", delegate { return Configuration(read(), activeProfile()); }, true);
            bridge.Add("settings.proxyMode", delegate(RpcArgs args)
            {
                string mode = ApplicationConfiguration.ValidateProxyMode(args.Text("mode", 16));
                change(value => value.ProxyMode = mode);
                return null;
            }, true, idle: true, work: true);
            bridge.Add("apps.save", delegate(RpcArgs args)
            {
                string id = args.Text("id", 128, true);
                change(value =>
                {
                    ManagedApplication app = value.Applications.Find(item => item.Id == id);
                    if (app == null)
                    {
                        if (id.Length != 0) throw new InvalidDataException();
                        app = new ManagedApplication { Id = "app-" + Guid.NewGuid().ToString("N") };
                        value.Applications.Add(app);
                    }
                    if (app.Id != "codex")
                    {
                        app.Name = args.Text("name", 120).Trim();
                        if (args.Flag("usePickedExe"))
                        {
                            string selected = pickedExecutable();
                            if (selected == null) throw new InvalidOperationException();
                            app.Executable = selected;
                        }
                        app.LaunchMode = args.Text("launchMode", 12);
                        app.IncludeAppDirectoryChildren = args.Flag("includeAppDirectoryChildren", true);
                        app.ExtraProcessNames = ApplicationConfiguration.ParseExtraProcessNames(
                            args.Text("extraProcessNames", ApplicationConfiguration.ExtraProcessTextLimit, true));
                    }
                    if (args.Has("enabled")) app.Enabled = args.Flag("enabled");
                    app.LimitWebRtc = args.Flag("rtc"); app.RestrictBrowserDns = args.Flag("dns"); app.DisableQuic = args.Flag("quic");
                    if (app.Id != "codex" && !PrivacyLog.SafePath(app.Executable)) throw new IOException();
                    ApplicationConfiguration.Validate(app);
                });
                afterSave();
                return null;
            }, true, idle: true, work: true);
        }

        internal static void RegisterAppLaunch(WebUiBridge bridge, Func<string, Task<string>> launch)
        {
            bridge.AddAsync("apps.launch", async delegate(RpcArgs args)
            {
                if (!args.Only("id")) throw new InvalidDataException();
                return await launch(args.Text("id", 128));
            }, true, active: true, work: true);
        }

        private static object AppStatuses(IEnumerable<ManagedApplication> apps)
        {
            return (apps ?? new ManagedApplication[0]).Where(app => app.Enabled == true).Select(app =>
            {
                string status;
                try { status = ApplicationConfiguration.IsRunning(app) ? "检测到进程" : "未检测到进程"; }
                catch { status = "未能核实"; }
                return new { id = app.Id, status };
            }).ToArray();
        }

        internal static void SetActiveApplication(ManagerSettings value, string id)
        {
            if (!value.Applications.Exists(item => item.Id == id)) throw new InvalidDataException();
            value.ActiveApplicationId = id;
        }
        private static object Configuration(ManagerSettings value, string activeProfile)
        {
            return new { appId = value.ActiveApplicationId, profileId = activeProfile, proxyMode = value.ProxyMode,
                fastest = value.AutoSelectFastest, failover = value.AutoFailover,
                apps = value.Applications.Select(app => new { id = app.Id, name = app.Name, executable = app.Executable ?? "",
                    mode = app.LaunchMode, enabled = app.Enabled == true, rtc = app.LimitWebRtc != false, dns = app.RestrictBrowserDns, quic = app.DisableQuic,
                    includeAppDirectoryChildren = app.IncludeAppDirectoryChildren, extraProcessNames = app.ExtraProcessNames ?? new List<string>() }).ToArray(),
                profiles = value.Profiles.Select(p => new { id = p.Id, name = p.Name, kind = p.Kind }).ToArray() };
        }
        private static object Groups(IEnumerable<StrategyGroupInfo> groups)
        { return groups.Select(g => new { name = g.Name, kind = g.Type, current = g.Current, members = g.Members }).ToArray(); }
        private static object Report(DiagnosticReport report)
        {
            return new { pass = report.Rows.Count(r => r.Status == "通过"), warn = report.Rows.Count(r => r.Status == "注意"),
                skip = report.Rows.Count(r => r.Status == "跳过"), fail = report.Rows.Count(r => r.Status == "失败"),
                rows = report.Rows.Select(r => new { code = r.Code, state = r.Status, message = r.Message }).ToArray() };
        }

        internal static void RegisterPreview(WebUiShellForm host)
        {
            var bridge = host.Bridge;
            string appId = "sample", profileId = "basic";
            var value = new ManagerSettings {
                Applications = new List<ManagedApplication> {
                    new ManagedApplication { Id = "sample", Name = "示例应用", LaunchMode = "chromium", Enabled = true },
                    new ManagedApplication { Id = "env", Name = "示例命令行工具", LaunchMode = "environment", Enabled = false },
                    new ManagedApplication { Id = "native", Name = "示例原生客户端", LaunchMode = ApplicationConfiguration.InAppMode, Enabled = true } },
                Profiles = new List<ProxyProfileDefinition> {
                    new ProxyProfileDefinition { Id = "basic", Name = "示例档案", Kind = "local-file" },
                    new ProxyProfileDefinition { Id = "local", Name = "回环档案", Kind = "local-upstream" } } };
            value.ActiveApplicationId = appId;
            value.ProxyMode = ApplicationConfiguration.AppIsolation;
            host.SetWorkMode(value.ProxyMode, 2);
            bridge.Add("configuration.get", delegate { return Configuration(value, profileId); }, true);
            bridge.Add("apps.status", delegate { return new[] { new { id = "sample", status = "检测到进程" }, new { id = "native", status = "未检测到进程" } }; }, true);
            RegisterAppLaunch(bridge, id =>
            {
                if (!value.Applications.Any(app => app.Id == id && app.Enabled == true)) throw new InvalidOperationException();
                return Task.FromResult("预览：未运行任何真实应用。");
            });
            bridge.Add("settings.proxyMode", delegate(RpcArgs args)
            {
                value.ProxyMode = ApplicationConfiguration.ValidateProxyMode(args.Text("mode", 16));
                host.SetWorkMode(value.ProxyMode, 2);
                return null;
            }, true, idle: true, work: true);
            bridge.Add("apps.activate", delegate(RpcArgs args)
            {
                appId = args.Text("id", 128); SetActiveApplication(value, appId);
                host.SetApplicationName(value.Applications.Find(x => x.Id == appId).Name); return null;
            }, true, idle: true, work: true);
            bridge.Add("profiles.activate", delegate(RpcArgs args)
            {
                profileId = args.Text("id", 128);
                var profile = value.Profiles.Find(x => x.Id == profileId);
                if (profile == null) throw new InvalidDataException();
                host.SetProfileName(profile.Name); return null;
            }, true, idle: true, work: true);
            var groups = new[] {
                new StrategyGroupInfo { Name = "示例选择组", Type = "Selector", Current = "示例-Hysteria2",
                    Members = new List<string> { "示例-Hysteria2", "示例备用组", "示例-SOCKS5" } },
                new StrategyGroupInfo { Name = "示例备用组", Type = "Fallback", Current = "示例-VLESS",
                    Members = new List<string> { "示例-VLESS", "示例-SOCKS5" } } };
            bridge.Add("groups.get", delegate { return Groups(groups); }, true, active: true);
            bridge.Add("groups.select", delegate(RpcArgs args)
            {
                var group = groups.First(g => g.Name == args.Text("group", 4096) && g.Type == "Selector");
                string member = args.Text("member", 4096);
                if (!group.Members.Contains(member)) throw new InvalidOperationException();
                group.Current = member;
                return Groups(groups);
            }, true, active: true, work: true);
            bridge.Add("privacy.status", delegate { return new { description = "预览：不会启动浏览器或修改隐私参数。", canProbe = false }; });
            bridge.Add("diagnostics.collect", delegate
            {
                var report = new DiagnosticReport();
                report.Add("PREVIEW", "跳过", "这是预览数据，没有执行网络或进程探测。");
                return Report(report);
            });
            bridge.Add("settings.components", delegate { return new { mihomo = false, geosite = false, geoip = false }; });
        }

    }
}
