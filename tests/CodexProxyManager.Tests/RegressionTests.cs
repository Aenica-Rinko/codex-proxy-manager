using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace CodexProxyManager
{
    internal static class RegressionTests
    {
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        private static string RegistrySnapshot()
        {
            var values = new SortedDictionary<string, string>();
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(Program.InternetSettings))
            {
                foreach (string name in key.GetValueNames())
                    values[name] = key.GetValueKind(name) + ":" + Json.Serialize(key.GetValue(name));
            }
            return Json.Serialize(values);
        }

        private static int FreePort()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }

        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length == 2 && args[0] == "--webui-link-check") return WebUiBridgeTests.LinkCheck(args[1]);
            if (args.Length == 2 && args[0] == "--webui-smoke") return WebUiBridgeTests.Smoke(args[1]);
            if (args.Length == 2 && args[0] == "--process-scope-fixture")
            {
                if (Directory.Exists(args[1]) || !PrivacyLog.SafePath(args[1])) return 2;
                RunningApplicationTests.WriteScopeFixture(args[1]);
                return 0;
            }
            if (args.Length == 2 && args[0] == "--multi-app-fixtures")
            {
                if (Directory.Exists(args[1]) || !PrivacyLog.SafePath(args[1])) return 2;
                RunningApplicationTests.WriteMultiAppFixtures(args[1]);
                return 0;
            }
            if (Array.IndexOf(args, "--hold-proxy-fixture") >= 0)
            {
                // Model a native client's own proxy setting independently of launch-time proxy variables.
                int manualPort;
                string proxy = args.Length == 2 && args[0] == "--hold-proxy-fixture" &&
                    Int32.TryParse(args[1], out manualPort) && manualPort >= 1024 && manualPort <= 65535 ?
                    "http://127.0.0.1:" + manualPort : Environment.GetEnvironmentVariable("HTTP_PROXY");
                Console.WriteLine("READY");
                string action;
                while ((action = Console.ReadLine()) == "probe")
                {
                    try
                    {
                        var request = (HttpWebRequest)WebRequest.Create("http://203.0.113.1/resume-fixture");
                        request.Proxy = new WebProxy(proxy);
                        request.Timeout = request.ReadWriteTimeout = 3000;
                        using (var response = request.GetResponse())
                        using (var reader = new StreamReader(response.GetResponseStream()))
                            Console.WriteLine(reader.ReadToEnd() == "proxy-ok" ? "OK" : "FAIL");
                    }
                    catch { Console.WriteLine("FAIL"); }
                }
                return 0;
            }
            if (args.Length == 0 || args[0].StartsWith("--proxy-server="))
            {
                // Child process verifies the actual OS environment/argument inheritance.
                Console.Write(Json.Serialize(new Dictionary<string, string>
                {
                    { "HTTP_PROXY", Environment.GetEnvironmentVariable("HTTP_PROXY") },
                    { "HTTPS_PROXY", Environment.GetEnvironmentVariable("HTTPS_PROXY") },
                    { "ALL_PROXY", Environment.GetEnvironmentVariable("ALL_PROXY") },
                    { "NO_PROXY", Environment.GetEnvironmentVariable("NO_PROXY") },
                    { "Arguments", String.Join(" ", args) }
                }));
                return 0;
            }
            if (args.Length > 0 && args[0] == "--watchdog")
            {
                RecoveryWatchdog.Run(args);
                return 0;
            }
            if (args.Length == 2 && args[0] == "--privacy-browser-selftest")
            {
                try
                {
                    var app = new ManagedApplication { Id = "browser-test", Name = "Fixture browser", Executable = args[1],
                        LaunchMode = "chromium", LimitWebRtc = true, RestrictBrowserDns = true, DisableQuic = true };
                    var result = BrowserPrivacyProbe.Run(app, System.Threading.CancellationToken.None).GetAwaiter().GetResult();
                    Console.WriteLine(result.Message);
                    return result.Passed ? 0 : 1;
                }
                catch { Console.WriteLine("FAIL isolated browser behavior test; no private error details emitted."); return 1; }
            }

            string root = Path.GetFullPath(args[0]);
            bool unitOnly = Array.IndexOf(args, "--unit-only") >= 0;
            string before = unitOnly ? null : RegistrySnapshot();
            string scratch = Path.Combine(Path.GetTempPath(), "CodexProxyRegression-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(scratch);
            ProxySessionService session = null;
            try
            {
                NodeCatalogTests.Run(scratch);
                OnboardingTests.Run(scratch);
                ControllerProbeTests.Run(scratch);
                PrivacyTests.Run(scratch);
                PrivacyUiTests.Run(scratch);
                RunningApplicationTests.Run(scratch);
                RunningApplicationTests.TestProcessScope(scratch);
                ReviewTests.Run(scratch);
                ServiceTests.Run(scratch);
                LocalFileImportTests.Run(scratch);
                StrategyTests.Run(scratch);
                LaunchUxTests.Run(scratch);
                DiagnosticsTests.RunFirstRun(scratch);
                WebUiBridgeTests.Run(scratch);
                if (unitOnly)
                {
                    Console.WriteLine("ALL UNIT TESTS PASSED (no real Internet Settings reads or writes)");
                    return 0;
                }
                LocalFileImportTests.RunCore(scratch, root);
                StrategyTests.RunCore(scratch, root);
                string executable = ProcessProxyLauncher.FindCodexExecutable();
                Assert(File.Exists(executable), "Registered Codex executable discovery failed");
                Console.WriteLine("PASS registered Codex executable discovered");

                string parentHttp = Environment.GetEnvironmentVariable("HTTP_PROXY");
                string parentNoProxy = Environment.GetEnvironmentVariable("NO_PROXY");
                ProcessStartInfo info = ProcessProxyLauncher.BuildStartInfo(
                    Assembly.GetExecutingAssembly().Location, 27899);
                info.CreateNoWindow = true;
                info.RedirectStandardOutput = true;
                using (Process child = Process.Start(info))
                {
                    var output = child.StandardOutput.ReadToEndAsync();
                    Assert(child.WaitForExit(10000), "Child launch timed out");
                    var report = Json.Deserialize<Dictionary<string, string>>(output.Result);
                    foreach (string key in new[] { "HTTP_PROXY", "HTTPS_PROXY", "ALL_PROXY" })
                        Assert(report[key] == "http://127.0.0.1:27899", "Missing child proxy: " + key);
                    Assert(report["NO_PROXY"] == "localhost,127.0.0.1,::1", "Loopback bypass missing");
                    Assert(report["Arguments"].Contains("--proxy-server=http://127.0.0.1:27899"), "Electron proxy argument missing");
                }
                Assert(parentHttp == Environment.GetEnvironmentVariable("HTTP_PROXY") &&
                    parentNoProxy == Environment.GetEnvironmentVariable("NO_PROXY"), "Parent environment changed");
                Console.WriteLine("PASS real child gets proxy arguments/environment; parent environment unchanged");

                var testApp = new ManagedApplication { Id = "probe", Name = "Test app",
                    Executable = Assembly.GetExecutingAssembly().Location, LaunchMode = "environment", ProfileId = "second" };
                ProcessStartInfo environmentInfo = ProcessProxyLauncher.BuildStartInfo(testApp.Executable, 27899, "environment");
                environmentInfo.CreateNoWindow = true;
                environmentInfo.RedirectStandardOutput = true;
                using (Process child = Process.Start(environmentInfo))
                {
                    var output = child.StandardOutput.ReadToEndAsync();
                    Assert(child.WaitForExit(10000), "Environment-only child timed out");
                    var report = Json.Deserialize<Dictionary<string, string>>(output.Result);
                    Assert(report["Arguments"] == "" && report["HTTPS_PROXY"] == "http://127.0.0.1:27899", "Environment mode contract failed");
                }
                string testSettings = Path.Combine(scratch, "settings.json");
                var settings = new ManagerSettings { SchemaVersion = 1, ActiveProfileId = "first",
                    Profiles = new List<ProxyProfileDefinition> { new ProxyProfileDefinition { Id = "first" }, new ProxyProfileDefinition { Id = "second" } } };
                StartupConfiguration.WriteSettings(testSettings, settings);
                settings = StartupConfiguration.ReadSettings(testSettings);
                Assert(settings.ActiveApplicationId == "codex" && settings.Profiles.Count == 2, "Legacy settings migration lost profiles");
                settings.Applications.Add(testApp);
                settings.ActiveApplicationId = testApp.Id;
                StartupConfiguration.WriteSettings(testSettings, settings);
                settings = StartupConfiguration.ReadSettings(testSettings);
                Assert(ApplicationConfiguration.ResolveProfile(settings, settings.Applications[1]).Id == "second", "Application profile binding lost");
                settings.Profiles.RemoveAt(1);
                ApplicationConfiguration.Normalize(settings);
                Assert(ApplicationConfiguration.ResolveProfile(settings, settings.Applications[1]).Id == "first", "Deleted profile fallback failed");
                Console.WriteLine("PASS environment-only child; legacy migration, app persistence, profile binding and deletion fallback");

                int mixed = FreePort();
                int controller = FreePort();
                while (controller == mixed) controller = FreePort();
                foreach (string name in new[] { "GeoSite.dat", "geoip.metadb" })
                    File.Copy(Path.Combine(root, "runtime", "data", name), Path.Combine(scratch, name));
                string config = Path.Combine(scratch, "config.yaml");
                File.WriteAllText(config, MihomoConfigFactory.BuildLocalUpstream("http", "127.0.0.1", 9, "", "", mixed)
                    .Replace("Codex Proxy", "Fixture Private Selector"), new UTF8Encoding(false));
                string statePath = Path.Combine(scratch, "state.json");
                string log = Path.Combine(scratch, "manager.log");
                // Run the real core start/stop code without a dashboard or launching the active Codex session.
                var startup = new StartupProfile
                {
                    ProjectRoot = root, CoreHome = scratch, ConfigPath = config, StatePath = statePath,
                    ManagerLog = log, CoreOutLog = Path.Combine(scratch, "out.log"),
                    CoreErrLog = Path.Combine(scratch, "err.log"), MixedPort = mixed,
                    ControllerPort = controller, ControllerSecret = "isolated-regression-secret"
                };
                session = new ProxySessionService(startup);
                session.PrepareCore(ApplicationConfiguration.DefaultApplication());
                Process core = Process.GetProcessById(session.CorePid);
                using (var client = new WebClient())
                {
                    client.Proxy = null;
                    client.Headers[HttpRequestHeader.Authorization] = "Bearer isolated-regression-secret";
                    Assert(client.DownloadString("http://127.0.0.1:" + controller + "/version").Contains("version"), "Core API failed");
                }
                Assert(before == RegistrySnapshot(), "Core startup changed Windows proxy settings");
                DiagnosticsTests.Run(new DiagnosticInput
                {
                    CorePath = Path.Combine(root, "runtime", "mihomo.exe"), ConfigPath = config, CoreHome = scratch, StatePath = statePath,
                    CoreUrl = "http://127.0.0.1:" + controller, NodeUrl = "http://127.0.0.1:" + controller,
                    CoreSecret = "isolated-regression-secret", NodeSecret = "isolated-regression-secret", GroupName = "Fixture Private Selector",
                    MixedPort = mixed, SessionActive = true, CoreAlive = true, ApplicationRunning = true,
                    ProcessNames = new[] { Path.GetFileName(Assembly.GetExecutingAssembly().Location) }
                });
                Assert(before == RegistrySnapshot(), "Diagnostics changed Windows proxy settings");
                session.Stop();
                Assert(!File.Exists(statePath), "Session state was not removed");
                Assert(before == RegistrySnapshot(), "Normal stop changed Windows proxy settings");
                Console.WriteLine("PASS real Mihomo startup/API/normal stop; Windows Internet Settings byte-equivalent");

                var upstream = new TcpListener(IPAddress.Loopback, 0);
                upstream.Start();
                try
                {
                    int upstreamPort = ((IPEndPoint)upstream.LocalEndpoint).Port;
                    string template = MihomoConfigFactory.BuildLocalUpstream("http", "127.0.0.1", upstreamPort, "", "", mixed);
                    string metadata = "# PROCESS-NAME,ChatGPT.exe,KEEP-COMMENT\n";
                    template = metadata + template;
                    string sessionYaml = ApplicationConfiguration.BuildSessionConfig(template, testApp);
                    Assert(sessionYaml.StartsWith(metadata), "Rule transform changed non-rule content");
                    Assert(ApplicationConfiguration.BuildSessionConfig(template, ApplicationConfiguration.DefaultApplication()) == template, "Codex routing changed");
                    File.WriteAllText(config, template, new UTF8Encoding(false));
                    string sessionPath = Path.Combine(scratch, "session-config.yaml");
                    session.PrepareCore(testApp);
                    var reply = Task.Run(delegate
                    {
                        using (TcpClient socket = upstream.AcceptTcpClient())
                        using (var stream = socket.GetStream())
                        {
                            stream.ReadTimeout = 5000;
                            var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, true);
                            string firstLine = reader.ReadLine();
                            string line;
                            do { line = reader.ReadLine(); } while (!String.IsNullOrEmpty(line));
                            if (firstLine != null && firstLine.StartsWith("CONNECT "))
                            {
                                byte[] tunnel = Encoding.ASCII.GetBytes("HTTP/1.1 200 Connection Established\r\n\r\n");
                                stream.Write(tunnel, 0, tunnel.Length);
                                do { line = reader.ReadLine(); } while (!String.IsNullOrEmpty(line));
                            }
                            byte[] response = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 8\r\nConnection: close\r\n\r\nproxy-ok");
                            stream.Write(response, 0, response.Length);
                        }
                    });
                    var request = (HttpWebRequest)WebRequest.Create("http://203.0.113.1/app-routing-check");
                    request.Proxy = new WebProxy("http://127.0.0.1:" + mixed);
                    request.Timeout = 8000;
                    using (WebResponse response = request.GetResponse())
                    using (var reader = new StreamReader(response.GetResponseStream()))
                        Assert(reader.ReadToEnd() == "proxy-ok", "Custom application request did not reach upstream proxy");
                    Assert(reply.Wait(5000), "Test upstream did not complete");
                    session.Stop();
                    Assert(File.ReadAllText(config) == template && !File.Exists(sessionPath), "Session routing modified original profile or left session copy");
                    Assert(before == RegistrySnapshot(), "Custom application routing changed Windows proxy settings");
                    Console.WriteLine("PASS custom application traffic reaches test upstream; original profile and Windows proxy preserved");

                    string fixture = RunningApplicationTests.FixturePath(scratch);
                    TestLiveResume("chromium", fixture, mixed, session, upstream, before, config, template, sessionPath);
                    TestLiveResume(ApplicationConfiguration.InAppMode, fixture, mixed, session, upstream, before, config, template, sessionPath);
                    TestConcurrentClients(scratch, fixture, startup, upstream);
                    startup.ProxyMode = ApplicationConfiguration.SystemProxy;
                    var fakeRegistry = new ServiceTests.MemoryProxy { Values = new SystemProxySnapshot { Enabled = 0, Pac = "fixture.pac" } };
                    var originalSystem = fakeRegistry.Read();
                    using (var system = new ProxySessionService(startup, fakeRegistry))
                    {
                        system.Start();
                        Assert(system.CoreAlive && fakeRegistry.Values.Enabled == 1 && fakeRegistry.Values.Server == "127.0.0.1:" + mixed &&
                            Program.ReadState(statePath).NetworkMode == "system", "Real core did not acquire simulated system proxy");
                        system.Stop();
                        Assert(fakeRegistry.Read().Matches(originalSystem) && !File.Exists(statePath), "System core stop did not restore simulated system proxy");
                    }
                    Assert(before == RegistrySnapshot(), "System-mode memory integration touched real system settings");
                    Console.WriteLine("PASS real core + simulated system proxy activation/restoration (real registry byte-equivalent)");
                }
                finally { upstream.Stop(); }

                // Crash cleanup may stop only the exact recorded process instance.
                core.Dispose();
                session.PrepareCore(ApplicationConfiguration.DefaultApplication());
                core = Process.GetProcessById(session.CorePid);
                var cleanupState = new ProxyState { NetworkMode = "process", CorePid = core.Id,
                    CoreExecutablePath = Path.Combine(root, "runtime", "mihomo.exe"), CoreStartUtcTicks = core.StartTime.ToUniversalTime().Ticks + 1 };
                Program.WriteState(statePath, cleanupState);
                RecoveryWatchdog.Run(new[] { "--watchdog", Int32.MaxValue.ToString(), core.Id.ToString(), statePath, log, "", cleanupState.SessionId });
                Assert(!core.HasExited, "Watchdog killed a process with a different creation time");
                cleanupState.CoreStartUtcTicks = core.StartTime.ToUniversalTime().Ticks;
                cleanupState.SessionId = null;
                Program.WriteState(statePath, cleanupState);
                RecoveryWatchdog.Run(new[] { "--watchdog", Int32.MaxValue.ToString(), core.Id.ToString(), statePath, log, "", "older-session" });
                Assert(!core.HasExited && File.Exists(statePath), "Old session watchdog altered newer core/state");
                RecoveryWatchdog.Run(new[] { "--watchdog", Int32.MaxValue.ToString(), core.Id.ToString(), statePath, log, "", cleanupState.SessionId });
                Assert(core.WaitForExit(5000) && !File.Exists(statePath), "Matching watchdog failed to clean up owned core");
                session.Stop();
                Assert(before == RegistrySnapshot(), "Identity cleanup changed system proxy");
                Console.WriteLine("PASS watchdog identity: wrong start/session preserved; exact owned core cleaned up");

                Program.WriteState(statePath, new ProxyState { NetworkMode = "process", CorePid = Int32.MaxValue });
                RecoveryWatchdog.Run(new[] { "--watchdog", Int32.MaxValue.ToString(), Int32.MaxValue.ToString(), statePath, log });
                Assert(!File.Exists(statePath), "Crash cleanup left state behind");
                Assert(before == RegistrySnapshot(), "Crash cleanup changed Windows proxy settings");
                Console.WriteLine("PASS crash cleanup preserves Windows proxy settings");

                // A watchdog for an older session must not erase the next session's state.
                Program.WriteState(statePath, new ProxyState { NetworkMode = "process", CorePid = Int32.MaxValue - 1 });
                RecoveryWatchdog.Run(new[] { "--watchdog", Process.GetCurrentProcess().Id.ToString(), Int32.MaxValue.ToString(), statePath, log });
                Assert(File.Exists(statePath), "Old watchdog removed a new session");
                Assert(before == RegistrySnapshot(), "Full regression changed Windows Internet Settings");
                Console.WriteLine("PASS old watchdog exits without touching a newer session");
                Console.WriteLine("ALL REGRESSIONS PASSED");
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
            finally
            {
                if (session != null) { try { session.Dispose(); } catch { } }
                // Only the unique temporary directory created by this test is removed.
                try { Directory.Delete(scratch, true); } catch { }
            }
        }

        private static void TestLiveResume(string mode, string fixture, int mixed, ProxySessionService session,
            TcpListener upstream, string before, string config, string template, string sessionPath)
        {
            var app = new ManagedApplication { Id = "live-fixture", Name = "Live fixture", Executable = fixture, LaunchMode = mode };
            bool native = ApplicationConfiguration.UsesInAppProxy(app);
            ProcessStartInfo info = native ?
                new ProcessStartInfo(fixture, "--hold-proxy-fixture " + mixed) { UseShellExecute = false } :
                ProcessProxyLauncher.BuildStartInfo(fixture, mixed, app);
            if (native)
                foreach (string variable in new[] { "HTTP_PROXY", "HTTPS_PROXY", "ALL_PROXY", "NO_PROXY" })
                    info.EnvironmentVariables.Remove(variable);
            else info.Arguments += " --hold-proxy-fixture";
            info.CreateNoWindow = true;
            info.RedirectStandardInput = info.RedirectStandardOutput = true;
            using (Process live = Process.Start(info))
            {
                try
                {
                    var ready = live.StandardOutput.ReadLineAsync();
                    Assert(ready.Wait(5000) && ready.Result == "READY", "Live resume fixture not ready");
                    int pid = live.Id;
                    for (int cycle = 0; cycle < 2; cycle++)
                    {
                        session.PrepareCore(app);
                        string evidence = session.LaunchApplication(app.Id);
                        Assert(evidence.Contains(native ? "应用正在运行" : "匹配的代理参数"), "Existing " + mode + " fixture was not recognized");
                        var responseTask = Task.Run(delegate
                        {
                            using (TcpClient socket = upstream.AcceptTcpClient())
                            using (var stream = socket.GetStream())
                            {
                                stream.ReadTimeout = 5000;
                                var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, true);
                                string first = reader.ReadLine();
                                string header;
                                do { header = reader.ReadLine(); } while (!String.IsNullOrEmpty(header));
                                if (first != null && first.StartsWith("CONNECT "))
                                {
                                    byte[] tunnel = Encoding.ASCII.GetBytes("HTTP/1.1 200 Connection Established\r\n\r\n");
                                    stream.Write(tunnel, 0, tunnel.Length);
                                    do { header = reader.ReadLine(); } while (!String.IsNullOrEmpty(header));
                                }
                                byte[] response = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 8\r\nConnection: close\r\n\r\nproxy-ok");
                                stream.Write(response, 0, response.Length);
                            }
                        });
                        live.StandardInput.WriteLine("probe");
                        var probe = live.StandardOutput.ReadLineAsync();
                        Assert(probe.Wait(8000) && probe.Result == "OK", "Live " + mode + " fixture traffic did not recover");
                        Assert(responseTask.Wait(5000), "Resume upstream reply failed");
                        session.Stop();
                        Assert(!live.HasExited && live.Id == pid, "Resume or stop terminated/replaced the target");
                        live.StandardInput.WriteLine("probe");
                        var stopped = live.StandardOutput.ReadLineAsync();
                        Assert(stopped.Wait(5000) && stopped.Result == "FAIL", "Stopped fixture unexpectedly bypassed proxy");
                        Assert(before == RegistrySnapshot(), "Resume cycle changed system proxy");
                        Assert(File.ReadAllText(config) == template && !File.Exists(sessionPath), "Resume cycle changed profile");
                    }
                    session.PrepareCore(app);
                    int coreId = session.CorePid;
                    live.StandardInput.WriteLine("exit");
                    Assert(live.WaitForExit(5000) && session.CoreAlive && session.CorePid == coreId,
                        "Core exited with the last application");
                    session.Stop();
                }
                finally
                {
                    if (!live.HasExited)
                    {
                        live.StandardInput.WriteLine("exit");
                        if (!live.WaitForExit(5000)) { live.Kill(); live.WaitForExit(5000); }
                    }
                }
            }
            Console.WriteLine("PASS live " + mode + ": independent core, explicit application action, routed traffic, PID unchanged, core survives client exit");
        }

        private static void TestConcurrentClients(string scratch, string fixture, StartupProfile startup, TcpListener upstream)
        {
            string other = Path.Combine(scratch, "Second Native Fixture.exe");
            File.Copy(fixture, other);
            var first = new ManagedApplication { Id = "native-a", Name = "A", Executable = fixture, LaunchMode = "in-app", Enabled = true };
            var second = new ManagedApplication { Id = "native-b", Name = "B", Executable = other, LaunchMode = "in-app", Enabled = true };
            startup.Applications = new[] { first, second };
            startup.ProxyMode = ApplicationConfiguration.AppIsolation;
            using (var service = new ProxySessionService(startup))
            {
                service.Start();
                Assert(!ApplicationConfiguration.IsRunning(first) && !ApplicationConfiguration.IsRunning(second), "Starting the core launched an enabled app");
                bool denied = false;
                try { service.LaunchApplication("unknown-id"); } catch (InvalidOperationException) { denied = true; }
                Assert(denied, "Core allowed an app outside its session snapshot");
                int pid = service.CorePid;
                using (var a = StartNativeFixture(fixture, startup.MixedPort))
                using (var b = StartNativeFixture(other, startup.MixedPort))
                {
                    try
                    {
                        foreach (var process in new[] { a, b })
                        {
                            var ready = process.StandardOutput.ReadLineAsync();
                            Assert(ready.Wait(5000) && ready.Result == "READY", "Concurrent fixture failed start");
                            ProbeNative(process, upstream);
                        }
                        a.StandardInput.WriteLine("exit");
                        Assert(a.WaitForExit(5000) && !b.HasExited && service.CoreAlive && service.CorePid == pid, "One client exit stopped the other or the core");
                        ProbeNative(b, upstream);
                    }
                    finally
                    {
                        foreach (var process in new[] { a, b })
                            if (!process.HasExited)
                            {
                                process.StandardInput.WriteLine("exit");
                                if (!process.WaitForExit(5000)) { process.Kill(); process.WaitForExit(5000); }
                            }
                    }
                }
                Assert(service.CoreAlive && service.CorePid == pid, "Core stopped after the last client exited");
            }
            Console.WriteLine("PASS two simultaneous enabled clients use one core, stay isolated, and may exit without stopping the core");
        }

        private static Process StartNativeFixture(string executable, int port)
        {
            return Process.Start(new ProcessStartInfo(executable, "--hold-proxy-fixture " + port) {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true });
        }

        private static void ProbeNative(Process process, TcpListener upstream)
        {
            var reply = Task.Run(delegate
            {
                using (var client = upstream.AcceptTcpClient())
                using (var stream = client.GetStream())
                using (var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, true))
                {
                    stream.ReadTimeout = 5000;
                    string first = reader.ReadLine();
                    while (!String.IsNullOrEmpty(reader.ReadLine())) { }
                    if (first != null && first.StartsWith("CONNECT ", StringComparison.Ordinal))
                    {
                        byte[] tunnel = Encoding.ASCII.GetBytes("HTTP/1.1 200 Connection Established\r\n\r\n");
                        stream.Write(tunnel, 0, tunnel.Length);
                        while (!String.IsNullOrEmpty(reader.ReadLine())) { }
                    }
                    byte[] response = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 8\r\nConnection: close\r\n\r\nproxy-ok");
                    stream.Write(response, 0, response.Length);
                }
            });
            process.StandardInput.WriteLine("probe");
            var result = process.StandardOutput.ReadLineAsync();
            Assert(result.Wait(8000) && result.Result == "OK" && reply.Wait(5000), "Enabled fixture did not reach its loopback upstream");
        }
    }
}
