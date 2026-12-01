// Copyright (c) 2026 Rinko
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace CodexProxyManager
{
    internal sealed class WebUiShellForm : Form, IManagerShell
    {
        public Form Window { get { return this; } }
        public bool ScreenshotPrivacy { get; private set; }
        public event EventHandler StartRequested, StopRequested, TestRequested, FastestRequested, RefreshProvidersRequested;
        public event EventHandler ProfilesRequested, ApplicationsRequested, ProcessesRequested, DiagnosticsRequested, GroupsRequested, PrivacyRequested, ExitRequested;
        public event Action<string> NodeSwitchRequested, NodeProbeRequested;

        private readonly WebView2 browser;
        private readonly WebUiBridge bridge;
        private readonly bool preview, devTools;
        private readonly Action<WebUiShellForm> fallback;
        private readonly Func<SessionPhase> sessionPhase;
        private readonly Func<bool> controllerBusy;
        private readonly Dictionary<string, string> nodeKeys = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly SessionHistory history = new SessionHistory();
        private HashSet<string> favorites = new HashSet<string>(StringComparer.Ordinal);
        private NodePreferences nodePreferences;
        private UiPreferencesStore preferenceStore;
        private UiPreferences preferences = UiPreferences.Default();
        private IList<NodeInfo> nodes = new List<NodeInfo>();
        private LaunchReadiness readiness = LaunchReadiness.Checking();
        private bool frontendReady, failed, initializing, active, busy, pending;
        private string status = "已停止", app = "", profile = "", current, endpoint = "";
        private EntryIndicator indicator;
        private double down, up;
        private long totalDown, totalUp;
        private int connections;
        private Timer previewTimer;
        internal WebUiBridge Bridge { get { return bridge; } }
        internal bool CanApplyConfiguration { get { return !IsDisposed && !ScreenshotPrivacy && !controllerBusy() && sessionPhase() == SessionPhase.Idle; } }

        internal static bool IsRuntimeAvailable()
        {
            try { return !String.IsNullOrWhiteSpace(CoreWebView2Environment.GetAvailableBrowserVersionString()); }
            catch { return false; }
        }

        internal WebUiShellForm(string root, bool preview, bool devTools, Func<SessionPhase> phase, Func<bool> isBusy,
            Action<WebUiShellForm> fallback)
        {
            this.preview = preview; this.devTools = devTools; this.fallback = fallback;
            SetThemePreferenceRoot(root);
            Text = AppInfo.Title + (preview ? " · WebView2 预览" : "");
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(760, 570);
            ClientSize = new Size(1240, 800);
            bool light = preferences.mode == "light" || (preferences.mode == "system" && SystemLight());
            UiTheme.StyleForm(this, light);
            Color background = light ? Color.FromArgb(246, 247, 251) : Color.FromArgb(11, 13, 18);
            BackColor = background;
            browser = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = background, AllowExternalDrop = false };
            Controls.Add(browser);
            controllerBusy = isBusy ?? delegate { return busy; };
            sessionPhase = phase ?? delegate { return pending ? SessionPhase.CleanupPending : active ? SessionPhase.Active : SessionPhase.Idle; };
            bridge = new WebUiBridge(delegate { return ScreenshotPrivacy; }, controllerBusy, sessionPhase, Send);
            RegisterShellRoutes();
            Shown += async delegate { await Initialize(root); };
        }

        private static bool SystemLight()
        {
            try { return Convert.ToInt32(Microsoft.Win32.Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1)) != 0; }
            catch { return true; }
        }

        private async Task Initialize(string root)
        {
            if (initializing) return;
            initializing = true;
            using (var watchdog = new Timer { Interval = 15000 })
            {
                watchdog.Tick += delegate { watchdog.Stop(); Fail(); };
                watchdog.Start();
                await InitializeCore(root);
            }
        }

        private async Task InitializeCore(string root)
        {
            try
            {
                string folder = Path.Combine(root, "webview2-cache");
                if (!PrivacyLog.SafePath(folder)) throw new IOException();
                // The SDK honors process environment overrides before our options.
                // Do not start a renderer with an externally selected cache, executable or debugger.
                foreach (string name in new[] { "WEBVIEW2_USER_DATA_FOLDER", "WEBVIEW2_BROWSER_EXECUTABLE_FOLDER",
                    "WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS", "WEBVIEW2_PIPE_FOR_SCRIPT_DEBUGGER" })
                    if (!String.IsNullOrEmpty(Environment.GetEnvironmentVariable(name))) throw new InvalidOperationException();
                var options = new CoreWebView2EnvironmentOptions();
                options.AreBrowserExtensionsEnabled = false;
                var environment = await CoreWebView2Environment.CreateAsync(null, folder, options);
                if (IsDisposed || failed) return;
                if (!String.Equals(Path.GetFullPath(environment.UserDataFolder).TrimEnd('\\'),
                    Path.GetFullPath(folder).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) throw new IOException();
                await browser.EnsureCoreWebView2Async(environment);
                if (IsDisposed || failed) return;
                CoreWebView2 core = browser.CoreWebView2;
                var settings = core.Settings;
                settings.AreHostObjectsAllowed = false;
                settings.AreDefaultContextMenusEnabled = false;
                settings.IsZoomControlEnabled = false;
                settings.IsStatusBarEnabled = false;
                settings.AreDevToolsEnabled = devTools;
                settings.AreBrowserAcceleratorKeysEnabled = false;
                settings.IsBuiltInErrorPageEnabled = false;
                settings.IsGeneralAutofillEnabled = false;
                settings.IsPasswordAutosaveEnabled = false;
                core.NavigationStarting += delegate(object sender, CoreWebView2NavigationStartingEventArgs args)
                { if (!WebUiResources.IsDocument(args.Uri)) args.Cancel = true; };
                core.FrameNavigationStarting += delegate(object sender, CoreWebView2NavigationStartingEventArgs args) { args.Cancel = true; };
                core.NewWindowRequested += delegate(object sender, CoreWebView2NewWindowRequestedEventArgs args) { args.Handled = true; };
                core.PermissionRequested += delegate(object sender, CoreWebView2PermissionRequestedEventArgs args)
                { args.State = CoreWebView2PermissionState.Deny; args.SavesInProfile = false; };
                core.DownloadStarting += delegate(object sender, CoreWebView2DownloadStartingEventArgs args) { args.Cancel = true; args.Handled = true; };
                // Intercept all schemes as well as the app origin. No request falls through to the network.
                core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
                core.WebResourceRequested += delegate(object sender, CoreWebView2WebResourceRequestedEventArgs args)
                {
                    string mime = "text/plain";
                    Stream stream = args.Request.Method == "GET" ? WebUiResources.Open(args.Request.Uri, out mime) : null;
                    args.Response = environment.CreateWebResourceResponse(stream, stream == null ? 404 : 200,
                        stream == null ? "Not Found" : "OK", WebUiResources.SecurityHeaders + "Content-Type: " + mime);
                };
                core.WebMessageReceived += async delegate(object sender, CoreWebView2WebMessageReceivedEventArgs args)
                {
                    try { await bridge.Receive(args.Source, args.WebMessageAsJson); }
                    catch { } // A closing or failed renderer must not tear down the manager.
                };
                core.NavigationCompleted += delegate(object sender, CoreWebView2NavigationCompletedEventArgs args)
                { if (!args.IsSuccess && args.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled) Fail(); };
                core.ProcessFailed += delegate(object sender, CoreWebView2ProcessFailedEventArgs args)
                {
                    if (args.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited ||
                        args.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited) Fail();
                };
                browserReady = new TaskCompletionSource<bool>();
                core.Navigate(WebUiResources.Origin);
                if (!await browserReady.Task && !IsDisposed) Fail();
            }
            catch { if (!IsDisposed) Fail(); }
        }

        private TaskCompletionSource<bool> browserReady;
        private void Fail()
        {
            if (failed || IsDisposed) return;
            failed = true;
            frontendReady = false;
            if (browserReady != null) browserReady.TrySetResult(false);
            BeginInvoke((MethodInvoker)delegate { if (!IsDisposed && fallback != null) fallback(this); });
        }

        private void Send(string json)
        {
            if (!frontendReady || IsDisposed || failed) return;
            try
            {
                CoreWebView2 core = browser.CoreWebView2;
                if (core != null && WebUiResources.IsDocument(core.Source)) core.PostWebMessageAsJson(json);
            }
            catch (InvalidOperationException) { Fail(); }
            catch (COMException) { Fail(); }
        }

        private string workMode = ApplicationConfiguration.AppIsolation;
        private int enabledAppCount;
        internal void SetWorkMode(string mode, int enabled)
        {
            workMode = mode ?? ApplicationConfiguration.AppIsolation;
            enabledAppCount = enabled;
            bridge.Snapshot(Snapshot());
        }

        private object Snapshot()
        {
            return new { version = AppInfo.DisplayVersion, active = active, busy = busy, pending = pending, status = status,
                preview = preview, privacy = ScreenshotPrivacy, app = ScreenshotPrivacy ? "当前应用" : app,
                profile = ScreenshotPrivacy ? "当前档案" : profile, endpoint = ScreenshotPrivacy ? "" : endpoint,
                proxyMode = workMode, enabledAppCount = enabledAppCount,
                node = ScreenshotPrivacy ? (current == null ? "—" : "当前节点") : (current ?? "—"),
                indicator = indicator.ToString(), preferences = preferences };
        }
        private object ReadinessInfo()
        { return new { action = readiness.ActionText, hint = readiness.Hint, kind = readiness.Kind.ToString() }; }
        private object Telemetry()
        { return new { down = down, up = up, totalDown = totalDown, totalUp = totalUp, connections = connections }; }
        private object Catalog()
        { return WebUiBridge.ProjectNodes(nodes, favorites, current, ScreenshotPrivacy, name => nodeKeys[name]); }
        private string ResolveNode(RpcArgs args)
        {
            string id = args.Text("id", 32);
            foreach (var pair in nodeKeys) if (pair.Value == id) return pair.Key;
            throw new InvalidOperationException();
        }
        private void PublishAll()
        {
            bridge.Snapshot(Snapshot()); bridge.Nodes(Catalog()); bridge.Traffic(Telemetry());
            bridge.Readiness(ReadinessInfo()); bridge.History(history.Snapshot());
        }
        private void RegisterShellRoutes()
        {
            bridge.Add("state.get", delegate
            {
                frontendReady = true;
                if (browserReady != null) browserReady.TrySetResult(true);
                PublishAll();
                return null;
            });
            bridge.Add("session.start", delegate { Raise(StartRequested); return null; }, idle: true, work: true);
            bridge.Add("session.stop", delegate { Raise(StopRequested); return null; }, work: true);
            bridge.Add("nodes.test", delegate { Raise(TestRequested); return null; }, active: true, work: true);
            bridge.Add("nodes.fastest", delegate { Raise(FastestRequested); return null; }, active: true, work: true);
            bridge.Add("nodes.refresh", delegate { Raise(RefreshProvidersRequested); return null; }, active: true, work: true);
            bridge.Add("nodes.switch", delegate(RpcArgs args) { if (NodeSwitchRequested != null) NodeSwitchRequested(ResolveNode(args)); return null; }, active: true, work: true);
            bridge.Add("nodes.probe", delegate(RpcArgs args) { if (NodeProbeRequested != null) NodeProbeRequested(ResolveNode(args)); return null; }, active: true, work: true);
            bridge.Add("nodes.favorite", delegate(RpcArgs args)
            {
                string node = ResolveNode(args);
                if (nodePreferences != null && !preview) favorites = nodePreferences.Toggle(node);
                else if (!favorites.Add(node)) favorites.Remove(node);
                bridge.Nodes(Catalog()); return null;
            }, privateData: true, work: true);
            bridge.Add("privacy.screenshot", delegate(RpcArgs args) { SetScreenshotPrivacy(args.Flag("enabled")); return null; }, work: true);
            bridge.Add("history.clear", delegate { history.Clear(); bridge.History(history.Snapshot()); return null; });
            bridge.Add("settings.save", delegate(RpcArgs args)
            {
                var value = new UiPreferences { mode = args.Text("mode"), preset = args.Text("preset"),
                    density = args.Text("density"), nodeView = args.Text("nodeView") };
                value.Validate(); if (!preview) preferenceStore.Save(value); preferences = value;
                bridge.Snapshot(Snapshot()); return value;
            }, privateData: true, work: true);
            bridge.Add("settings.color", delegate(RpcArgs args)
            {
                bool light = preferences.mode == "light" || (preferences.mode == "system" && args.Flag("light"));
                UiTheme.IsLight = light; UiTheme.SetTitleBarTheme(this, light);
                return null;
            });
            bridge.Add("window.legacyProfiles", delegate { Raise(ProfilesRequested); return null; }, true, idle: true);
            bridge.Add("window.legacyApps", delegate { Raise(ApplicationsRequested); return null; }, true, idle: true);
            bridge.Add("window.legacyPrivacy", delegate { Raise(PrivacyRequested); return null; }, true);
            bridge.Add("window.legacyDiagnostics", delegate { Raise(DiagnosticsRequested); return null; });
            bridge.Add("window.legacyGroups", delegate { Raise(GroupsRequested); return null; }, true, active: true);
            bridge.Add("window.legacyProcesses", delegate { Raise(ProcessesRequested); return null; }, true, idle: true);
            bridge.Add("window.exit", delegate { Raise(ExitRequested); return null; });
        }
        private void Raise(EventHandler handler) { if (handler != null) handler(this, EventArgs.Empty); }
        public void SetThemePreferenceRoot(string root)
        {
            preferenceStore = new UiPreferencesStore(root);
            if (!preview)
                try { preferences = preferenceStore.Read(); } catch { history.Add(SessionEvent.ThemeNotSaved); }
        }
        public void SetScreenshotPrivacy(bool value)
        { ScreenshotPrivacy = value; if (value && ScreenshotEnabled != null) ScreenshotEnabled(); PublishAll(); }
        internal event Action ScreenshotEnabled;
        public void SetLocalProxyEndpoint(string value) { endpoint = value; bridge.Snapshot(Snapshot()); }
        public void SetProfileName(string value) { profile = value; bridge.Snapshot(Snapshot()); }
        public void SetApplicationName(string value) { app = value; bridge.Snapshot(Snapshot()); }
        public void SetNodeProfile(string root, string id)
        {
            if (!preview)
            {
                nodePreferences = new NodePreferences(Path.Combine(root, "node-preferences.json"), id);
                try { favorites = nodePreferences.Load(); } catch { favorites.Clear(); }
            }
            bridge.Nodes(Catalog());
        }
        public IEnumerable<string> FavoriteNodes() { return nodes.Where(n => favorites.Contains(n.Name)).Select(n => n.Name).ToArray(); }
        public void SetReadiness(LaunchReadiness value) { readiness = value; bridge.Readiness(ReadinessInfo()); }
        public void UpdateNodes(IList<NodeInfo> value, string selected)
        {
            nodes = value.Where(n => n != null && !String.IsNullOrEmpty(n.Name)).Take(10000).ToList(); current = selected;
            var valid = new HashSet<string>(nodes.Select(n => n.Name), StringComparer.Ordinal);
            foreach (string name in nodeKeys.Keys.Where(key => !valid.Contains(key)).ToArray()) nodeKeys.Remove(name);
            foreach (string name in valid) if (!nodeKeys.ContainsKey(name)) nodeKeys.Add(name, Guid.NewGuid().ToString("N"));
            bridge.Nodes(Catalog()); bridge.Snapshot(Snapshot());
        }
        public void UpdateStatus(bool isActive, string message, string node, double read, double write, long readTotal, long writeTotal, int count, bool isPending = false)
        { UpdateStatusWithIndicator(isActive, message, node, read, write, readTotal, writeTotal, count, isPending, null); }
        public void UpdateStatusWithIndicator(bool isActive, string message, string node, double read, double write, long readTotal, long writeTotal,
            int count, bool isPending, EntryIndicator? state)
        {
            var next = state ?? (isPending ? EntryIndicator.Attention : isActive ? EntryIndicator.Available : EntryIndicator.Stopped);
            bool changed = active != isActive || pending != isPending || status != message || current != node || indicator != next;
            active = isActive; pending = isPending; status = message; current = node; indicator = next;
            down = read; up = write; totalDown = readTotal; totalUp = writeTotal; connections = count;
            if (changed) bridge.Snapshot(Snapshot());
            bridge.Traffic(Telemetry());
        }
        public void SetBusy(bool value, string message) { busy = value; bridge.Snapshot(Snapshot()); }
        public void RecordEvent(SessionEvent kind) { history.Add(kind); bridge.History(history.Snapshot()); }
        public bool TryShowFeedback(string message, ToolTipIcon kind)
        {
            if (!frontendReady || !Visible || WindowState == FormWindowState.Minimized || Form.ActiveForm != this) return false;
            bridge.Toast(TrayFeedback.PublicText(message));
            return true;
        }
        public void ShowDashboard() { Show(); if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal; Activate(); }

        internal void SeedPreview(IList<NodeInfo> samples)
        {
            app = "示例应用"; profile = "示例档案"; endpoint = "127.0.0.1:17890";
            UpdateNodes(samples, samples[0].Name);
            SetReadiness(LaunchReadiness.FromProcess(false, false));
            StartRequested += delegate { active = true; status = "模拟运行"; indicator = EntryIndicator.Available; PublishAll(); };
            StopRequested += delegate { active = false; status = "已停止"; indicator = EntryIndicator.Stopped; PublishAll(); };
            NodeSwitchRequested += delegate(string node) { UpdateNodes(samples, node); RecordEvent(SessionEvent.NodeChanged); };
            NodeProbeRequested += delegate { bridge.Toast("模拟延迟已刷新。"); };
            TestRequested += delegate { bridge.Toast("模拟延迟已刷新。"); };
            FastestRequested += delegate { UpdateNodes(samples, NodeControlService.Fastest(samples).Name); };
            RefreshProvidersRequested += delegate { bridge.Toast("预览不连接远程订阅。"); };
            ExitRequested += delegate { Close(); };
            totalDown = 18400000; totalUp = 2300000; active = true; status = "模拟运行"; indicator = EntryIndicator.Available;
            int tick = 0;
            previewTimer = new Timer { Interval = 850 };
            previewTimer.Tick += delegate
            {
                tick++;
                down = active ? 520000 + 210000 * Math.Sin(tick * .61) + 52000 * Math.Cos(tick * 2) : 0;
                up = active ? 58000 + 22000 * Math.Cos(tick * .48) : 0;
                totalDown += (long)down; totalUp += (long)up; connections = active ? 6 + tick % 5 : 0;
                bridge.Traffic(Telemetry());
            };
            previewTimer.Start();
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (browserReady != null) browserReady.TrySetResult(false);
                if (previewTimer != null) previewTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
