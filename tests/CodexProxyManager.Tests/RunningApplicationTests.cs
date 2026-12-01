// Copyright (c) 2026 Rinko
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using YamlDotNet.RepresentationModel;

namespace CodexProxyManager
{
    internal static class RunningApplicationTests
    {
        private static void Assert(bool value, string message)
        {
            if (!value) throw new Exception(message);
        }

        private static string[] Rules(string yaml)
        {
            var stream = new YamlStream();
            using (var reader = new StringReader(yaml)) stream.Load(reader);
            return ((YamlSequenceNode)((YamlMappingNode)stream.Documents[0].RootNode).Children[new YamlScalarNode("rules")])
                .Children.Cast<YamlScalarNode>().Select(node => node.Value).ToArray();
        }

        private static void ScopeRejected(Action action, string failure)
        {
            bool rejected = false;
            try { action(); } catch (ApplicationScopeException) { rejected = true; }
            Assert(rejected, failure);
        }

        private static ManagedApplication ScopeApp(string folder)
        {
            string installation = Path.Combine(folder, "独立 App (x,y)'[1]+");
            Directory.CreateDirectory(installation);
            string exe = Path.Combine(installation, "Test App.exe");
            using (File.Open(exe, FileMode.CreateNew)) { }
            return new ManagedApplication { Id = "scope", Name = "Scope Fixture", Executable = exe, LaunchMode = "chromium",
                IncludeAppDirectoryChildren = true,
                ExtraProcessNames = ApplicationConfiguration.ParseExtraProcessNames("language_server.exe, LANGUAGE_SERVER.EXE\r\n扩展-1.exe") };
        }

        internal static void WriteScopeFixture(string folder)
        {
            var app = ScopeApp(folder);
            string yaml = MihomoConfigFactory.BuildLocalUpstream("http", "127.0.0.1", 17888, "", "", 17890);
            string scoped = ApplicationConfiguration.BuildSessionConfig(yaml, app);
            using (var writer = new StreamWriter(File.Open(Path.Combine(folder, "session.yaml"), FileMode.CreateNew))) writer.Write(scoped);
            Console.WriteLine("PASS generated PROCESS-PATH-REGEX fixture using production builder");
        }

