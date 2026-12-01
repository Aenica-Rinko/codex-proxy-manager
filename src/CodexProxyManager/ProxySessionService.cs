// Copyright (c) 2026 Rinko
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;

namespace CodexProxyManager
{
    internal sealed class SessionCleanupException : IOException
    {
        internal SessionCleanupException(Exception inner) : base("启动回滚未完成，已保留恢复记录。", inner) { }
    }

    // Owns the core and its immutable routing snapshot, not the applications it can launch.
    internal sealed class ProxySessionService : IDisposable
    {
        private readonly string corePath, coreHome, configPath, statePath, managerLog, coreOutLog, coreErrLog;
        private readonly int mixedPort, controllerPort;
        private readonly string controllerSecret, watchdogExecutable;
        private readonly object gate = new object();
        private readonly ControllerClient controller;
        private string sessionConfigPath;
        private readonly IList<ManagedApplication> applications;
        private readonly string mode;
        private readonly ISystemProxyAdapter systemProxy;
        private readonly bool runWatchdog;
        private bool recoveryPending;
        private ManagedApplication[] launchable = new ManagedApplication[0];
        private Process coreProcess;
        private ProxyState ownedState;

        internal ProxySessionService(StartupProfile startup) : this(startup, null) { }

        internal ProxySessionService(StartupProfile startup, ISystemProxyAdapter adapter)
        {
            if (startup == null) throw new ArgumentNullException("startup");
            corePath = Path.Combine(startup.ProjectRoot, "runtime", "mihomo.exe");
            coreHome = startup.CoreHome; configPath = startup.ConfigPath; statePath = startup.StatePath;
            managerLog = startup.ManagerLog; coreOutLog = startup.CoreOutLog; coreErrLog = startup.CoreErrLog;
            mixedPort = startup.MixedPort; controllerPort = startup.ControllerPort; controllerSecret = startup.ControllerSecret;
            applications = startup.Applications ?? new[] { ApplicationConfiguration.DefaultApplication() };
            mode = ApplicationConfiguration.ValidateProxyMode(startup.ProxyMode ?? ApplicationConfiguration.AppIsolation);
            systemProxy = adapter ?? new WindowsSystemProxyAdapter();
            runWatchdog = adapter == null;
            controller = new ControllerClient("http://127.0.0.1:" + controllerPort, controllerSecret);
            watchdogExecutable = Assembly.GetEntryAssembly().Location;
        }
        internal bool CoreAlive { get { try { return coreProcess != null && !coreProcess.HasExited; } catch { return false; } } }
        internal int CorePid { get { return coreProcess.Id; } }
        internal long CoreStartUtcTicks { get { return coreProcess.StartTime.ToUniversalTime().Ticks; } }

        internal void Start() { StartCoreSession(applications, mode); }

        // Fixture convenience; uses the same generation and core lifecycle as production.
        internal void PrepareCore(ManagedApplication application)
        {
            if (application == null) throw new ArgumentNullException("application");
            application.Enabled = true;
            StartCoreSession(new[] { application }, ApplicationConfiguration.AppIsolation);
        }

        private void StartCoreSession(IList<ManagedApplication> scope, string workMode)
        {
            lock (gate)
            {
                if (CoreAlive) throw new InvalidOperationException("专用核心已经运行。");
                SessionRecoveryLock.Run(statePath, delegate
                {
                    AttemptRecovery();
                    ValidateFiles();
                    string yaml = ApplicationConfiguration.BuildSessionConfig(File.ReadAllText(configPath, Encoding.UTF8), scope, workMode);
                    ApplicationConfiguration.ValidateCoreIsolation(yaml, mixedPort);
                    sessionConfigPath = Path.Combine(Path.GetDirectoryName(statePath), "session-config.yaml");
                    try
                    {
                        using (var writer = new StreamWriter(File.Open(sessionConfigPath, FileMode.CreateNew), new UTF8Encoding(false)))
                            writer.Write(yaml);
                        StartCore();
                        if (workMode == ApplicationConfiguration.SystemProxy)
                            SystemProxyLease.Apply(systemProxy, ownedState, "127.0.0.1:" + mixedPort,
                                delegate { Program.WriteState(statePath, ownedState); });
                        launchable = scope.Where(app => app.Enabled == true).ToArray();
                    }
                    catch
                    {
                        try { StopOwnedSession(); }
                        catch (Exception cleanupError) { throw new SessionCleanupException(cleanupError); }
                        throw;
                    }
                });
            }
        }

