// Copyright (c) 2026 Rinko
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Web.Script.Serialization;

namespace CodexProxyManager
{
    internal static class ServiceTests
    {
        private static void Check(bool value, string message) { if (!value) throw new Exception("Service: " + message); }
        private sealed class FixtureClient : IControllerClient
        {
            internal readonly List<string> Writes = new List<string>(), Deletes = new List<string>();
            internal string LastBody;
            internal Func<string, Dictionary<string, object>> Reader;
            public Dictionary<string, object> Read(string path) { return Reader(path); }
            public void Put(string path, string body, int timeout) { Writes.Add(path); LastBody = body; }
            public void Delete(string path) { Deletes.Add(path); }
            public void Patch(string path, string body) { Writes.Add(path); LastBody = body; }
        }
        private static Dictionary<string, object> Json(string text)
        { return new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(text); }

        internal static void Run(string scratch)
        {
            TestSystemProxy(scratch);
            var core = new FixtureClient { Reader = delegate { return Json("{\"downloadTotal\":42,\"uploadTotal\":7,\"connections\":[{},{}]}"); } };
            var external = new FixtureClient { Reader = delegate(string path)
            {
                if (path == "/proxies") return Json("{\"proxies\":{\"GLOBAL\":{\"type\":\"Selector\",\"all\":[\"fast\",\"slow\",\"REJECT\"]}," +
                    "\"Group /#\":{\"type\":\"Selector\",\"now\":\"fast\",\"all\":[\"fast\",\"slow\",\"DIRECT\"]}," +
                    "\"smaller\":{\"type\":\"Selector\",\"all\":[\"slow\"]},\"fast\":{\"type\":\"Vless\",\"history\":[{\"delay\":55},{\"delay\":25}]}," +
                    "\"slow\":{\"type\":\"Socks5\"}}}");
                if (path.StartsWith("/group/")) return Json("{\"fast\":20,\"slow\":200}");
                if (path == "/providers/proxies") return Json("{\"providers\":{\"remote /#\":{\"vehicleType\":\"HTTP\"},\"local\":{\"vehicleType\":\"File\"}}}");
                return Json("{\"delay\":31}");
            } };
            var service = new NodeControlService(core, external, "Group /#");
            var catalog = service.ReadCatalog();
            Check(catalog.Group == "Group /#" && catalog.Nodes.Count == 2 && catalog.Nodes[0].Delay == 25, "Preferred group/leaf/history parsing changed");
            Check(new NodeControlService(core, external, null).ReadCatalog().Group == "Group /#", "Automatic selector scoring changed");
            bool rejected = false;
            try { new NodeControlService(core, external, "missing").ReadCatalog(); } catch (InvalidDataException) { rejected = true; }
            Check(rejected, "Missing configured group silently controlled another group");
            var measured = service.MeasureDelays(catalog.Group, catalog.Nodes);
            Check(measured[0].Delay == 20 && catalog.Nodes[0].Delay == 25 && !Object.ReferenceEquals(measured[0], catalog.Nodes[0]), "Measurement mutated a shared snapshot");
            Check(NodeControlService.Fastest(measured).Name == "fast" &&
                NodeControlService.Fastest(new[] { new NodeInfo { Name = "unavailable", Delay = -1 } }) == null, "Invalid delay selected");
            service.Switch(catalog.Group, "slow");
            Check(external.Writes[0] == "/proxies/" + Uri.EscapeDataString(catalog.Group) &&
                new JavaScriptSerializer().Deserialize<Dictionary<string, string>>(external.LastBody)["name"] == "slow", "Switch did not preserve escaped identities");
            Check(core.Deletes.SequenceEqual(new[] { "/connections" }) && external.Deletes.Count == 0, "External client's connections were reset");
            Check(service.RefreshProviders() == 1 && external.Writes.Last() == "/providers/proxies/" + Uri.EscapeDataString("remote /#"), "File provider refreshed / provider name changed");
            Check(service.ProbeNode("fast") == 31 && service.ReadTraffic().Connections == 2, "Health/traffic contract changed");
            Check(service.Health.Record("fast", false) == 1 && service.Health.Record("fast", false) == 2 &&
                service.Health.Record("fast", false) == NodeHealthPolicy.FailoverThreshold, "Failover threshold changed");
            Check(service.Health.Record("slow", false) == 1 && service.Health.Record("slow", true) == 0, "Health failures crossed node boundary");
            service.Health.Reset(); Check(service.Health.Record("fast", false) == 1, "Health reset failed");

            var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
            using (var entered = new ManualResetEvent(false))
            using (var release = new ManualResetEvent(false))
            using (var complete = new ManualResetEvent(false))
            {
                try
                {
                    core.Reader = delegate { entered.Set(); release.WaitOne(3000); return Json("{\"connections\":[],\"downloadTotal\":0}"); };
                    var poller = new DashboardPoller(); int callbacks = 0;
                    int port = ((IPEndPoint)listener.LocalEndpoint).Port;
                    Check(poller.Begin(port, service, false, delegate(DashboardSnapshot snapshot) { Interlocked.Increment(ref callbacks); complete.Set(); }), "Poll not scheduled");
                    Check(entered.WaitOne(2000) && poller.IsPending, "Poll did not enter controller");
                    Check(!poller.Begin(port, service, false, delegate { Interlocked.Increment(ref callbacks); }), "Overlapping poll accepted");
                    release.Set(); Check(complete.WaitOne(3000), "Poll callback missing");
                    SpinWait.SpinUntil(delegate { return !poller.IsPending; }, 3000);
                    Check(callbacks == 1 && !poller.IsPending, "Poll gate did not reset");
                    complete.Reset(); core.Reader = delegate { throw new IOException("fixture-only-error"); };
                    bool failed = false;
                    poller.Begin(port, service, false, delegate(DashboardSnapshot snapshot) { failed = snapshot.ReadFailed && snapshot.Traffic == null; complete.Set(); });
                    Check(complete.WaitOne(3000) && failed, "Poll error escaped or was presented as traffic success");
                    SpinWait.SpinUntil(delegate { return !poller.IsPending; }, 3000);
                }
                finally { release.Set(); listener.Stop(); }
            }

            string state = Path.Combine(scratch, "unowned-service-state.json");
            var existing = new ProxyState { NetworkMode = "process", CorePid = Int32.MaxValue }; Program.WriteState(state, existing);
            using (var session = new ProxySessionService(new StartupProfile { ProjectRoot = scratch, CoreHome = scratch,
                ConfigPath = Path.Combine(scratch, "missing-profile.yaml"), StatePath = state, ManagerLog = Path.Combine(scratch, "service.log"),
                CoreOutLog = Path.Combine(scratch, "service.out.log"), CoreErrLog = Path.Combine(scratch, "service.err.log"),
                MixedPort = 27899, ControllerPort = 27900, ControllerSecret = "fixture-only-secret" }))
            {
                session.Stop(); session.Stop();
                Check(!session.CoreAlive && RecoveryWatchdog.OwnsSession(Program.ReadState(state), existing), "Idle service erased state it did not create");
            }
            var coordinator = new SessionCoordinator();
            int opRev;
            Check(coordinator.Phase == SessionPhase.Idle && !coordinator.IsActive && !coordinator.IsBusy, "initial coordinator phase");
            Check(!coordinator.TryBeginOperation(true, false, out opRev), "active-only operation allowed while idle");
            Check(coordinator.TryBeginStart(out opRev) && coordinator.Phase == SessionPhase.Starting && coordinator.IsBusy && opRev == 1, "start transition");
            Check(!coordinator.TryBeginStop(out opRev), "overlapping stop allowed while starting");
            coordinator.CompleteStartSuccess();
            Check(coordinator.IsActive && !coordinator.IsBusy && coordinator.CoreReachable, "start completion");
            Check(coordinator.TryEnterHealthCheck() && !coordinator.TryEnterHealthCheck(), "overlapping health check allowed");
            coordinator.ExitHealthCheck();
            Check(coordinator.TryEnterHealthCheck(), "health check lock not released");
            coordinator.ExitHealthCheck();
            Check(coordinator.TryBeginStop(out opRev) && coordinator.Phase == SessionPhase.Stopping && coordinator.IsBusy, "stop transition");
            Check(coordinator.CompleteCleanup(delegate { }), "stopped event lost");
            coordinator.EndOperation();
            Check(coordinator.Phase == SessionPhase.Idle && !coordinator.IsActive && !coordinator.IsBusy && !coordinator.CoreReachable, "stopped state");

            foreach (string operation in new[] { "stop", "exit", "failed-start rollback" })
            {
                Check(coordinator.TryBeginStart(out opRev), "cannot start fixture operation");
                if (operation != "failed-start rollback")
                {
                    coordinator.CompleteStartSuccess();
                    Check(operation == "stop" ? coordinator.TryBeginStop(out opRev) : coordinator.TryBeginExit(out opRev),
                        "cannot begin cleanup fixture");
                }
                int beforeFailure = coordinator.Revision;
                bool failed = false;
                try { coordinator.CompleteCleanup(delegate { throw new IOException("fixture cleanup failure"); }); }
                catch (IOException) { failed = true; }
                Check(failed && coordinator.Phase == SessionPhase.CleanupPending && coordinator.IsBusy &&
                    coordinator.Revision > beforeFailure, "cleanup failure lost ownership or failed to invalidate callbacks");
                coordinator.EndOperation();
                Check(coordinator.Phase == SessionPhase.CleanupPending && !coordinator.IsBusy && !coordinator.IsActive &&
                    !coordinator.CoreReachable, "cleanup failure reported idle or healthy");
                Check(!coordinator.TryBeginStart(out opRev) && !coordinator.TryBeginOperation(false, true, out opRev) &&
                    !coordinator.TryBeginOperation(true, false, out opRev) && !coordinator.TryBeginOperation(false, false, out opRev) &&
                    !coordinator.ShouldTriggerHealthCheck(true),
                    "pending cleanup allowed configuration, start, write, or automatic retry");
                if (operation == "exit")
                {
                    Check(coordinator.TryBeginExit(out opRev), "exit retry blocked");
                    Check(coordinator.CompleteCleanup(delegate { }) && coordinator.IsExiting, "successful exit retry left exiting phase");
                    coordinator = new SessionCoordinator();
                }
                else
                {
                    Check(coordinator.TryBeginStop(out opRev), "stop retry blocked");
                    Check(coordinator.CompleteCleanup(delegate { }) == (operation == "stop"), "retry recorded wrong stopped event");
                    coordinator.EndOperation();
                    Check(coordinator.Phase == SessionPhase.Idle && !coordinator.IsBusy &&
                        coordinator.TryBeginOperation(false, true, out opRev), "successful retry did not re-enable configuration");
                    coordinator.EndOperation();
                }
            }
            var pendingWithoutCompletion = new SessionCoordinator();
            Check(pendingWithoutCompletion.TryBeginStop(out opRev), "idle cleanup fixture not started");
            pendingWithoutCompletion.EndOperation();
            Check(pendingWithoutCompletion.Phase == SessionPhase.CleanupPending, "missing stop completion silently allowed idle");

            foreach (Func<bool> exitStatus in new Func<bool>[] { delegate { return false; },
                delegate { throw new InvalidOperationException("fixture cannot observe core exit"); } })
            {
                var unknown = new SessionCoordinator();
                Check(unknown.TryBeginStop(out opRev), "stop guard fixture did not start");
                bool stopRejected = false;
                try { unknown.CompleteCleanup(delegate { ProxySessionService.ConfirmCoreExited(exitStatus); }); }
                catch (IOException) { stopRejected = true; }
                unknown.EndOperation();
                Check(stopRejected && unknown.Phase == SessionPhase.CleanupPending, "unknown/live core reported stopped");
                Check(unknown.TryBeginStop(out opRev), "unknown core retry blocked");
                unknown.CompleteCleanup(delegate { ProxySessionService.ConfirmCoreExited(delegate { return true; }); });
                unknown.EndOperation();
                Check(unknown.Phase == SessionPhase.Idle, "confirmed core exit did not clear recovery state");
            }

            var meter = new TrafficMeter();
            DateTime t0 = new DateTime(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc);
            var firstRate = meter.Record(new TrafficSnapshot { DownloadTotal = 1000, UploadTotal = 500 }, t0);
            Check(firstRate.DownloadBytesPerSecond == 0 && firstRate.UploadBytesPerSecond == 0 && meter.PreviousDownloadTotal == 1000, "first sample should not spike");
            var secondRate = meter.Record(new TrafficSnapshot { DownloadTotal = 3000, UploadTotal = 1500 }, t0.AddSeconds(2));
            Check(Math.Abs(secondRate.DownloadBytesPerSecond - 1000) < 0.01 && Math.Abs(secondRate.UploadBytesPerSecond - 500) < 0.01, "rate computation wrong");
            meter.Reset();
            Check(meter.PreviousDownloadTotal == 0 && meter.PreviousUploadTotal == 0, "meter reset failed");

            Console.WriteLine("PASS services: selector policy, snapshot isolation, split-controller writes, failover boundary, single-flight polling, session coordinator, traffic meter and session ownership");
        }

