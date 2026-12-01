// Copyright (c) 2026 Rinko
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace CodexProxyManager
{
    internal static class LaunchUxTests
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr handle, int attribute, out int value, int size);

        private static void Check(bool value, string message) { if (!value) throw new Exception("Launch UX: " + message); }
        private static T Field<T>(object target, string name)
        { return (T)target.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(target); }
        private static IEnumerable<Control> Descendants(Control parent)
        {
            foreach (Control child in parent.Controls)
            { yield return child; foreach (Control nested in Descendants(child)) yield return nested; }
        }
        private static void Render(Form form, string name, Action afterShow = null)
        {
            form.StartPosition = FormStartPosition.Manual;
            form.Location = new Point(-20000, -20000);
            form.ShowInTaskbar = false;
            form.Show();
            form.CreateControl();
            foreach (Control child in Descendants(form)) { IntPtr handle = child.Handle; }
            form.PerformLayout();
            if (afterShow != null) afterShow();
            using (var bitmap = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(bitmap, new Rectangle(0, 0, bitmap.Width, bitmap.Height));
                bitmap.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name + ".png"));
            }
            form.Hide();
        }
        internal static void Run(string scratch)
        {
            VerifyWindowChrome();
            VerifyReleaseGuards();
            VerifyNodeGestures();
            VerifyDialogPolish(scratch);
            int discoveries = 0;
            var history = new SessionHistory();
            for (int i = 0; i < 105; i++) history.Add(SessionEvent.Started);
            Check(history.Snapshot().Length == 100, "history unbounded");
            history.Add(SessionEvent.Failed);
            Check(history.Snapshot()[0].Contains("操作失败"), "history newest-first");
            using (var events = new SessionHistoryForm(history, true)) Render(events, "ux-session-history");
            history.Clear(); Check(history.Snapshot().Length == 0, "history clear failed");
            string prefsRoot = Path.Combine(scratch, "theme-preference"); Directory.CreateDirectory(prefsRoot);
            var preference = new ThemePreference(prefsRoot);
            Check(!preference.Read() && !File.Exists(Path.Combine(prefsRoot, "ui-theme.txt")), "reading theme wrote files");
            preference.Save(true); Check(new ThemePreference(prefsRoot).Read(), "theme not persisted");
            File.WriteAllText(Path.Combine(prefsRoot, "ui-theme.txt"), "corrupt-fixture");
            bool themeRejected = false; try { preference.Save(false); } catch { themeRejected = true; }
            Check(themeRejected && File.ReadAllText(Path.Combine(prefsRoot, "ui-theme.txt")) == "corrupt-fixture", "corrupt preference overwritten");
            DateTime now = DateTime.UtcNow;
            var resolver = new AdvisoryExecutableResolver(delegate { discoveries++; return Assembly.GetExecutingAssembly().Location; }, delegate { return now; });
            resolver.Resolve(ApplicationConfiguration.DefaultApplication());
            resolver.Resolve(ApplicationConfiguration.DefaultApplication());
            Check(discoveries == 1, "advisory lookup spawned repeated discovery");
            now = now.AddSeconds(61);
            resolver.Resolve(ApplicationConfiguration.DefaultApplication());
            Check(discoveries == 2, "advisory path never expires");
            int failedLookups = 0;
            var missingResolver = new AdvisoryExecutableResolver(delegate { failedLookups++; throw new IOException(); }, delegate { return now; });
            for (int i = 0; i < 2; i++) { try { missingResolver.Resolve(ApplicationConfiguration.DefaultApplication()); } catch { } }
            Check(failedLookups == 1, "failed discovery busy loop");
            Check(LaunchReadiness.FromProcess(false, false).Kind == LaunchReadinessKind.Launch, "stopped app action");
            Check(LaunchReadiness.FromProcess(true, true).Kind == LaunchReadinessKind.Resume, "compatible app action");
            Check(LaunchReadiness.FromProcess(true, false).Kind == LaunchReadinessKind.NeedsRestart, "ordinary launch not blocked");
            var nativeLaunch = LaunchReadiness.ForInAppProxy(false, false);
            var nativeResume = LaunchReadiness.ForInAppProxy(true, true);
            var nativeUnknown = LaunchReadiness.ForInAppProxy(true, false);
            Check(nativeLaunch.Kind == LaunchReadinessKind.Launch && nativeLaunch.Hint.Contains("一次性配置") &&
                nativeResume.Kind == LaunchReadinessKind.Resume && nativeResume.ActionText == "开启代理接入" &&
                nativeResume.Hint.Contains("无需重启") && nativeResume.Hint.Contains("请确认") &&
                nativeUnknown.Kind == LaunchReadinessKind.Unknown, "in-app readiness advertised unverified proxy use");
            Check(LaunchReadiness.Inspect(ApplicationConfiguration.DefaultApplication(), Path.Combine(scratch, "absent.exe"), scratch,
                Path.Combine(scratch, "absent.yaml"), 27890).Kind == LaunchReadinessKind.MissingFiles, "missing components ignored");
            Check(LaunchReadinessPoller.CanApply(2, 2, false, false, false) &&
                !LaunchReadinessPoller.CanApply(1, 2, false, false, false) &&
                !LaunchReadinessPoller.CanApply(2, 2, true, false, false) &&
                !LaunchReadinessPoller.CanApply(2, 2, false, true, false) &&
                !LaunchReadinessPoller.CanApply(2, 2, false, false, true), "stale or busy probe accepted");
            using (var entered = new ManualResetEvent(false))
            using (var release = new ManualResetEvent(false))
            using (var completed = new ManualResetEvent(false))
            {
                var poller = new LaunchReadinessPoller();
                try
                {
                    Check(poller.Begin(delegate { entered.Set(); release.WaitOne(5000); return LaunchReadiness.FromProcess(false, false); },
                        delegate { completed.Set(); }), "probe not scheduled");
                    Check(entered.WaitOne(3000), "probe worker not entered");
                    Check(!poller.Begin(LaunchReadiness.Checking, delegate { }), "overlapping probe scheduled");
                }
                finally { release.Set(); Check(completed.WaitOne(5000), "probe not completed"); }
            }
            using (var hostPanel = new UiCardPanel { Size = new Size(300, 120) })
            {
                hostPanel.ApplyTheme(ThemePalette.Dark);
                var paintMethod = typeof(Control).GetMethod("OnPaint", BindingFlags.Instance | BindingFlags.NonPublic);
                foreach (UiButtonRole role in new[] { UiButtonRole.Nav, UiButtonRole.Ghost, UiButtonRole.Secondary, UiButtonRole.Primary })
                {
                    using (var btn = new UiButton { Text = "按钮", Size = new Size(140, 36), Role = role })
                    {
                        hostPanel.Controls.Add(btn);
                        btn.ApplyTheme(ThemePalette.Dark);
                        using (var dirty = new Bitmap(140, 36))
                        using (var g = Graphics.FromImage(dirty))
                        {
                            g.Clear(Color.Magenta);
                            paintMethod.Invoke(btn, new object[] { new PaintEventArgs(g, new Rectangle(0, 0, 140, 36)) });
                            Check(dirty.GetPixel(0, 0).ToArgb() != Color.Magenta.ToArgb() &&
                                  dirty.GetPixel(70, 18).ToArgb() != Color.Magenta.ToArgb(),
                                "button left stale double-buffer pixels for role " + role);
                        }
                        hostPanel.Controls.Remove(btn);
                    }
                }
            }
            using (var form = new DashboardForm())
            {
                var start = Field<Button>(form, "startButton");
                var stop = Field<Button>(form, "stopButton");
                int starts = 0; form.StartRequested += delegate { starts++; };
                form.SetReadiness(LaunchReadiness.Checking());
                Check(!start.Enabled, "checking enabled start");
                form.SetReadiness(LaunchReadiness.FromProcess(false, false));
                Check(start.Enabled && start.Text == "启动应用并连接", "launch button mismatch");
                Check(Field<Button>(form, "processesButton").Enabled, "stopped process inspection unavailable");
                form.UpdateNodes(new List<NodeInfo> { new NodeInfo { Name = "示例节点 A", Type = "Socks5", Delay = 28 } }, "");
                Render(form, "ux-overview-ready");
                form.ShowNodesPage(true);
                Check(Field<Label>(form, "pageTitle").Text == "节点与策略", "node navigation missing");
                var search = Field<TextBox>(form, "nodeSearch");
                search.Text = "示例";
                form.ShowNodesPage(false);
                form.ShowNodesPage(true);
                Check(search.Text == "示例" && Field<ListView>(form, "nodeList").Items.Count == 1, "navigation lost filter/catalog");
                Render(form, "ux-nodes-page");
                form.HandleShortcut(Keys.Control | Keys.T);
                Check(form.BackColor.ToArgb() == ThemePalette.Light.Canvas.ToArgb(), "light theme not applied");
                form.UpdateStatus(false, "已停止", "—", 0, 0, 0, 0, 0);
                Render(form, "ux-light-nodes");
                form.HandleShortcut(Keys.Control | Keys.D1);
                Check(Field<Label>(form, "pageTitle").Text == "连接概览", "overview keyboard shortcut");
                Render(form, "ux-light-overview");
                form.SetLightTheme(false);
                Check(form.BackColor.ToArgb() == ThemePalette.Dark.Canvas.ToArgb(), "dark theme restore");
                form.HandleShortcut(Keys.Control | Keys.F);
                Check(Field<Label>(form, "pageTitle").Text == "节点与策略", "search shortcut navigation");
                Check(!Field<Button>(form, "groupsButton").Enabled, "stopped group action enabled");
                form.UpdateStatus(true, "入口可用", "示例节点 A", 0, 0, 0, 0, 0);
                Check(Field<Button>(form, "groupsButton").Enabled, "active group action disabled");
                Check(!Field<Button>(form, "processesButton").Enabled, "active session allows termination entry");
                form.SetScreenshotPrivacy(true);
                Check(!Field<Button>(form, "groupsButton").Enabled && Field<Label>(form, "profileSummary").Text.Contains("已隐藏"), "new surfaces leaked private state");
                form.SetScreenshotPrivacy(false);
                form.UpdateStatus(false, "已停止", "—", 0, 0, 0, 0, 0);
                form.SetScreenshotPrivacy(true);
                Check(!Field<Button>(form, "processesButton").Enabled, "screenshot mode allows process details");
                form.SetScreenshotPrivacy(false);
                form.ShowNodesPage(false);
                form.SetReadiness(LaunchReadiness.FromProcess(true, true));
                Check(start.Text == "恢复代理", "resume action missing");
                form.SetReadiness(LaunchReadiness.FromProcess(true, false));
                Check(start.Text == "查看启动说明", "blocked action misleading");
                form.ClientSize = new Size(1020, 720);
                Render(form, "ux-overview-blocked");
                form.SetBusy(true, "处理测试"); Check(!start.Enabled && !stop.Enabled, "busy action enabled");
                Check(!Field<Button>(form, "processesButton").Enabled, "busy process entry enabled");
                form.SetBusy(false, "");
                form.UpdateStatus(false, "清理未完成", "—", 0, 0, 0, 0, 0, true);
                Check(!start.Enabled && stop.Enabled && stop.Text == "重试停止代理" &&
                    !Field<Button>(form, "profilesButton").Enabled && !Field<Button>(form, "applicationsButton").Enabled &&
                    !Field<Button>(form, "processesButton").Enabled && !Field<Button>(form, "groupsButton").Enabled &&
                    Field<Button>(form, "diagnosticsButton").Enabled &&
                    Field<Label>(form, "readinessValue").Text.Contains("可能仍在运行") &&
                    Field<Label>(form, "footerValue").Text.Contains("清理未完成"), "cleanup pending actions or status incorrect");
                form.SetScreenshotPrivacy(true);
                Check(stop.Enabled && Field<Label>(form, "footerValue").Text.Contains("清理未完成"), "privacy mode hid safe recovery action");
                form.SetScreenshotPrivacy(false);
                Render(form, "ux-cleanup-pending");
                form.UpdateStatus(false, "已停止", "—", 0, 0, 0, 0, 0);
                Check(!stop.Enabled && Field<Button>(form, "applicationsButton").Enabled, "successful retry did not clear UI gate");
                form.UpdateStatus(true, "入口可用", "示例节点 A", 0, 0, 0, 0, 0);
                Check(!start.Enabled && stop.Enabled && Field<Label>(form, "readinessValue").Text.Contains("未检测"), "active claims or controls wrong");
                Check(starts == 0, "state updates launched an application");
            }
            using (var scaled = new DashboardForm())
            {
                scaled.Scale(new SizeF(1.5F, 1.5F));
                scaled.ShowNodesPage(true); scaled.ShowNodesPage(false);
                Check(Math.Abs(Field<TableLayoutPanel>(scaled, "mainLayout").RowStyles[1].Height - 117) < 2, "navigation discarded scale");
                scaled.SetReadiness(LaunchReadiness.FromProcess(false, false));
                Render(scaled, "ux-scaled-overview");
            }
            using (var processForm = new ApplicationProcessesForm("示例应用", Path.Combine(scratch, "missing-process.exe"), null))
            {
                Check(!Field<Button>(processForm, "end").Enabled, "termination enabled without reviewed snapshot");
                Check(processForm.BackColor.ToArgb() == ThemePalette.Dark.Canvas.ToArgb(), "process dialog ignored current theme");
                Render(processForm, "ux-application-processes");
            }
            UiTheme.IsLight = true;
            try
            {
                using (var processLight = new ApplicationProcessesForm("示例应用", Path.Combine(scratch, "missing-process.exe"), null))
                {
                    Check(processLight.BackColor.ToArgb() == ThemePalette.Light.Canvas.ToArgb(), "process dialog ignored light theme");
                    Render(processLight, "ux-application-processes-light");
                }
            }
            finally { UiTheme.IsLight = false; }
            string source = Path.Combine(scratch, "preview.yaml");
            string user = Path.Combine(scratch, "preview-user");
            string snapshot = StrategyTests.Nodes + StrategyTests.Groups + "secret: fixture-secret-value\ntun: {enable: true}\nrules: ['MATCH,DIRECT']\n";
            File.WriteAllText(source, snapshot);
            var preview = LocalFileImport.Analyze(source, delegate { return 2; });
            Check(!Directory.Exists(user) && preview.NodeCount == 2 && preview.GroupCount == 3, "preview wrote files or wrong counts");
            Check(preview.Topology.InitialRoute == "Main" && preview.Topology.DescribeGroups().First()[2].Contains("Backup"), "preview lost references/order");
            Check(preview.Topology.IgnoredFields.Contains("secret") && preview.Topology.IgnoredFields.Contains("tun"), "ignored settings not reported");
            using (var form = new ImportPreviewForm(preview))
            {
                Check(Descendants(form).All(c => !c.Text.Contains("fixture-secret-value")), "preview exposed secret");
                Check(((Button)form.CancelButton).DialogResult == DialogResult.Cancel, "cancel action missing");
                Render(form, "ux-import-preview");
                form.DialogResult = DialogResult.Cancel;
            }
            Check(!Directory.Exists(user), "canceled preview created a profile");
            File.WriteAllText(source, "proxies: []\n");
            using (var saved = LocalFileImport.SavePreview(user, preview, 27890))
            {
                Check(File.ReadAllText(saved.ProviderPath) == snapshot && saved.NodeCount == 2 && saved.GroupCount == 3,
                    "confirmation reread changed source");
                Check(File.ReadAllText(saved.ConfigPath).Contains("Backup"), "confirmation lost group graph");
            }
            Check(File.ReadAllText(source) == "proxies: []\n", "save rewrote source");
            Console.WriteLine("PASS launch UX: dynamic states, missing components, single-flight/stale checks, no auto-start, honest evidence labels, import preview/cancel/snapshot and fixture UI renders");
        }

        private static void VerifyWindowChrome()
        {
            var calls = new List<int>();
            Check(UiTheme.TryTitleBarAttributes(delegate(int n) { calls.Add(n); return n == 20 ? -1 : 0; }) &&
                calls.SequenceEqual(new[] { 20, 19 }), "DWM legacy fallback not attempted in order");
            calls.Clear();
            Check(UiTheme.TryTitleBarAttributes(delegate(int n) { calls.Add(n); return 0; }) && calls.SequenceEqual(new[] { 20 }),
                "working DWM attribute needlessly fell back");
            Check(!UiTheme.TryTitleBarAttributes(delegate(int n) { throw new DllNotFoundException(); }) &&
                !UiTheme.TryTitleBarAttributes(delegate(int n) { return -1; }), "DWM failure did not degrade");
            var hint = new TrayHideHint();
            Check(!hint.Take(CloseReason.WindowsShutDown) && hint.Take(CloseReason.UserClosing) &&
                !hint.Take(CloseReason.UserClosing), "tray hint must be once and only for user closing");
            Check(BrandIcons.ForTray(SessionPhase.Idle, false) == EntryIndicator.Stopped &&
                BrandIcons.ForTray(SessionPhase.Active, true) == EntryIndicator.Available &&
                BrandIcons.ForTray(SessionPhase.Active, false) == EntryIndicator.Attention &&
                BrandIcons.ForTray(SessionPhase.CleanupPending, true) == EntryIndicator.Attention, "tray status mapping");
            using (var tray = new NotifyIcon())
            using (var owner = new TrayBrand(tray))
            {
                Check(owner.Set(EntryIndicator.Stopped) && tray.Icon.Handle != IntPtr.Zero, "dynamic icon clone invalid");
                Icon previous = tray.Icon;
                Check(!owner.Set(EntryIndicator.Stopped) && Object.ReferenceEquals(previous, tray.Icon), "same state rebuilt tray icon");
                Check(owner.Set(EntryIndicator.Available) && !Object.ReferenceEquals(previous, tray.Icon), "tray icon not replaced");
                using (Bitmap image = tray.Icon.ToBitmap()) Check(image.Width == 32 && image.Height == 32, "tray icon lost pixels after raw handle release");
                Check(DisposedIcon(previous), "previous owned tray clone leaked");
                previous = tray.Icon;
                owner.Dispose();
                Check(tray.Icon == null && DisposedIcon(previous), "tray icon not detached and disposed");
            }
            var form = new DashboardForm();
            Icon formIcon = form.Icon;
            Check(formIcon != null && formIcon.Handle != IntPtr.Zero, "brand window icon missing");
            int dark;
            int attribute = ReadTitleBarMode(form.Handle, out dark);
            if (attribute != 0)
            {
                Check(dark == 1, "initial DWM theme did not follow the dark window");
                form.SetLightTheme(true);
                int light;
                Check(ReadTitleBarMode(form.Handle, out light) == attribute && light == 0, "DWM did not switch to light");
                form.SetLightTheme(false);
                Check(ReadTitleBarMode(form.Handle, out dark) == attribute && dark == 1, "DWM did not switch back to dark");
                Console.WriteLine("PASS native DWM title attribute on this host: " + attribute + ", dark/light/dark");
            }
            else Console.WriteLine("SKIP native DWM attribute readback: unavailable; fallback tested synthetically");
            form.Dispose();
            Check(DisposedIcon(formIcon), "form icon not disposed");

            using (var card = new UiCardPanel())
            using (var list = new UiListBox { Size = new Size(180, 90) })
            using (var bitmap = new Bitmap(180, 90))
            using (Graphics graphics = Graphics.FromImage(bitmap))
            {
                card.Controls.Add(list);
                list.Items.AddRange(new[] { "示例 A", "示例 B" });
                var draw = typeof(UiListBox).GetMethod("OnDrawItem", BindingFlags.Instance | BindingFlags.NonPublic);
                foreach (ThemePalette palette in new[] { ThemePalette.Dark, ThemePalette.Light })
                {
                    card.ApplyTheme(palette); list.ApplyTheme(palette);
                    Rectangle fill = new Rectangle(0, 0, 180, 32);
                    graphics.Clear(Color.Magenta);
                    draw.Invoke(list, new object[] { new DrawItemEventArgs(graphics, list.Font, fill, 0, DrawItemState.Selected) });
                    Check(bitmap.GetPixel(0, 0).ToArgb() == palette.Accent.ToArgb() &&
                        bitmap.GetPixel(179, 31).ToArgb() == palette.ListRowSelected.ToArgb(), "selected list left stale pixels");
                    graphics.Clear(Color.Magenta);
                    draw.Invoke(list, new object[] { new DrawItemEventArgs(graphics, list.Font, fill, 1, DrawItemState.None) });
                    Check(bitmap.GetPixel(0, 0).ToArgb() == palette.ListRowAlt.ToArgb() &&
                        bitmap.GetPixel(179, 31).ToArgb() == palette.ListRowAlt.ToArgb(), "alternating list left stale pixels");
                    graphics.Clear(Color.Magenta);
                    draw.Invoke(list, new object[] { new DrawItemEventArgs(graphics, list.Font, fill, -1, DrawItemState.None) });
                    Check(bitmap.GetPixel(179, 31).ToArgb() == palette.SurfaceInput.ToArgb(), "empty list left stale pixels");
                }
            }
        }

        private static int ReadTitleBarMode(IntPtr handle, out int mode)
        {
            mode = 0;
            try
            {
                if (DwmGetWindowAttribute(handle, 20, out mode, sizeof(int)) == 0) return 20;
                if (DwmGetWindowAttribute(handle, 19, out mode, sizeof(int)) == 0) return 19;
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            return 0;
        }

        private static bool DisposedIcon(Icon icon)
        {
            try { return icon.Handle == IntPtr.Zero; }
            catch (ObjectDisposedException) { return true; }
        }

        private static void VerifyReleaseGuards()
        {
            const string privacyCanary = "private-notification-fixture";
            foreach (string message in new[] { "已切换到代理档案：" + privacyCanary, "已切换到 " + privacyCanary,
                privacyCanary + " 专用代理已启动。", "异常：" + privacyCanary })
                Check(!TrayFeedback.PublicText(message).Contains(privacyCanary), "Windows toast received private display text");

            Font shared = UiTheme.BodyFont(10F, FontStyle.Regular);
            using (var form = new Form()) UiTheme.StyleForm(form, false);
            Check(Object.ReferenceEquals(shared, UiTheme.BodyFont(10F, FontStyle.Regular)) && shared.Height > 0,
                "font token was recreated or disposed with its first borrower");

            using (var entered = new ManualResetEventSlim())
            using (var release = new ManualResetEventSlim())
            using (var operation = new UiOperation())
            {
                CancellationToken captured = CancellationToken.None;
                var task = operation.Run(delegate(CancellationToken token)
                {
                    captured = token;
                    entered.Set();
                    if (!release.Wait(3000)) throw new TimeoutException();
                    return System.Threading.Tasks.Task.FromResult(token.WaitHandle.WaitOne(0));
                });
                try
                {
                    Check(entered.Wait(3000), "UI worker did not start");
                    operation.Dispose();
                    Check(operation.IsClosed && captured.IsCancellationRequested && captured.WaitHandle.WaitOne(0),
                        "closing failed to cancel or disposed the token before the worker finished");
                }
                finally { release.Set(); }
                Check(task.Wait(3000) && task.Result, "UI worker could not use token during close");
                Check(SpinWait.SpinUntil(delegate
                {
                    try { IntPtr unused = captured.WaitHandle.SafeWaitHandle.DangerousGetHandle(); return unused == IntPtr.Zero; }
                    catch (ObjectDisposedException) { return true; }
                }, 3000), "cancellation source stayed alive after the worker exited");
            }
            Console.WriteLine("PASS release UI guards: shell-safe notifications, bounded font ownership and in-flight cancellation disposal");
        }

        private static void VerifyNodeGestures()
        {
            using (var form = new DashboardForm())
            {
                var list = Field<ListView>(form, "nodeList");
                var search = Field<TextBox>(form, "nodeSearch");
                var sort = Field<ComboBox>(form, "nodeSort");
                var footer = Field<Label>(form, "footerValue");
                var found = new List<string>();
                var probes = new List<string>();
                form.NodeSwitchRequested += found.Add;
                form.NodeProbeRequested += probes.Add;
                form.UpdateNodes(new List<NodeInfo> { new NodeInfo { Name = "Beta-private", Type = "Socks5", Delay = 30 },
                    new NodeInfo { Name = "Alpha-private", Type = "Socks5", Delay = 12 },
                    new NodeInfo { Name = "Unknown-private", Type = "Socks5" } }, "Alpha-private");
                form.UpdateStatus(true, "入口可用", "Alpha-private", 582000, 12000, 1840000, 640000, 12);
                form.ShowNodesPage(true);
                Render(form, "ux-gestures-dark-nodes", delegate
                {
                    search.Text = "Alpha";
                    Check(list.Items.Count == 1 && !form.HandleNodeKey(Keys.Escape, false, false), "unfocused Esc changed search");
                    Check(form.HandleNodeKey(Keys.Escape, true, false) && search.TextLength == 0 && list.Items.Count == 3, "focused Esc did not clear filter");
                    list.Items[0].Selected = true;
                    var raiseColumn = typeof(ListView).GetMethod("OnColumnClick", BindingFlags.Instance | BindingFlags.NonPublic);
                    raiseColumn.Invoke(list, new object[] { new ColumnClickEventArgs(0) });
                    Check(sort.SelectedIndex == 1 && (string)list.Items[0].Tag == "Alpha-private" &&
                        (string)list.SelectedItems[0].Tag == "Beta-private", "column sort lost selected identity");
                    raiseColumn.Invoke(list, new object[] { new ColumnClickEventArgs(0) });
                    Check(sort.SelectedIndex == 3 && list.Columns[0].Text.EndsWith("↓"), "column did not reverse direction");
                    sort.SelectedIndex = 4;
                    Check(list.Columns[2].Text.EndsWith("↓") && (string)list.Items[0].Tag == "Beta-private" &&
                        (string)list.Items[2].Tag == "Unknown-private", "dropdown unsynced or unknown delays sorted first");
                    raiseColumn.Invoke(list, new object[] { new ColumnClickEventArgs(2) });
                    Check(sort.SelectedIndex == 2 && list.Columns[2].Text.EndsWith("↑"), "latency column not synchronized");

                    form.ShowInlineFeedback("Beta-private 操作完成", ToolTipIcon.Info);
                    Check(footer.Text.Contains("Beta-private"), "visible inline feedback missing");
                    form.SetScreenshotPrivacy(true);
                    Check(!footer.Text.Contains("Beta-private") && !list.SelectedItems[0].Text.Contains("Beta-private") &&
                        list.SelectedItems[0].ToolTipText == "", "screenshot mode leaked feedback or node name");
                    Check(form.HandleNodeKey(Keys.Enter, false, true), "Enter not consumed");
                    Rectangle row = list.SelectedItems[0].Bounds;
                    var mouseDoubleClick = typeof(Control).GetMethod("OnMouseDoubleClick", BindingFlags.Instance | BindingFlags.NonPublic);
                    mouseDoubleClick.Invoke(list, new object[] { new MouseEventArgs(MouseButtons.Left, 2, row.X + 8, row.Y + row.Height / 2, 0) });
                    var menu = Field<ContextMenuStrip>(form, "nodeMenu");
                    var opening = typeof(ToolStripDropDown).GetMethod("OnOpening", BindingFlags.Instance | BindingFlags.NonPublic);
                    var args = new System.ComponentModel.CancelEventArgs();
                    opening.Invoke(menu, new object[] { args });
                    Check(!args.Cancel && menu.Items.Cast<ToolStripItem>().All(i => !i.Text.Contains("private")), "menu exposed private identity");
                    Field<ToolStripMenuItem>(form, "nodeMenuSwitch").PerformClick();
                    Field<ToolStripMenuItem>(form, "nodeMenuProbe").PerformClick();
                    Field<ToolStripMenuItem>(form, "nodeMenuFavorite").PerformClick();
                    Check(found.SequenceEqual(new[] { "Beta-private", "Beta-private", "Beta-private" }) &&
                        probes.SequenceEqual(new[] { "Beta-private" }), "gesture did not use Tag / fired more than once");
                    Check(list.SelectedItems[0].SubItems[4].Text == "★", "right-click favorite lost selected identity");
                    form.SetBusy(true, "Beta-private");
                    opening.Invoke(menu, new object[] { args });
                    Check(menu.Items.Cast<ToolStripItem>().All(i => !i.Enabled), "busy context menu enabled");
                    form.HandleNodeKey(Keys.Enter, false, true);
                    form.SetBusy(false, "");
                    form.UpdateStatus(false, "清理未完成", "—", 0, 0, 0, 0, 0, true);
                    form.HandleNodeKey(Keys.Enter, false, true);
                    Check(found.Count == 3 && footer.Text.Contains("清理未完成"), "busy/recovery gesture bypass or lower priority cleanup notice");
                    form.UpdateStatus(true, "入口可用", "Alpha-private", 582000, 12000, 1840000, 640000, 12);
                    form.SetScreenshotPrivacy(false);
                    Check(!footer.Text.Contains("Beta-private"), "leaving screenshot mode restored old private feedback");
                    form.ShowInlineFeedback("已更新示例节点", ToolTipIcon.Info);
                    typeof(DashboardForm).GetMethod("ClearFeedback", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(form, null);
                    Check(footer.Text.Contains("档案") && !footer.Text.Contains("已更新"), "expired feedback did not restore footer");
                });
                form.SetLightTheme(true);
                form.ShowNodesPage(false);
                form.ShowInlineFeedback("已更新示例节点", ToolTipIcon.Info);
                Render(form, "ux-feedback-light-overview");
                form.ShowNodesPage(true);
                Render(form, "ux-gestures-light-nodes");
            }
        }

        private static void VerifyDialogPolish(string scratch)
        {
            var report = new DiagnosticReport();
            report.Add("ONE", "通过", "private-diagnostic-fixture");
            report.Add("TWO", "通过", "示例");
            report.Add("THREE", "注意", "示例");
            report.Add("FOUR", "跳过", "示例");
            report.Add("FIVE", "失败", "示例");
            report.Add("SIX", "信息", "示例");
            try
            {
                foreach (bool light in new[] { false, true })
                {
                    UiTheme.IsLight = light;
                    using (var diagnostics = new DiagnosticsForm(delegate { throw new InvalidOperationException(); }))
                    {
                        Check(diagnostics.CancelButton != null, "diagnostics Esc disabled");
                        Render(diagnostics, light ? "ux-diagnostics-summary-light" : "ux-diagnostics-summary-dark", delegate
                        {
                            diagnostics.UpdateSummary(report);
                            Check(Field<Label[]>(diagnostics, "summaryValues").Select(l => l.Text).SequenceEqual(
                                new[] { "通过 2", "注意 1", "跳过 1", "失败 1" }), "diagnostics summary totals incorrect or private");
                            Field<TextBox>(diagnostics, "output").Text = "脱敏诊断示例\r\n[通过] 本地组件可读取。\r\n[注意] 入口状态有待核查。";
                        });
                    }
                }
                string root = Path.Combine(scratch, "ux-application-list");
                Directory.CreateDirectory(root);
                StartupConfiguration.WriteSettings(Path.Combine(root, "settings.json"), new ManagerSettings
                { SchemaVersion = 1, ActiveProfileId = "fixture", Profiles = new List<ProxyProfileDefinition>
                    { new ProxyProfileDefinition { Id = "fixture", Name = "示例代理档案" } } });
                using (var apps = new ApplicationManagerForm(root))
                {
                    Check(Field<ListBox>(apps, "apps") is UiListBox && apps.CancelButton != null, "app list or Esc contract lost");
                    Render(apps, "ux-applications-list-light");
                }
                string settingsPath = Path.Combine(root, "settings.json");
                var nativeSettings = StartupConfiguration.ReadSettings(settingsPath);
                nativeSettings.MixedPort = 27899;
                nativeSettings.ActiveApplicationId = "native-fixture";
                nativeSettings.Applications.Add(new ManagedApplication {
                    Id = "native-fixture", Name = "示例原生客户端", Executable = @"C:\Example\NativeClient.exe",
                    LaunchMode = ApplicationConfiguration.InAppMode });
                StartupConfiguration.WriteSettings(settingsPath, nativeSettings);
                using (var nativeApps = new ApplicationManagerForm(root))
                {
                    Render(nativeApps, "ux-applications-in-app-light", delegate
                    {
                        var guide = Field<UiCardPanel>(nativeApps, "inAppGuide");
                        var copy = Field<UiButton>(nativeApps, "copyInAppEndpoint");
                        Check(guide.Visible && copy.Visible && guide.ClientRectangle.Contains(guide.RectangleToClient(copy.RectangleToScreen(copy.ClientRectangle))),
                            "WinForms native copy button is clipped");
                        bool saveVisible = false;
                        foreach (Control control in Descendants(nativeApps))
                            if (control is UiButton && control.Text == "保存并设为当前")
                                saveVisible = control.Visible && !Field<TableLayoutPanel>(nativeApps, "rightLayout").Contains(control);
                        Check(saveVisible, "WinForms save is inside scrolling content or hidden");
                    });
                }
                using (var dialog = (Form)typeof(ProfileManagerForm).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic,
                    null, new[] { typeof(string), typeof(string), typeof(bool) }, null).Invoke(new object[] { scratch, Path.Combine(scratch, "ux-profile"), true }))
                using (var local = new Button { Text = "测试本地端口" })
                {
                    Check(Field<ListBox>(dialog, "profileList") is UiListBox, "profile list style missing");
                    ProfileManagerForm.SetTestButtonPending(local, true, "测试本地端口");
                    Check(!local.Enabled && local.Text == "测试中…", "local probe pending feedback missing");
                    ProfileManagerForm.SetTestButtonPending(local, false, "测试本地端口");
                    Check(local.Enabled && local.Text == "测试本地端口", "local probe button did not restore");
                    Render(dialog, "ux-profiles-list-light");
                    var esc = typeof(ProfileManagerForm).GetMethod("ProcessDialogKey", BindingFlags.Instance | BindingFlags.NonPublic);
                    var importing = typeof(ProfileManagerForm).GetField("importRunning", BindingFlags.Instance | BindingFlags.NonPublic);
                    importing.SetValue(dialog, true);
                    Check((bool)esc.Invoke(dialog, new object[] { Keys.Escape }) && !dialog.IsDisposed, "Esc closed pending import");
                    importing.SetValue(dialog, false);
                    Check((bool)esc.Invoke(dialog, new object[] { Keys.Escape }) && dialog.IsDisposed, "idle profile Esc did not close");
                }
                using (var strategy = new StrategyGroupsForm(null))
                    Check(Field<ListBox>(strategy, "members") is UiListBox && strategy.CancelButton != null,
                        "strategy list or Esc contract lost");
            }
            finally { UiTheme.IsLight = false; }
            Console.WriteLine("PASS UX polish: DWM fallback, owned icons, dirty list pixels, node gestures/sorting/privacy, feedback, diagnostics counts and dialog affordances");
        }
    }
}