        internal static void TestProcessScope(string scratch)
        {
            string folder = Path.Combine(scratch, "rule-scope");
            var app = ScopeApp(folder);
            string install = Path.GetDirectoryName(app.Executable);
            Assert(ApplicationConfiguration.CanScopeDirectory(app.Executable), "Independent app directory rejected");
            Assert(app.ExtraProcessNames.SequenceEqual(new[] { "language_server.exe", "扩展-1.exe" }), "Case-insensitive name deduplication failed");
            var old = new JavaScriptSerializer().Deserialize<ManagedApplication>("{\"Id\":\"legacy\",\"Name\":\"Fixture\"}");
            Assert(!old.IncludeAppDirectoryChildren && old.ExtraProcessNames.Count == 0, "Old JSON granted additional scope");
            foreach (string name in new[] { "Mihomo.EXE", "codexproxymanager.exe", "nested\\app.exe", "C:app.exe",
                "worker().exe", "worker*.exe", "bad\tname.exe", "app.exe,DIRECT", "app.exe\u2028" })
                ScopeRejected(() => ApplicationConfiguration.ParseExtraProcessNames(name), "Unsafe process name accepted");
            ScopeRejected(() => ApplicationConfiguration.ParseExtraProcessNames(String.Join(",", Enumerable.Range(0, 17).Select(i => "p" + i + ".exe"))),
                "More than 16 distinct names allowed");
            foreach (string shared in new[] { "Windows", "System32", "SysWOW64", "Program Files", "Program Files (x86)", "ProgramData",
                "Users", Path.Combine("Users", "Fixture User"), "Desktop", "Downloads", "Temp", "AppData", "Local" })
            {
                string dir = Path.Combine(folder, shared);
                Directory.CreateDirectory(dir);
                // For other users' roots, also check the actual drive-root shape below.
                if (shared.IndexOf('\\') < 0)
                    Assert(!ApplicationConfiguration.CanScopeDirectory(Path.Combine(dir, "fixture.exe")), "Shared directory was accepted: " + shared);
            }
            Assert(!ApplicationConfiguration.CanScopeDirectory(Path.Combine(Path.GetPathRoot(folder), "fixture.exe")) &&
                !ApplicationConfiguration.CanScopeDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "fixture.exe")) &&
                !ApplicationConfiguration.CanScopeDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "fixture.exe")) &&
                !ApplicationConfiguration.CanScopeDirectory(Path.Combine(Path.GetTempPath(), "fixture.exe")) &&
                !ApplicationConfiguration.CanScopeDirectory(install + "\\bad\r\napp.exe"), "Root, temp, or control character accepted");
            string sharedExe = Path.Combine(folder, "Temp", "fixture.exe");
            using (File.Open(sharedExe, FileMode.CreateNew)) { }
            var unsafeApp = new ManagedApplication { Id = "unsafe", Name = "Fixture", Executable = sharedExe, LaunchMode = "environment",
                IncludeAppDirectoryChildren = true };
            ScopeRejected(() => ApplicationConfiguration.Validate(unsafeApp), "Shared directory toggle not rejected");
            unsafeApp.IncludeAppDirectoryChildren = false;
            unsafeApp.ExtraProcessNames.Add("language_server.exe");
            ScopeRejected(() => ApplicationConfiguration.Validate(unsafeApp), "Name-only opt-in bypassed shared directory guard");

            string template = "# PROCESS-NAME,ChatGPT.exe,untouched\n" + MihomoConfigFactory.BuildLocalUpstream("http", "127.0.0.1", 17888, "", "", 17890);
            string yaml = ApplicationConfiguration.BuildSessionConfig(template, app);
            string[] rules = Rules(yaml);
            Assert(yaml.StartsWith("# PROCESS-NAME,ChatGPT.exe,untouched\n", StringComparison.Ordinal) &&
                rules.Last() == "MATCH,DIRECT" && !rules.Any(rule => rule.Contains("ChatGPT.exe") || rule.Contains("codex.exe")), "Template rules/metadata not preserved");
            int main = Array.FindIndex(rules, rule => rule.StartsWith("AND,((PROCESS-NAME,Test App.exe),", StringComparison.Ordinal));
            int extra = Array.FindIndex(rules, rule => rule.StartsWith("AND,((PROCESS-NAME,language_server.exe),", StringComparison.Ordinal));
            int dirIndex = Array.FindIndex(rules, rule => rule.StartsWith("AND,((PROCESS-PATH-REGEX,", StringComparison.Ordinal));
            Assert(main > 0 && main < extra && extra < dirIndex &&
                rules.Take(main).Contains("PROCESS-NAME,mihomo.exe,DIRECT") &&
                rules.Take(main).Contains("PROCESS-NAME,CodexProxyManager.exe,DIRECT"), "Rule generation order or protected exclusions failed");
            foreach (int offset in new[] { main, extra, extra + 3, dirIndex })
                Assert(rules[offset].EndsWith("(GEOSITE,cn)),DIRECT", StringComparison.Ordinal) &&
                    rules[offset + 1].EndsWith("(GEOIP,CN)),DIRECT", StringComparison.Ordinal) &&
                    rules[offset + 2].EndsWith(",Codex Proxy", StringComparison.Ordinal), "CN bypass differs by process scope");
            string directoryRule = rules[dirIndex + 2];
            string pattern = directoryRule.Substring("PROCESS-PATH-REGEX,".Length, directoryRule.LastIndexOf(',') - "PROCESS-PATH-REGEX,".Length);
            Assert(Regex.IsMatch(Path.Combine(install, "resources", "language_server.exe").ToLowerInvariant(), pattern) &&
                !Regex.IsMatch(Path.Combine(install + "-other", "language_server.exe"), pattern) &&
                !Regex.IsMatch(Path.Combine(folder, "language_server.exe"), pattern) &&
                !Regex.IsMatch(Path.Combine(install, "note.txt"), pattern), "Directory prefix not escaped or matched too broadly");
            Assert(rules[extra + 2].Contains(pattern) && rules[main + 2].Contains("PROCESS-PATH-REGEX,(?i)^"),
                "Same-name programs were not bound to path predicates");
            app.LaunchMode = ApplicationConfiguration.InAppMode;
            ApplicationConfiguration.Validate(app);
            Assert(ApplicationConfiguration.BuildSessionConfig(template, app) == yaml, "in-app mode changed process isolation or CN rules");
            app.IncludeAppDirectoryChildren = false;
            Assert(!Rules(ApplicationConfiguration.BuildSessionConfig(template, app)).Any(r => r.StartsWith("PROCESS-PATH-REGEX,", StringComparison.Ordinal)),
                "Directory opt-out still grants directory-wide scope");
            Assert(ApplicationConfiguration.BuildSessionConfig(template, ApplicationConfiguration.DefaultApplication()) == template, "Built-in Codex rules changed");
            Console.WriteLine("PASS process scope: legacy defaults, bounded names, shared roots, exact main and extra directory guards, protected processes, CN rules and YAML");
        }

        internal static void Run(string scratch)
        {
            string fixture = FixturePath(scratch);
            File.Copy(Assembly.GetExecutingAssembly().Location, fixture);
            var app = new ManagedApplication { Id = "fixture", Executable = fixture, LaunchMode = "chromium" };
            string line = "\"" + fixture + "\" " + ProcessProxyLauncher.BuildStartInfo(fixture, 27899, app).Arguments;
            Assert(RunningApplication.MatchesLaunch(line, 27899, app), "Matching launch rejected");
            Assert(!RunningApplication.MatchesLaunch(line, 27900, app), "Changed proxy port accepted");
            Assert(!RunningApplication.MatchesLaunch("fixture.exe", 27899, app), "Ordinary launch accepted");
            foreach (string suffix in new[] { " --no-proxy-server", " --NO-PROXY-SERVER", " --proxy-pac-url=http://localhost/pac",
                " --proxy-auto-detect", " --type=renderer", " --proxy-server=http://127.0.0.1:27900",
                " --PROXY-SERVER=http://127.0.0.1:27900", " -no-proxy-server", " /no-proxy-server" })
                Assert(!RunningApplication.MatchesLaunch(line + suffix, 27899, app), "Ambiguous/child launch accepted");
            Assert(!RunningApplication.MatchesLaunch("fixture.exe -- " + line, 27899, app), "Terminated flags accepted");
            Assert(!RunningApplication.MatchesLaunch(null, 27899, app), "Unreadable launch accepted");
            app.DisableQuic = true;
            Assert(!RunningApplication.MatchesLaunch(line, 27899, app), "Missing new privacy restriction accepted");
            Assert(RunningApplication.MatchesLaunch(line + " --disable-quic", 27899, app), "Matching QUIC setting rejected");
            app.RestrictBrowserDns = true;
            string all = "\"" + fixture + "\" " + ProcessProxyLauncher.BuildStartInfo(fixture, 27899, app).Arguments;
            Assert(RunningApplication.MatchesLaunch(all, 27899, app), "Quoted DNS rule rejected");
            app.DisableQuic = false;
            Assert(!RunningApplication.MatchesLaunch(all, 27899, app), "Stale privacy restriction accepted");
            app.LaunchMode = "environment";
            Assert(!RunningApplication.MatchesLaunch(line, 27899, app), "Unverifiable environment mode accepted");
            Assert(!RunningApplication.CanResume(fixture, 27899, app), "Environment resume accepted");
            app.LaunchMode = "chromium";
            app.RestrictBrowserDns = false;
            Assert(!RunningApplication.CanResume(fixture, 27899, app), "Missing target accepted");

            ProcessStartInfo info = ProcessProxyLauncher.BuildStartInfo(fixture, 27899, app);
            info.Arguments += " --hold-proxy-fixture";
            info.CreateNoWindow = true;
            info.RedirectStandardInput = info.RedirectStandardOutput = true;
            using (Process child = Process.Start(info))
            {
                try
                {
                    var ready = child.StandardOutput.ReadLineAsync();
                    Assert(ready.Wait(5000) && ready.Result == "READY", "Fixture did not become ready");
                    int pid = child.Id;
                    Assert(RunningApplication.CanResume(fixture, 27899, app), "Read-only OS launch inspection failed");
                    Assert(!RunningApplication.CanResume(fixture, 27900, app), "Wrong endpoint accepted by OS inspection");
                    app.DisableQuic = true;
                    Assert(!RunningApplication.CanResume(fixture, 27899, app), "Changed privacy accepted by OS inspection");
                    app.DisableQuic = false;
                    Assert(RunningApplication.CanResume(fixture, 27899, app) && !child.HasExited && child.Id == pid,
                        "Inspection changed the running process");
                }
                finally
                {
                    child.StandardInput.WriteLine("exit");
                    if (!child.WaitForExit(5000)) { child.Kill(); child.WaitForExit(5000); }
                }
            }
            Console.WriteLine("PASS resume launch evidence: flags, privacy, ambiguous launches, live fixture PID unchanged");
            TestTermination(scratch, fixture);
        }

        private static void TestTermination(string scratch, string fixture)
        {
            string otherDirectory = Path.Combine(scratch, "other-process-location");
            Directory.CreateDirectory(otherDirectory);
            string otherPath = Path.Combine(otherDirectory, Path.GetFileName(fixture));
            File.Copy(fixture, otherPath);
            var native = new ManagedApplication { Id = "fixture", Name = "Fixture", Executable = fixture, LaunchMode = ApplicationConfiguration.InAppMode };
            string fakeHome = Path.Combine(scratch, "native-readiness");
            Directory.CreateDirectory(fakeHome);
            foreach (string file in new[] { "GeoSite.dat", "geoip.metadb", "settings.yaml" })
                using (File.Open(Path.Combine(fakeHome, file), FileMode.CreateNew)) { }
            Func<LaunchReadinessKind> readiness = () => LaunchReadiness.Inspect(native, fixture, fakeHome,
                Path.Combine(fakeHome, "settings.yaml"), 27899).Kind;
            Assert(!RunningApplication.CanResume(fixture, 27899, native) && readiness() == LaunchReadinessKind.Launch,
                "Absent in-app fixture was not classified as Launch");
            var info = new ProcessStartInfo(fixture, "--hold-proxy-fixture") { UseShellExecute = false,
                CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true };
            var otherInfo = new ProcessStartInfo(otherPath, "--hold-proxy-fixture") { UseShellExecute = false,
                CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true };
            using (Process target = Process.Start(info))
            using (Process other = Process.Start(otherInfo))
            {
                try
                {
                    var ready = target.StandardOutput.ReadLineAsync();
                    var otherReady = other.StandardOutput.ReadLineAsync();
                    Assert(ready.Wait(5000) && ready.Result == "READY" && otherReady.Wait(5000) && otherReady.Result == "READY", "Termination fixtures unavailable");
                    var scan = ApplicationProcesses.Scan(fixture);
                    Assert(scan.Processes.Count == 1 && scan.Processes[0].Id == target.Id, "Scan accepted same-name different-path process");
                    var reviewed = scan.Processes[0];
                    Assert(!reviewed.HasWindow && !target.HasExited, "Background detection mutated process");
                    Assert(RunningApplication.CanResume(fixture, 27899, native) && readiness() == LaunchReadinessKind.Resume &&
                        !RunningApplication.CanResume(otherPath, 27899, native), "Native background resume failed open or required Chromium arguments");
                    Assert(ApplicationProcesses.Terminate(new ApplicationProcess(target.Id, reviewed.Started + 1, fixture, false), fixture, null)
                        == TerminationResult.IdentityChanged && !target.HasExited, "Stale process identity killed");
                    Assert(ApplicationProcesses.Terminate(reviewed, otherPath, null) == TerminationResult.IdentityChanged && !target.HasExited, "Changed target path accepted");
                    Assert(ApplicationProcesses.Terminate(reviewed, fixture, fixture) == TerminationResult.IdentityChanged && !target.HasExited, "Protected core accepted");
                    using (Process self = Process.GetCurrentProcess())
                        Assert(ApplicationProcesses.Terminate(new ApplicationProcess(self.Id, self.StartTime.ToUniversalTime().Ticks,
                            self.MainModule.FileName, false), self.MainModule.FileName, null) == TerminationResult.IdentityChanged, "Self termination allowed");
                    Assert(ApplicationProcesses.Terminate(reviewed, fixture, null) == TerminationResult.Ended, "Reviewed fixture not terminated");
                    Assert(target.WaitForExit(5000) && !other.HasExited, "Wrong process terminated");
                    Assert(ApplicationProcesses.Scan(fixture).Processes.Count == 0, "Exited target still listed");
                    Assert(!RunningApplication.CanResume(fixture, 27899, native) && readiness() == LaunchReadinessKind.Launch,
                        "Same-name process at a different path kept native status running");
                    var repeated = ApplicationProcesses.Terminate(reviewed, fixture, null);
                    Assert(repeated == TerminationResult.Gone || repeated == TerminationResult.IdentityChanged, "Repeated termination not safe");
                }
                finally
                {
                    foreach (Process child in new[] { target, other })
                        if (!child.HasExited) { child.StandardInput.WriteLine("exit"); if (!child.WaitForExit(5000)) { child.Kill(); child.WaitForExit(5000); } }
                }
            }
            Console.WriteLine("PASS reviewed termination: background detection, exact path, stale identity, protected core/self, confirmed exit, unrelated same-name survivor");
            Console.WriteLine("PASS in-app readiness: absent Launch, live background process Resume without browser flags, unrelated same name rejected");
        }
        internal static string FixturePath(string scratch)
        { return Path.Combine(scratch, "RunningFixture-" + Path.GetFileName(scratch) + ".exe"); }
    }
}