        internal sealed class MemoryProxy : ISystemProxyAdapter
        {
            internal SystemProxySnapshot Values = new SystemProxySnapshot();
            internal string Fail;
            internal int Refreshes;
            public SystemProxySnapshot Read()
            { return new SystemProxySnapshot { Enabled = Values.Enabled, Server = Values.Server, Pac = Values.Pac }; }
            private void Demand(string name) { if (Fail == name) throw new IOException("fixture denied " + name); }
            public void SetServer(string value) { Demand("server"); Values.Server = value; }
            public void SetPac(string value) { Demand("pac"); Values.Pac = value; }
            public void SetEnabled(int? value) { Demand("enable"); Values.Enabled = value; }
            public void Refresh() { Demand("refresh"); Refreshes++; }
        }

        private static void TestSystemProxy(string scratch)
        {
            const string endpoint = "127.0.0.1:27899";
            string root = Path.Combine(scratch, "system-proxy-memory");
            Directory.CreateDirectory(root);
            string journal = Path.Combine(root, "manager-state.json"), log = Path.Combine(root, "manager.log");
            var memory = new MemoryProxy { Values = new SystemProxySnapshot { Server = "fixture:8080", Pac = "fixture.pac" } };
            var prior = memory.Read();
            var state = new ProxyState { NetworkMode = "process", CorePid = Int32.MaxValue };
            Action persist = delegate { Program.WriteState(journal, state); };
            SystemProxyLease.Apply(memory, state, endpoint, persist);
            Check(memory.Values.Enabled == 1 && memory.Values.Server == endpoint && memory.Values.Pac == null, "System activation did not set manual proxy");
            var saved = Program.ReadState(journal);
            Check(saved.NetworkMode == "system" && saved.ManagedProxyServer == endpoint && saved.ProxyEnableMissing &&
                saved.ProxyServer == prior.Server && saved.AutoConfigURL == prior.Pac && memory.Refreshes == 1, "System backup lost old values");
            Program.RestoreProxy(saved, log, memory, () => Program.WriteState(journal, saved));
            Check(memory.Read().Matches(prior) && memory.Refreshes == 2, "System restore did not preserve absence/PAC");

            foreach (string changed in new[] { "server", "enable", "pac" })
            {
                state = new ProxyState { NetworkMode = "process" };
                SystemProxyLease.Apply(memory, state, endpoint, persist);
                if (changed == "server") memory.Values.Server = "other:8080";
                if (changed == "enable") memory.Values.Enabled = 0;
                if (changed == "pac") memory.Values.Pac = "new.pac";
                var external = memory.Read();
                Program.RestoreProxy(state, log, memory, persist);
                Check(memory.Values.Matches(external), "System restore clobbered external " + changed);
                memory.Values = new SystemProxySnapshot { Enabled = prior.Enabled, Server = prior.Server, Pac = prior.Pac };
            }

            state = new ProxyState { NetworkMode = "process" };
            memory.Fail = "enable";
            bool failed = false;
            try { SystemProxyLease.Apply(memory, state, endpoint, persist); }
            catch (IOException) { failed = true; }
            Check(failed && memory.Values.Server == endpoint && !Program.ReadState(journal).SystemProxyApplied, "No recoverable journal for interrupted apply");
            memory.Fail = null;
            Program.RestoreProxy(state, log, memory, persist);
            Check(memory.Read().Matches(prior), "Interrupted operation did not roll back");

            state = new ProxyState { NetworkMode = "process", CorePid = Int32.MaxValue };
            SystemProxyLease.Apply(memory, state, endpoint, persist);
            memory.Fail = "refresh";
            int revision;
            var coordinator = new SessionCoordinator();
            var profile = new StartupProfile { ProjectRoot = root, CoreHome = root, ConfigPath = Path.Combine(root, "unused.yaml"),
                StatePath = journal, ManagerLog = log, MixedPort = 27899, ControllerPort = 27900, ControllerSecret = "fixture" };
            using (var session = new ProxySessionService(profile, memory))
            {
                Check(coordinator.TryBeginStop(out revision), "Cannot start session recovery");
                failed = false;
                try { coordinator.CompleteCleanup(session.Recover); }
                catch (IOException) { failed = true; }
                coordinator.EndOperation();
                Check(failed && coordinator.Phase == SessionPhase.CleanupPending && File.Exists(journal) &&
                    Program.ReadState(journal).SystemProxyRestoreStarted && memory.Read().Matches(prior), "Failed restore discarded retry state");
                Check(!coordinator.TryBeginStart(out revision), "Failed restoration did not lock new sessions");
                memory.Fail = null;
                Check(coordinator.TryBeginStop(out revision), "Cannot retry system restore");
                coordinator.CompleteCleanup(session.Stop);
                coordinator.EndOperation();
                Check(coordinator.Phase == SessionPhase.Idle && !File.Exists(journal), "System resume after cleanup failure did not succeed");
            }

            state = new ProxyState { NetworkMode = "process", CorePid = Int32.MaxValue };
            SystemProxyLease.Apply(memory, state, endpoint, persist);
            memory.Fail = "pac";
            string[] args = { "--watchdog", Int32.MaxValue.ToString(), Int32.MaxValue.ToString(), journal, log, endpoint, state.SessionId };
            RecoveryWatchdog.Run(args, memory);
            Check(File.Exists(journal) && memory.Values.Server == endpoint, "Watchdog lost failed restore journal");
            memory.Fail = null;
            RecoveryWatchdog.Run(args, memory);
            Check(!File.Exists(journal) && memory.Read().Matches(prior), "Watchdog did not restore system settings");
            Console.WriteLine("PASS system proxy (memory only): backup, restore, external takeover, partial writes, CleanupPending and watchdog");
        }
    }
}
