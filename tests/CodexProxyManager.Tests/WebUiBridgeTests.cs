// Copyright (c) 2026 Rinko
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace CodexProxyManager
{
    internal static class WebUiBridgeTests
    {
        private const string Origin = WebUiResources.Origin;
        private static void Check(bool value, string message) { if (!value) throw new Exception(message); }

        internal static void Run(string scratch)
        {
            string[] expected = { "index.html", "styles.css", "js/theme-init.js", "js/main.js", "js/ui.js",
                "components/sparkline.js", "components/command-palette.js", "views/overview.js", "views/nodes.js",
                "views/apps.js", "views/profiles.js", "views/privacy.js", "views/settings.js" };
            var resources = typeof(WebUiResources).Assembly.GetManifestResourceNames()
                .Where(name => name.StartsWith(WebUiResources.Prefix, StringComparison.Ordinal)).ToArray();
            Check(resources.Length == expected.Length, "Web resource set mismatch");
            foreach (string resource in expected)
            {
                string mime;
                using (Stream stream = WebUiResources.Open(Origin + resource, out mime))
                {
                    Check(stream != null && stream.Length > 0 && mime != null, "Web resource is missing");
                    using (var reader = new StreamReader(stream))
                    {
                        string content = reader.ReadToEnd();
                        Check(!content.Contains("innerHTML") && !content.Contains("unsafe-inline"), "Unsafe Web UI sink");
                    }
                }
            }
            Check(!WebUiResources.SecurityHeaders.Contains("unsafe-inline") &&
                WebUiResources.Csp.Contains("connect-src 'none'") && WebUiResources.Csp.Contains("form-action 'none'") &&
                WebUiResources.SecurityHeaders.Contains("X-Content-Type-Options: nosniff") &&
                WebUiResources.SecurityHeaders.Contains("Referrer-Policy: no-referrer"), "Strict header contract missing");
            foreach (string url in new[] { "https://example.com/index.html", Origin + "../index.html",
                Origin + "%2e%2e/index.html", Origin + "styles.css?x", Origin + "styles.css#x", Origin + "missing.js",
                Origin + "js\\theme-init.js", "https://app.codexproxy.local.example.com/index.html", "http://app.codexproxy.local/" })
            {
                string mime;
                using (Stream path = WebUiResources.Open(url, out mime)) Check(path == null && !WebUiResources.IsDocument(url), "Untrusted URL accepted");
            }

            string user = Path.Combine(scratch, "webprefs");
            Directory.CreateDirectory(user);
            string legacy = Path.Combine(user, "ui-theme.txt"), prefs = Path.Combine(user, "ui-preferences.json");
            File.WriteAllText(legacy, "light");
            var store = new UiPreferencesStore(user);
            Check(store.Read().mode == "light" && !File.Exists(prefs), "Legacy preference migration wrote automatically");
            var candidate = new UiPreferences { mode = "dark", preset = "paper", density = "compact", nodeView = "cards" };
            store.Save(candidate);
            Check(store.Read().preset == "paper" && store.Read().nodeView == "cards" && File.ReadAllText(legacy) == "light", "Preference roundtrip or legacy data retention failed");
            foreach (string invalid in new[] { "{", new string('x', 4100), "{\"mode\":\"invalid\",\"preset\":\"paper\",\"density\":\"compact\",\"nodeView\":\"list\"}" })
            {
                File.WriteAllText(prefs, invalid);
                bool denied = false;
                try { store.Save(candidate); } catch { denied = true; }
                Check(denied && File.ReadAllText(prefs) == invalid, "Invalid preferences overwritten");
            }
            Check(!PrivacyLog.SafePath(prefs + ":unsafe"), "ADS accepted");
            TestRpc().GetAwaiter().GetResult();
            TestProcessScopeRpc(scratch).GetAwaiter().GetResult();
            TestProfileService(scratch);

            var cache = new ReviewedProcessCache();
            var scan = new ApplicationProcessScan();
            string executable = Path.Combine(scratch, "fixture.exe");
            var item = new ApplicationProcess(123, DateTime.UtcNow.Ticks, executable, true);
            scan.Processes.Add(item);
            var json = new JavaScriptSerializer();
            var result = json.DeserializeObject(json.Serialize(cache.Replace(scan))) as Dictionary<string, object>;
            var token = (string)((Dictionary<string, object>)((object[])result["processes"])[0])["token"];
            RejectProcess(cache, token, 124, executable);
            RejectProcess(cache, "fabricated", 123, executable);
            RejectProcess(cache, token, 123, executable + ".other");
            Check(Object.ReferenceEquals(item, cache.Consume(token, 123, executable)), "Exact reviewed identity was not returned");
            RejectProcess(cache, token, 123, executable);
            Console.WriteLine("PASS Web UI: embedded assets, strict CSP/origin, isolated preferences, RPC phase/privacy, node redaction and exact one-use process identity");
        }

        private static async Task TestProcessScopeRpc(string scratch)
        {
            string root = Path.Combine(scratch, "scope-rpc");
            string appDir = Path.Combine(root, "Independent App");
            Directory.CreateDirectory(appDir);
            string exe = Path.Combine(appDir, "Fixture.exe");
            using (File.Open(exe, FileMode.CreateNew)) { }
            var store = new ProfileService(scratch, root);
            var original = store.Read(true);
            original.Applications = new List<ManagedApplication> { new ManagedApplication {
                Id = "fixture", Name = "Fixture", Executable = exe, LaunchMode = "chromium" } };
            original.ActiveApplicationId = "fixture";
            store.Save(original);
            string latest = null;
            var codec = new JavaScriptSerializer();
            bool privacy = false;
            SessionPhase phase = SessionPhase.Idle;
            var bridge = new WebUiBridge(() => privacy, () => false, () => phase, s => latest = s);
            WebUiActions.RegisterAppConfiguration(bridge, () => store.Read(), () => "", update => store.Change(update, null),
                () => null, delegate { });
            var args = new Dictionary<string, object> {
                { "id", "fixture" }, { "name", "Fixture" }, { "usePickedExe", false }, { "launchMode", "in-app" },
                { "profile", "" }, { "enabled", true }, { "rtc", true }, { "dns", false }, { "quic", false },
                { "includeAppDirectoryChildren", true }, { "extraProcessNames", "language_server.exe, LANGUAGE_SERVER.EXE\r\nplugin.exe" }
            };
            Func<string, object, Task> rpc = (method, data) => bridge.Receive(Origin, codec.Serialize(new { id = 1, method = method, @params = data }));
            int launches = 0;
            WebUiActions.RegisterAppLaunch(bridge, id =>
            {
                if (!store.Read().Applications.Any(app => app.Id == id && app.Enabled == true)) throw new InvalidOperationException();
                launches++;
                return Task.FromResult("应用启动已请求");
            });
            await rpc("apps.launch", new { id = "fixture" });
            Check(latest.Contains("\"ok\":false") && launches == 0, "Idle launch accepted");
            await rpc("apps.save", args);
            Check(latest.Contains("\"ok\":true"), "Real apps.save rejected scoped settings");
            var saved = store.Read().Applications.Find(app => app.Id == "fixture");
            Check(saved.LaunchMode == "in-app" && saved.Enabled == true && saved.IncludeAppDirectoryChildren &&
                saved.ExtraProcessNames.SequenceEqual(new[] { "language_server.exe", "plugin.exe" }),
                "Real apps.save did not persist native mode and normalized scope");
            await rpc("configuration.get", new { });
            Check(latest.Contains("\"mode\":\"in-app\"") && latest.Contains("\"includeAppDirectoryChildren\":true") &&
                latest.Contains("\"extraProcessNames\":[\"language_server.exe\",\"plugin.exe\"]"),
                "Real configuration.get did not project native mode and scope controls");
            await rpc("settings.proxyMode", new { mode = "not-a-mode" });
            Check(latest.Contains("\"ok\":false") && store.Read().ProxyMode == "app-isolation", "Unknown proxy mode saved");
            await rpc("settings.proxyMode", new { mode = "system-proxy" });
            Check(latest.Contains("\"ok\":true") && store.Read().ProxyMode == "system-proxy", "Idle mode switch not persisted");
            phase = SessionPhase.Active;
            await rpc("settings.proxyMode", new { mode = "app-isolation" });
            Check(latest.Contains("\"ok\":false") && store.Read().ProxyMode == "system-proxy", "Active mode switch accepted");
            await rpc("apps.launch", new { id = "nonexistent", path = exe });
            Check(latest.Contains("\"ok\":false") && launches == 0, "Unconfigured ID accepted");
            await rpc("apps.launch", new { id = "fixture" });
            Check(latest.Contains("\"ok\":true") && launches == 1, "Active launch denied");
            privacy = true;
            await rpc("apps.launch", new { id = "fixture" });
            Check(latest.Contains("截图") && launches == 1, "Privacy guard accepted launch");
            privacy = false;
            phase = SessionPhase.Idle;
            args["extraProcessNames"] = "MIHOMO.exe";
            await rpc("apps.save", args);
            Check(latest.Contains("\"ok\":false") && latest.Contains("附加子进程最多") &&
                store.Read().Applications.Find(app => app.Id == "fixture").ExtraProcessNames.Count == 2, "Protected name changed existing settings");
            phase = SessionPhase.CleanupPending;
            await rpc("apps.launch", new { id = "fixture" });
            Check(latest.Contains("\"ok\":false") && launches == 1, "Pending cleanup accepted launch");
            await rpc("settings.proxyMode", new { mode = "app-isolation" });
            Check(latest.Contains("清理未完成") && store.Read().ProxyMode == "system-proxy", "Pending cleanup accepted mode change");
            await rpc("apps.save", args);
            Check(latest.Contains("\"ok\":false") && latest.Contains("清理未完成"), "CleanupPending guard lost from actual apps.save");
            privacy = true;
            await rpc("configuration.get", new { });
            Check(latest.Contains("\"ok\":false") && !latest.Contains("language_server.exe"), "Screenshot guard lost from actual configuration.get");
            await rpc("apps.save", args);
            Check(latest.Contains("\"ok\":false") && latest.Contains("截图"), "Screenshot guard lost from actual apps.save");
            Console.WriteLine("PASS process scope and in-app RPC: actual save/read projection, rollback, ScreenshotPrivacy and CleanupPending guards");
        }

        private static void TestProfileService(string scratch)
        {
            string root = Path.Combine(scratch, "web-profiles");
            Directory.CreateDirectory(root);
            var service = new ProfileService(scratch, root);
            ManagerSettings value = service.Read(true);
            var drafts = new[] {
                new ProfileDraft { Name = "remote", Kind = "subscription", Value = "https://example.com/test-subscription" },
                new ProfileDraft { Name = "links", Kind = "share-links", Value = "YWJjZGVmZ2hpamtsbW5vcHFy" },
                new ProfileDraft { Name = "local", Kind = "local-upstream", Protocol = "http", Host = "127.0.0.1", Port = 9812 },
                new ProfileDraft { Name = "external", Kind = "external-mihomo", Host = "127.0.0.1", Port = 9813, Controller = "http://127.0.0.1:9814" },
                new ProfileDraft { Name = "import", Kind = "local-file", Preview = new LocalImportPreview("YWJjZGVmZ2hpamtsbW5vcHFy", null, 1) }
            };
            foreach (ProfileDraft draft in drafts)
            {
                ProxyProfileDefinition profile = service.Add(value, draft, service.Save);
                Check(profile.Kind == draft.Kind && service.Read().ActiveProfileId == profile.Id &&
                    File.Exists(StartupConfiguration.ResolveUserPath(root, profile.ConfigFile)), "Profile source failed to commit");
            }
            int saved = service.Read().Profiles.Count;
            int existing = Directory.GetDirectories(Path.Combine(root, "profiles")).Length;
            bool failed = false;
            try { service.Add(service.Read(), drafts[0], delegate { throw new IOException("Injected save failure"); }); }
            catch (IOException) { failed = true; }
            Check(failed && service.Read().Profiles.Count == saved &&
                Directory.GetDirectories(Path.Combine(root, "profiles")).Length == existing, "Profile rollback left staged files");
        }

        private static async Task TestRpc()
        {
            bool privacy = false;
            SessionPhase phase = SessionPhase.Idle;
            var responses = new List<string>();
            int calls = 0;
            var bridge = new WebUiBridge(() => privacy, () => false, () => phase, responses.Add);
            string[] restricted = { "apps.save", "apps.activate", "apps.terminateProcess", "profiles.activate", "profiles.add",
                "privacy.clearLogs", "privacy.openLogs", "groups.get", "groups.select", "settings.save" };
            foreach (string method in restricted)
                bridge.Add(method, delegate { calls++; return "PRIVATE_FIXTURE"; }, true,
                    idle: method != "privacy.openLogs" && !method.StartsWith("groups", StringComparison.Ordinal),
                    active: method.StartsWith("groups", StringComparison.Ordinal), work: true);
            bridge.Add("session.start", delegate { calls++; return null; }, idle: true, work: true);
            bridge.Add("session.stop", delegate { calls++; return null; }, work: true);
            bridge.Add("error", delegate { throw new IOException("PRIVATE_FIXTURE"); });
            var work = new TaskCompletionSource<object>();
            bridge.AddAsync("async", delegate { return work.Task; }, true, work: true);
            await bridge.Receive("https://example.com/", Request("session.start"));
            Check(calls == 0 && responses.Count == 0, "Foreign RPC origin accepted");
            phase = SessionPhase.CleanupPending;
            foreach (string method in new[] { "apps.activate", "profiles.activate", "privacy.clearLogs", "session.start" })
            {
                await bridge.Receive(Origin, Request(method));
                Check(responses.Last().Contains("清理未完成"), "Cleanup pending guard skipped");
            }
            await bridge.Receive(Origin, Request("session.stop"));
            Check(calls == 1 && responses.Last().Contains("\"ok\":true"), "Safe retry unavailable");
            privacy = true;
            foreach (string method in restricted)
            {
                await bridge.Receive(Origin, Request(method));
                Check(responses.Last().Contains("截图") && !responses.Last().Contains("PRIVATE_FIXTURE"), "Private route returned data");
            }
            Check(calls == 1, "Privacy guard executed a restricted delegate");
            privacy = false; phase = SessionPhase.Idle;
            await bridge.Receive(Origin, Request("error"));
            Check(!responses.Last().Contains("PRIVATE_FIXTURE"), "Raw exception crossed the bridge");
            Task stale = bridge.Receive(Origin, Request("async"));
            await bridge.Receive(Origin, Request("apps.activate"));
            Check(calls == 1 && responses.Last().Contains("另一项"), "Reentrant mutation was not blocked");
            privacy = true; work.SetResult("PRIVATE_FIXTURE"); await stale;
            Check(!responses.Last().Contains("PRIVATE_FIXTURE"), "In-flight private reply leaked");
            var node = new NodeInfo { Name = "PRIVATE_FIXTURE", Type = "PRIVATE_FIXTURE", Delay = 45 };
            string projection = new JavaScriptSerializer().Serialize(WebUiBridge.ProjectNodes(new[] { node },
                new HashSet<string>(), node.Name, true, name => "stable-random-id"));
            Check(!projection.Contains("PRIVATE_FIXTURE") && projection.Contains("stable-random-id"), "Node identity not redacted or broken");
        }

        private static string Request(string method)
        { return "{\"id\":1,\"method\":\"" + method + "\",\"params\":{}}"; }

        private static void RejectProcess(ReviewedProcessCache cache, string token, int pid, string path)
        {
            bool denied = false;
            try { cache.Consume(token, pid, path); } catch (InvalidOperationException) { denied = true; }
            Check(denied, "Unreviewed/expired process identity accepted");
        }

        internal static int LinkCheck(string linkedRoot)
        {
            var store = new UiPreferencesStore(linkedRoot);
            bool readDenied = false, writeDenied = false;
            try { store.Read(); } catch (InvalidDataException) { readDenied = true; }
            try { store.Save(UiPreferences.Default()); } catch (InvalidDataException) { writeDenied = true; }
            if (!readDenied || !writeDenied) return 1;
            Console.WriteLine("PASS Web UI preferences: reparse root rejected for read and write");
            return 0;
        }

        // Opt-in native WebView2 QA. This runner owns only its preview window and isolated cache.
        internal static int Smoke(string scratch)
        {
            if (!WebUiShellForm.IsRuntimeAvailable()) { Console.WriteLine("No WebView2 Runtime installed"); return 2; }
            if (Directory.Exists(scratch) || !PrivacyLog.SafePath(scratch)) return 2;
            Directory.CreateDirectory(scratch);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            int result = 1, checks = 0;
            using (var shell = new WebUiShellForm(scratch, true, false, null, null, failed => failed.Close()))
            using (var clock = new Timer { Interval = 250 })
            {
                shell.SeedPreview(new List<NodeInfo> {
                    new NodeInfo { Name = "Test-fixture-node", Type = "Hysteria2", Delay = 88 },
                    new NodeInfo { Name = "Test-fixture-backup", Type = "SOCKS5", Delay = 214 }
                });
                var sampleTimer = (Timer)typeof(WebUiShellForm).GetField("previewTimer", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(shell);
                sampleTimer.Stop(); // Prove the initialization snapshot is an empty tick before allowing a sample.
                WebUiActions.RegisterPreview(shell);
                var view = (WebView2)typeof(WebUiShellForm).GetField("browser", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(shell);
                var deadline = DateTime.UtcNow.AddSeconds(25);
                clock.Tick += async delegate
                {
                    if (DateTime.UtcNow > deadline) { clock.Stop(); shell.Close(); return; }
                    if (view.CoreWebView2 == null || view.CoreWebView2.Source != Origin) return;
                    CoreWebView2 core = view.CoreWebView2;
                    clock.Stop();
                    try
                    {
                        int tries = 0;
                        while (await core.ExecuteScriptAsync("document.querySelector('#rail-state').textContent.includes('模拟运行')") != "true" && ++tries < 35)
                            await Task.Delay(200);
                        Check(tries < 35, "Embedded WebView2 did not complete handshake");
                        for (int i = 0; i < 20 && await core.ExecuteScriptAsync("document.querySelectorAll('.hero select option').length >= 2 && document.querySelectorAll('.launcher-row').length === 2") != "true"; i++)
                            await Task.Delay(150);
                        Check(await core.ExecuteScriptAsync("document.querySelectorAll('#navigation button').length === 6 && !!document.querySelector('canvas') && document.querySelectorAll('.metric').length === 4 && document.querySelector('.graph-note').textContent.includes('采样') && document.querySelectorAll('.hero select option').length >= 2 && document.querySelectorAll('.launcher-row').length === 2") == "true", "Overview or chart/configuration projection not rendered");
                        Check(await core.ExecuteScriptAsync("document.querySelectorAll('.metric strong')[0].textContent === '0 B/s' && !document.querySelector('.graph-note').textContent.includes('当前 0 B/s')") == "true",
                            "Empty preview tick erased a seeded sample");
                        Check(await core.ExecuteScriptAsync("document.title.startsWith('连接概览') && !document.querySelector('.toolbar-context').textContent.includes('连接概览') && document.getElementById('toolbar-endpoint').textContent === '127.0.0.1:17890' && document.getElementById('toolbar-mode').textContent.includes('已启用 2 个应用') && document.getElementById('toolbar-profile').textContent === '示例档案'") == "true",
                            "Context toolbar did not replace the duplicate heading");
                        Check(await core.ExecuteScriptAsync("document.querySelector('.quick-current h3').textContent === 'Test-fixture-node' && document.querySelector('.quick-current .protocol-tag').textContent === 'Hysteria2' && document.querySelector('.quick-current .good').textContent === '88 ms' && !Array.from(document.querySelector('.quick-actions select').options).some(o => o.text === 'Test-fixture-node')") == "true",
                            "Quick switch duplicated the current node or lost its metadata");
                        sampleTimer.Start();
                        await Task.Delay(1100); // Allow the actual preview timer to replace the bootstrap traffic.
                        Check(await core.ExecuteScriptAsync("document.querySelectorAll('.metric strong')[0].textContent !== '0 B/s' && getComputedStyle(document.querySelector('.hero .primary')).color === 'rgb(255, 255, 255)' && document.querySelector('.hero-card').dataset.indicator === 'Available'") == "true",
                            "Live preview did not paint traffic or the active primary style");
                        Check(await core.ExecuteScriptAsync("(() => { const canvas = document.querySelector('canvas'); const pen = canvas.getContext('2d'); const arc = pen.arc; let calls = 0; pen.arc = function(...args) { calls++; return arc.apply(this, args); }; const rect = canvas.getBoundingClientRect(); try { canvas.dispatchEvent(new PointerEvent('pointermove', {clientX:rect.left + canvas.clientWidth*.73, clientY:rect.top+50})); } finally { pen.arc = arc; } return calls === 2 && document.querySelector('.graph-note').textContent.startsWith('↓'); })()") == "true",
                            "Hover did not paint both samples");
                        checks += 6;
                        Check(await core.ExecuteScriptAsync("document.querySelector('.mode-controls fieldset').disabled && Array.from(document.querySelectorAll('.launcher-row button')).every(b => !b.disabled) && document.querySelector('#view').scrollWidth <= document.querySelector('#view').clientWidth + 1") == "true",
                            "Active quick launcher/mode actions invalid or overflowing");
                        await core.ExecuteScriptAsync("document.querySelector('.launcher-row button').click()");
                        await Task.Delay(250);
                        Check(await core.ExecuteScriptAsync("document.querySelector('#toast').textContent.includes('未运行任何真实应用')") == "true", "Quick launch RPC did not respond");
                        checks += 2;
                        await Capture(core, scratch, "overview");
                        await core.ExecuteScriptAsync("document.querySelector('canvas').dispatchEvent(new PointerEvent('pointerleave')); document.querySelector('.hero .primary').click()");
                        await Task.Delay(1050);
                        Check(await core.ExecuteScriptAsync("document.querySelector('.hero-card').dataset.indicator === 'Stopped' && document.querySelector('.graph-note').textContent.endsWith('0 B/s / 0 B/s')") == "true",
                            "A legitimate stopped preview zero was discarded");
                        await core.ExecuteScriptAsync("document.querySelector('input[name=proxy-mode][value=system-proxy]').click(); document.querySelector('.mode-controls > button').click()");
                        Check(await core.ExecuteScriptAsync("document.querySelector('#confirmation').open && document.querySelector('#toolbar-mode').textContent.includes('应用隔离')") == "true",
                            "System mode switched without confirmation");
                        await core.ExecuteScriptAsync("document.querySelector('#confirmation').close('accept')");
                        await Task.Delay(280);
                        Check(await core.ExecuteScriptAsync("document.querySelector('#toolbar-mode').textContent === '系统代理' && document.querySelectorAll('.launcher-row').length === 0") == "true",
                            "System mode switch left app launcher or stale status");
                        await core.ExecuteScriptAsync("document.querySelector('input[name=proxy-mode][value=app-isolation]').click(); document.querySelector('.mode-controls > button').click()");
                        await Task.Delay(280);
                        Check(await core.ExecuteScriptAsync("document.querySelector('#toolbar-mode').textContent.includes('应用隔离') && document.querySelectorAll('.launcher-row').length === 2 && document.querySelector('.launcher-row button').disabled") == "true",
                            "Switching back did not restore an inactive read-only launcher");
                        checks += 3;
                        await core.ExecuteScriptAsync("document.querySelector('.hero .primary').click()");
                        await Task.Delay(200);
                        checks++;
                        for (int i = 1; i < 6; i++)
                        {
                            await core.ExecuteScriptAsync("document.querySelectorAll('#navigation button')[" + i + "].click()");
                            await Task.Delay(310);
                            Check(await core.ExecuteScriptAsync("document.querySelector('#view').children.length > 1 && document.activeElement.tagName === 'H1' && getComputedStyle(document.activeElement).outlineStyle === 'none'") == "true",
                                "View navigation or keyboard focus failed: " + i);
                            if (i == 2)
                            {
                                Check(await core.ExecuteScriptAsync("document.querySelector('#view .list').textContent.includes('已启用') && document.querySelector('input[aria-describedby=app-enabled-help]').checked && document.querySelector('#view').scrollWidth <= document.querySelector('#view').clientWidth + 1") == "true",
                                    "Apps enabled state not rendered or view overflowed");
                                checks++;
                                Check(await core.ExecuteScriptAsync("document.querySelector('#view .list').textContent.includes('示例应用') && document.querySelector('#app-process-scope-help').textContent.includes('language_server.exe') && document.querySelector('textarea[aria-describedby=app-process-scope-help]').disabled && !document.querySelector('input[aria-describedby=app-process-scope-help]').checked && document.querySelector('#in-app-proxy-guide').hidden") == "true",
                                    "Chromium scope controls or native guide visibility incorrect in preview");
                                await core.ExecuteScriptAsync("Array.from(document.querySelectorAll('#view .list button')).find(b => b.textContent.includes('示例原生客户端')).click()");
                                Check(await core.ExecuteScriptAsync("(() => { const g = document.querySelector('#in-app-proxy-guide'); const s = document.querySelector('[aria-label=启动方式]'); return s.value === 'in-app' && s.getAttribute('aria-describedby') === 'in-app-proxy-help' && !g.hidden && g.querySelector('input').value === '127.0.0.1:17890' && g.querySelector('input').readOnly && !g.querySelector('button').disabled && Array.from(document.querySelectorAll('.editor input[role=switch]')).slice(0, 3).every(b => b.disabled); })()") == "true",
                                    "in-app editor guide, address or browser privacy controls incorrect");
                                // Replace the API in this isolated page; do not read or write the real OS clipboard.
                                await core.ExecuteScriptAsync("Object.defineProperty(navigator, 'clipboard', { configurable: true, value: { writeText: async v => { window.fixtureCopied = v; } } }); document.querySelector('#in-app-proxy-guide button').click()");
                                Check(await core.ExecuteScriptAsync("window.fixtureCopied === '127.0.0.1:17890' && document.querySelector('#in-app-proxy-guide [role=status]').textContent.includes('已复制')") == "true",
                                    "in-app copy did not use the displayed loopback address");
                                await core.ExecuteScriptAsync("navigator.clipboard.writeText = async () => { throw new Error('fixture'); }; document.querySelector('#in-app-proxy-guide button').click()");
                                Check(await core.ExecuteScriptAsync("document.querySelector('#in-app-proxy-guide [role=status]').textContent.includes('手动复制')") == "true",
                                    "in-app clipboard failure did not offer manual copy");
                                await core.ExecuteScriptAsync("delete navigator.clipboard");
                                checks += 4;
                            }
                            if (i == 1)
                            {
                                await core.ExecuteScriptAsync("document.querySelector('[aria-label=搜索节点]').value='not-present'; document.querySelector('[aria-label=搜索节点]').dispatchEvent(new Event('input'))");
                                Check(await core.ExecuteScriptAsync("document.querySelector('#view').textContent.includes('没有符合条件')") == "true", "Node filter did not update");
                                await core.ExecuteScriptAsync("document.querySelector('[aria-label=搜索节点]').dispatchEvent(new KeyboardEvent('keydown',{key:'Escape'}))");
                                Check(await core.ExecuteScriptAsync("document.querySelector('[aria-label=搜索节点]').value === ''") == "true", "Escape did not clear node filter");
                                Check(await core.ExecuteScriptAsync("!document.querySelector('.bread') && Array.from(document.querySelectorAll('#view button')).some(b => b.textContent === '展开 示例备用组')") == "true", "Root strategy group shows a redundant breadcrumb");
                                await core.ExecuteScriptAsync("Array.from(document.querySelectorAll('#view button')).find(b => b.textContent === '展开 示例备用组').click()");
                                Check(await core.ExecuteScriptAsync("document.querySelector('.bread').textContent.includes('›') && document.querySelector('.bread [aria-current=location]').textContent === '示例备用组'") == "true", "Nested strategy breadcrumb not displayed");
                                checks += 4;
                            }
                            checks++;
                            await Capture(core, scratch, "view-" + i);
                        }
                        await core.ExecuteScriptAsync("document.querySelector('#open-palette').click()");
                        Check(await core.ExecuteScriptAsync("document.querySelector('#palette').open") == "true", "Command palette did not open");
                        await core.ExecuteScriptAsync("document.querySelector('#palette').close(); document.querySelector('input[name=appearance-mode][value=light]').click();");
                        await Task.Delay(400);
                        Check(await core.ExecuteScriptAsync("document.documentElement.dataset.scheme === 'light' && document.querySelector('input[name=appearance-mode]:checked').value === 'light' && document.querySelectorAll('.swatch-preview').length === 4") == "true", "Theme RPC or segmented control selection did not apply");
                        await core.ExecuteScriptAsync("document.querySelector('input[name=appearance-density][value=compact]').click();");
                        await Task.Delay(250);
                        Check(await core.ExecuteScriptAsync("document.documentElement.dataset.density === 'compact' && document.querySelector('input[name=appearance-density]:checked').value === 'compact'") == "true", "Density segment did not apply");
                        checks += 2;
                        await Capture(core, scratch, "settings-light");
                        shell.Width = 780;
                        await Task.Delay(300);
                        Check(await core.ExecuteScriptAsync("document.documentElement.scrollWidth <= document.documentElement.clientWidth + 1 && Array.from(document.querySelectorAll('.segment-track')).every(track => track.scrollWidth <= track.clientWidth + 1)") == "true",
                            "Appearance controls overflowed in a narrow window");
                        checks++;
                        await core.ExecuteScriptAsync("document.querySelectorAll('#navigation button')[4].click()");
                        await Task.Delay(380);
                        await core.ExecuteScriptAsync("document.querySelector('input[role=switch]').click()");
                        await Task.Delay(300);
                        Check(await core.ExecuteScriptAsync("!document.querySelector('#private-banner').hidden && !document.body.textContent.includes('Test-fixture-node')") == "true",
                            "Screenshot privacy did not update rendered UI");
                        Check(await core.ExecuteScriptAsync("document.getElementById('toolbar-entry').hidden && document.getElementById('toolbar-endpoint').textContent === '' && document.getElementById('toolbar-mode').textContent.includes('应用隔离') && document.getElementById('toolbar-profile').textContent === '档案已隐藏'") == "true",
                            "Screenshot privacy leaked toolbar context");
                        checks += 3;
                        core.Navigate("https://example.com/");
                        await Task.Delay(350);
                        Check(core.Source == Origin, "Blocked navigation changed the origin");
                        checks++;
                        string viewport = await core.ExecuteScriptAsync("[document.documentElement.scrollWidth, document.documentElement.clientWidth, innerWidth]");
                        Check(await core.ExecuteScriptAsync("document.documentElement.scrollWidth <= document.documentElement.clientWidth + 1") == "true",
                            "Horizontal overflow at compact host width: " + viewport);
                        checks++;
                        await Capture(core, scratch, "compact-privacy");
                        await core.ExecuteScriptAsync("document.querySelectorAll('#navigation button')[2].click()");
                        await Task.Delay(325);
                        Check(await core.ExecuteScriptAsync("!document.querySelector('#in-app-proxy-guide') && !Array.from(document.querySelectorAll('#view input')).some(i => i.value.includes('127.0.0.1')) && !document.querySelector('#view').textContent.includes('示例原生客户端') && document.querySelector('#view').textContent.includes('不读取应用')") == "true",
                            "Screenshot privacy leaked native editor address or application");
                        checks++;
                        result = 0;
                    }
                    catch (Exception ex) { Console.WriteLine("FAIL WebView2 smoke: " + ex.Message); }
                    finally { shell.Close(); }
                };
                clock.Start();
                Application.Run(shell);
            }
            Console.WriteLine("WebView2 smoke assertions: " + checks);
            return result;
        }

        private static async Task Capture(CoreWebView2 core, string root, string name)
        {
            using (var file = new FileStream(Path.Combine(root, name + ".png"), FileMode.CreateNew))
                await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, file);
        }
    }
}