        internal string LaunchApplication(string appId)
        {
            lock (gate)
            {
                if (!CoreAlive || ownedState == null || !LoopbackProbe.IsListening(mixedPort, 150))
                    throw new InvalidOperationException("请先启动代理并确认本地入口可用。");
                var app = launchable.FirstOrDefault(item => item.Id == appId);
                if (app == null) throw new InvalidOperationException("此应用不在本次已启用列表中。");
                string executable = ApplicationConfiguration.ResolveExecutable(app);
                bool native = ApplicationConfiguration.UsesInAppProxy(app);
                if (ApplicationConfiguration.IsRunning(app))
                {
                    bool matching = RunningApplication.CanResume(executable, mixedPort, app);
                    if (native && matching) return "应用正在运行。请确认其内置 SOCKS5 / HTTP 代理指向本地入口。";
                    if (matching) return "应用已按匹配的代理参数运行；实际联网状态仍需验证。";
                    return native ? "发现候选进程，但无法核实应用身份，未重启或关闭任何应用。" :
                        "应用已运行，但未能确认代理启动参数。请保存工作并完全退出后再带代理启动；不会强制关闭应用。";
                }
                using (var application = Process.Start(ProcessProxyLauncher.BuildStartInfo(executable, mixedPort, app))) { }
                return native ? "已请求启动应用；请在应用内配置本地 SOCKS5 / HTTP 代理。" :
                    "已请求带代理启动应用；实际联网状态仍需验证。";
            }
        }

        private void ValidateFiles()
        {
            if (!File.Exists(corePath)) throw new FileNotFoundException("找不到内置 Mihomo 核心。", corePath);
            if (!File.Exists(configPath)) throw new FileNotFoundException("找不到代理配置。", configPath);
            if (!PrivacyLog.SafePath(corePath) || !PrivacyLog.SafePath(configPath) || !PrivacyLog.SafePath(coreHome) ||
                !PrivacyLog.SafePath(statePath) || !PrivacyLog.SafePath(Path.Combine(Path.GetDirectoryName(statePath), "session-config.yaml")))
                throw new InvalidDataException("核心、配置或会话路径包含链接，已取消启动。");
            if (new FileInfo(configPath).Length > LocalFileImport.MaximumBytes)
                throw new InvalidDataException("代理配置超过 10 MiB，已取消启动。");
            if (!File.Exists(Path.Combine(coreHome, "GeoSite.dat"))) throw new FileNotFoundException("找不到 GeoSite.dat。", coreHome);
            if (!File.Exists(Path.Combine(coreHome, "geoip.metadb"))) throw new FileNotFoundException("找不到 geoip.metadb。", coreHome);
            if (LoopbackProbe.IsListening(mixedPort, 150)) throw new InvalidOperationException("端口 " + mixedPort + " 已被其他程序占用。");
            if (LoopbackProbe.IsListening(controllerPort, 150)) throw new InvalidOperationException("管理接口端口 " + controllerPort + " 已被其他程序占用。");
        }

        private void StartCore()
        {
            ProcessStartInfo info = new ProcessStartInfo();
            info.FileName = corePath;
            info.Arguments = "-d " + Quote(coreHome) + " -f " + Quote(sessionConfigPath ?? configPath) +
                " -ext-ctl 127.0.0.1:" + controllerPort + " -secret " + Quote(controllerSecret);
            info.WorkingDirectory = Path.GetDirectoryName(configPath);
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.WindowStyle = ProcessWindowStyle.Hidden;
            info.RedirectStandardOutput = true;
            info.RedirectStandardError = true;
            var environmentKeys = new System.Collections.Generic.List<string>();
            foreach (string key in info.EnvironmentVariables.Keys) environmentKeys.Add(key);
            foreach (string key in environmentKeys)
                if (key.StartsWith("CLASH_", StringComparison.OrdinalIgnoreCase)) info.EnvironmentVariables.Remove(key);
            var starting = new Process { StartInfo = info };
            starting.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
            {
                if (e.Data != null) PrivacyLog.AppendCore(coreOutLog, e.Data);
            };
            starting.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
            {
                if (e.Data != null) PrivacyLog.AppendCore(coreErrLog, e.Data);
            };
            try
            {
                if (!starting.Start()) throw new InvalidOperationException("无法启动专用核心。");
                coreProcess = starting;
            }
            catch { starting.Dispose(); throw; }
            coreProcess.BeginOutputReadLine();
            coreProcess.BeginErrorReadLine();
            var state = new ProxyState { NetworkMode = "process", CorePid = coreProcess.Id,
                SavedAt = DateTime.UtcNow.ToString("o"), CoreExecutablePath = Path.GetFullPath(corePath),
                CoreStartUtcTicks = coreProcess.StartTime.ToUniversalTime().Ticks };
            using (var manager = Process.GetCurrentProcess())
            {
                state.ManagerPid = manager.Id;
                state.ManagerStartUtcTicks = manager.StartTime.ToUniversalTime().Ticks;
            }
            Program.WriteState(statePath, state);
            ownedState = state;
            if (runWatchdog) StartWatchdog(state);
            Program.AppendLog(managerLog, "Started bundled Mihomo PID " + coreProcess.Id + ".");

            DateTime deadline = DateTime.Now.AddSeconds(35);
            while (DateTime.Now < deadline)
            {
                if (coreProcess.HasExited) throw new InvalidOperationException("Mihomo 启动失败，退出代码：" + coreProcess.ExitCode);
                if (LoopbackProbe.IsListening(mixedPort, 250))
                    try { controller.Read("/version"); ReduceCoreLogging(); return; }
                    catch { } // Wait for the authenticated controller as well as the local listener.
                Thread.Sleep(200);
            }
            throw new TimeoutException("代理核心未能在 35 秒内监听端口 " + mixedPort + "。");
        }


