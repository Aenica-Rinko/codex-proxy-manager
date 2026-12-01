// Copyright (c) 2026 Rinko
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace CodexProxyManager
{
    internal sealed class WebUiBridge
    {
        private sealed class Route
        {
            internal bool Private, Idle, Active, Work;
            internal Func<RpcArgs, Task<object>> Run;
        }
        private readonly Dictionary<string, Route> routes = new Dictionary<string, Route>(StringComparer.Ordinal);
        private readonly Func<bool> privacy, busy;
        private readonly Func<SessionPhase> phase;
        private readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024, RecursionLimit = 16 };
        private bool executing;
        internal bool Executing { get { return executing; } }
        private readonly Action<string> send;

        internal WebUiBridge(Func<bool> privacy, Func<bool> busy, Func<SessionPhase> phase, Action<string> send)
        { this.privacy = privacy; this.busy = busy; this.phase = phase; this.send = send; }

        internal void Add(string method, Func<RpcArgs, object> run, bool privateData = false, bool idle = false, bool active = false, bool work = false)
        { AddAsync(method, delegate(RpcArgs args) { return Task.FromResult(run(args)); }, privateData, idle, active, work); }

        internal void AddAsync(string method, Func<RpcArgs, Task<object>> run, bool privateData = false, bool idle = false, bool active = false, bool work = false)
        { routes.Add(method, new Route { Private = privateData, Idle = idle, Active = active, Work = work, Run = run }); }

        internal async Task Receive(string source, string request)
        {
            if (!WebUiResources.IsDocument(source) || request == null || request.Length > 12 * 1024 * 1024) return;
            int id = 0;
            Route route;
            bool ownsWork = false;
            object response;
            try
            {
                var envelope = json.DeserializeObject(request) as Dictionary<string, object>;
                if (envelope == null || envelope.Count != 3 || !envelope.ContainsKey("params")) return;
                object requestId, method;
                if (!envelope.TryGetValue("id", out requestId) || !(requestId is int) || (int)requestId < 1) return;
                id = (int)requestId;
                if (!envelope.TryGetValue("method", out method) || !(method is string) ||
                    !routes.TryGetValue((string)method, out route))
                { Reply(id, false, null, "操作不存在。"); return; }
                var args = envelope["params"] as Dictionary<string, object>;
                if (args == null || args.Count > 16) { Reply(id, false, null, "请求格式无效。"); return; }
                string denial = Denial(route);
                if (denial != null) { Reply(id, false, null, denial); return; }
                if (route.Work) { executing = true; ownsWork = true; }
                response = await route.Run(new RpcArgs(args));
                // A native dialog or asynchronous probe can outlive an incoming privacy change.
                if (route.Private && privacy()) { Reply(id, false, null, "截图隐私模式下不可执行。"); return; }
                if (route.Active && phase() != SessionPhase.Active) { Reply(id, false, null, "代理状态已变化。"); return; }
            }
            catch (ApplicationScopeException ex)
            {
                if (id != 0) Reply(id, false, null, ex.Message); // This type carries only fixed, non-private messages.
                return;
            }
            catch
            {
                if (id != 0) Reply(id, false, null, "操作未完成。请检查输入、应用状态或连接诊断。");
                return; // Never serialize exception text, input, stack traces or local paths.
            }
            finally { if (ownsWork) executing = false; }
            Reply(id, true, response, null);
        }

        private string Denial(Route route)
        {
            if (route.Private && privacy()) return "截图隐私模式下不可执行。";
            SessionPhase current = phase();
            if (route.Idle && current == SessionPhase.CleanupPending) return "代理清理未完成，请先重试停止。";
            if ((route.Idle && current != SessionPhase.Idle) || (route.Active && current != SessionPhase.Active))
                return "当前会话状态不允许此操作。";
            if (route.Work && (busy() || executing)) return "正在处理另一项操作。";
            return null;
        }

        private void Reply(int id, bool ok, object data, string error)
        { Write(new { id = id, ok = ok, data = data, error = error }); }

        internal void Snapshot(object data) { Publish("state.snapshot", data); }
        internal void Traffic(object data) { Publish("traffic.tick", data); }
        internal void Nodes(object data) { Publish("nodes.updated", data); }
        internal void Readiness(object data) { Publish("readiness.updated", data); }
        internal void History(string[] safeHistory) { Publish("history.updated", safeHistory); }
        internal void Toast(string safeText) { Publish("toast", safeText); }
        private void Publish(string name, object data) { Write(new { @event = name, data = data }); }
        private void Write(object value) { send(json.Serialize(value)); }

        internal static object ProjectNodes(IEnumerable<NodeInfo> nodes, ISet<string> favorites, string selected, bool privacy, Func<string, string> token)
        {
            return nodes.Select((node, index) => new
            {
                id = token(node.Name), name = privacy ? "节点 " + (index + 1).ToString("00") : node.Name,
                type = privacy ? "—" : (node.Type ?? ""), delay = node.Delay, favorite = favorites.Contains(node.Name), current = node.Name == selected
            }).ToArray();
        }
    }

    internal sealed class RpcArgs
    {
        private readonly Dictionary<string, object> args;
        internal RpcArgs(Dictionary<string, object> args) { this.args = args; }
        internal string Text(string key, int maximum = 512, bool optional = false)
        {
            object value;
            if (!args.TryGetValue(key, out value) && optional) return "";
            string result = value as string;
            if (result == null || result.Length > maximum || result.IndexOf('\0') >= 0) throw new ArgumentException();
            return result;
        }
        internal int Number(string key, int minimum, int maximum)
        {
            object value;
            if (!args.TryGetValue(key, out value) || !(value is int) || (int)value < minimum || (int)value > maximum)
                throw new ArgumentException();
            return (int)value;
        }
        internal bool Flag(string key, bool optional = false)
        {
            object value;
            if (!args.TryGetValue(key, out value) && optional) return false;
            if (!(value is bool)) throw new ArgumentException();
            return (bool)value;
        }
        internal bool Has(string key) { return args.ContainsKey(key); }
        internal bool Only(string key) { return args.Count == 1 && args.ContainsKey(key); }
    }

    internal sealed class ReviewedProcessCache
    {
        private readonly Dictionary<string, ApplicationProcess> entries = new Dictionary<string, ApplicationProcess>(StringComparer.Ordinal);
        private DateTime expires;
        internal void Clear() { entries.Clear(); expires = DateTime.MinValue; }
        internal object Replace(ApplicationProcessScan scan)
        {
            Clear();
            expires = DateTime.UtcNow.AddSeconds(30);
            return new { unverified = scan.Unverified, processes = scan.Processes.Select(process =>
            {
                string token = Guid.NewGuid().ToString("N");
                entries.Add(token, process);
                return new { token = token, pid = process.Id, window = process.HasWindow,
                    started = new DateTime(process.Started, DateTimeKind.Utc).ToLocalTime().ToString("G"),
                    executable = process.Executable };
            }).ToArray() };
        }
        internal ApplicationProcess Consume(string token, int pid, string selectedExecutable)
        {
            ApplicationProcess reviewed;
            if (DateTime.UtcNow > expires || !entries.TryGetValue(token, out reviewed) ||
                reviewed.Id != pid || !String.Equals(reviewed.Executable, selectedExecutable, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException();
            // The renderer only has an opaque one-use token; PID, exact start ticks and executable remain authoritative in C#.
            entries.Remove(token);
            return reviewed;
        }
    }
}