        private void ReduceCoreLogging()
        {
            try { controller.Patch("/configs", "{\"log-level\":\"warning\"}"); }
            catch { Program.AppendLog(managerLog, "Core log preference error."); }
        }

        internal void Stop()
        {
            lock (gate)
            {
                SessionRecoveryLock.Run(statePath, delegate
                {
                    if (ownedState == null && coreProcess == null)
                    {
                        if (recoveryPending) AttemptRecovery();
                    }
                    else StopOwnedSession();
                });
            }
        }

        internal void Recover()
        {
            lock (gate)
            {
                if (ownedState != null || coreProcess != null) throw new InvalidOperationException();
                SessionRecoveryLock.Run(statePath, AttemptRecovery);
            }
        }

        private void AttemptRecovery()
        {
            recoveryPending = true;
            RecoverStaleSession();
            recoveryPending = false;
        }

        private void StopOwnedSession()
        {
            string sessionYaml = Path.Combine(Path.GetDirectoryName(statePath), "session-config.yaml");
            if (File.Exists(statePath))
            {
                var state = Program.ReadState(statePath);
                if (!RecoveryWatchdog.OwnsSession(state, ownedState))
                    throw new IOException("会话记录已变更，未触碰其他会话；请重试停止。");
                Program.RestoreProxy(state, managerLog, systemProxy, delegate { Program.WriteState(statePath, state); });
            }
            else if (ownedState != null && ownedState.NetworkMode == "system")
                throw new IOException("系统代理的恢复记录缺失，请先手动核对 Windows 代理设置。");
            StopCore();
            launchable = new ManagedApplication[0];
            if (sessionConfigPath != null)
            {
                DeleteSessionFile(sessionYaml);
                sessionConfigPath = null;
            }
            if (ownedState != null) DeleteSessionFile(statePath);
            ownedState = null;
            Program.AppendLog(managerLog, "Session ended.");
        }

        internal static void DeleteSessionFile(string path)
        {
            if (!PrivacyLog.SafePath(path) || Directory.Exists(path)) throw new IOException("会话文件路径不可安全清理。");
            File.Delete(path);
        }

        private void StopCore()
        {
            try
            {
                if (coreProcess != null && !coreProcess.HasExited)
                {
                    coreProcess.Kill(); coreProcess.WaitForExit(5000);
                    Program.AppendLog(managerLog, "Stopped bundled proxy core.");
                }
            }
            catch { Program.AppendLog(managerLog, "Could not stop core."); }
            if (coreProcess != null)
            {
                ConfirmCoreExited(delegate { return coreProcess.HasExited; });
                coreProcess.Dispose();
                coreProcess = null;
            }
        }

        internal static void ConfirmCoreExited(Func<bool> hasExited)
        {
            bool exited;
            try { exited = hasExited(); }
            catch (Exception ex) { throw new IOException("无法确认专用核心已退出；请重试停止。", ex); }
            if (!exited) throw new IOException("专用核心尚未退出，已保留会话状态以便重试停止。");
        }

        private void RecoverStaleSession()
        {
            string sessionYaml = Path.Combine(Path.GetDirectoryName(statePath), "session-config.yaml");
            if (File.Exists(statePath))
            {
                var previous = Program.ReadState(statePath);
                if (previous.ManagerPid > 0 && previous.ManagerStartUtcTicks > 0 &&
                    RecoveryWatchdog.IsProcessRunning(previous.ManagerPid, previous.ManagerStartUtcTicks))
                    throw new IOException("此会话仍由另一个管理器持有，未修改代理设置。");
                Program.RestoreProxy(previous, managerLog, systemProxy, delegate { Program.WriteState(statePath, previous); });
                RecoveryWatchdog.StopRecordedCore(previous, corePath);
                DeleteSessionFile(sessionYaml);
                DeleteSessionFile(statePath);
            }
            else if (File.Exists(sessionYaml)) DeleteSessionFile(sessionYaml);
        }


        private void StartWatchdog(ProxyState state)
        {
            int pid;
            using (var manager = Process.GetCurrentProcess()) pid = manager.Id;
            var info = new ProcessStartInfo(watchdogExecutable);
            info.Arguments = "--watchdog " + pid + " " + state.CorePid + " " + Quote(statePath) + " " +
                Quote(managerLog) + " " + Quote("127.0.0.1:" + mixedPort) + " " + Quote(state.SessionId);
            info.UseShellExecute = false; info.CreateNoWindow = true; info.WindowStyle = ProcessWindowStyle.Hidden;
            using (var watchdog = Process.Start(info)) { }
            Program.AppendLog(managerLog, "Started recovery watchdog.");
        }

        private static string Quote(string value)
        { return "\"" + value.Replace("\"", "\\\"") + "\""; }
        public void Dispose() { Stop(); }
    }
}
