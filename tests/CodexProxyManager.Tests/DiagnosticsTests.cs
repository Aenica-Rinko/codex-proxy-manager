using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace CodexProxyManager
{
    internal static class DiagnosticsTests
    {
        internal static void RunFirstRun(string scratch)
        {
            string root = Path.Combine(scratch, "unconfigured-diagnostics");
            string user = Path.Combine(root, "fixture-user");
            Directory.CreateDirectory(user);
            string settings = Path.Combine(user, "settings.json");
            File.WriteAllText(settings, "private-fixture-invalid-settings");
            DiagnosticInput input = Diagnostics.ReadSavedInput(root, user);
            Assert(input.SetupRequired && input.ConfigPath == null && input.StatePath == null && input.MixedPort == 0,
                "Missing-core diagnostics consulted a different installation");
            DiagnosticReport report = Diagnostics.Collect(input, true, CancellationToken.None);
            Assert(report.Rows.Exists(r => r.Code == "SESSION" && r.Status == "注意") &&
                report.Rows.Exists(r => r.Code == "NODE_PROBE" && r.Status == "跳过") &&
                !report.Rows.Exists(r => r.Code == "LOCAL_PORT") && !report.ToText().Contains(root) &&
                !report.ToText().Contains("private-fixture-invalid-settings"), "First-run report lost scope or privacy");
            Assert(File.ReadAllText(settings) == "private-fixture-invalid-settings" &&
                Directory.GetFiles(user).Length == 1, "Read-only diagnostics changed private fixture state");
            string exported = Path.Combine(root, "中文 诊断.txt");
            File.WriteAllText(exported, "old-fixture");
            Diagnostics.WriteExport(exported, report);
            byte[] bytes = File.ReadAllBytes(exported);
            Assert(bytes.Length > 3 && bytes[0] == 239 && bytes[1] == 187 && bytes[2] == 191 &&
                File.ReadAllText(exported) == report.ToText(), "Export bytes did not match the displayed redacted report");
            bool blocked = false;
            try { Diagnostics.WriteExport(exported + ":fixture", report); } catch (InvalidDataException) { blocked = true; }
            Assert(blocked && File.ReadAllText(exported) == report.ToText() && Directory.GetFiles(root).Length == 1,
                "Rejected export changed existing content or left an output file");
            Console.WriteLine("PASS first-run diagnostics: no settings read without core, no endpoint probes or private data in export");
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        internal static void Run(DiagnosticInput input)
        {
            var report = Diagnostics.Collect(input, false, CancellationToken.None);
            Assert(report.Rows.Exists(r => r.Code == "CORE_API" && r.Status == "通过"), "Diagnostic core API check failed");
            Assert(report.Rows.Exists(r => r.Code == "NODE_API" && r.Status == "通过"), "Diagnostic node API check failed");
            Assert(report.Rows.Exists(r => r.Code == "NODE_PROBE" && r.Status == "跳过"), "Diagnostic must not probe internet by default");
            string exported = report.ToText();
            foreach (string privateValue in new[] { input.CorePath, input.ConfigPath, input.CoreSecret, input.NodeSecret, input.GroupName, "Local Upstream" })
                Assert(String.IsNullOrEmpty(privateValue) || !exported.Contains(privateValue), "Report exposed private input");

            string validSecret = input.CoreSecret;
            input.CoreSecret = "wrong-test-secret";
            var denied = Diagnostics.Collect(input, false, CancellationToken.None);
            Assert(denied.Rows.Exists(r => r.Code == "CORE_API" && r.Status == "失败" && r.Message.Contains("密钥")), "401 must identify authentication failure");
            input.CoreSecret = validSecret;

            input.SessionActive = false;
            var stopped = Diagnostics.Collect(input, true, CancellationToken.None);
            Assert(stopped.Rows.Exists(r => r.Code == "CORE_API" && r.Status == "跳过"), "Stopped session must skip API access");
            Assert(stopped.Rows.Exists(r => r.Code == "LOCAL_PORT" && r.Status == "注意"), "Occupied port in stopped session must be identified");
            input.CleanupPending = true;
            input.SessionActive = true; // Pending beats a stale 'active' snapshot.
            var pending = Diagnostics.Collect(input, false, CancellationToken.None);
            Assert(pending.Rows.Exists(r => r.Code == "SESSION" && r.Status == "注意" && r.Message.Contains("清理未完成")),
                "Pending cleanup was reported as stopped");
            Assert(pending.Rows.Exists(r => r.Code == "CORE_API" && r.Status == "跳过"), "Pending cleanup made an API call");
            input.CleanupPending = false;
            input.SessionActive = true;

            var fake = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(
                "{\"connections\":[{\"metadata\":{\"process\":\"Probe.exe\",\"host\":\"private-host\",\"processPath\":\"C:/private-user/Probe.exe\"},\"chains\":[\"private-node-secret\",\"private-group\"]},{\"metadata\":{\"process\":\"Other.exe\"},\"chains\":[\"DIRECT\"]}]}");
            var flow = new DiagnosticReport();
            Diagnostics.AnalyzeConnections(fake, new[] { "Probe.exe" }, flow);
            Assert(flow.Rows[0].Message.Contains("代理 1") && flow.Rows[0].Message.Contains("直连 0"), "Flow check must filter target process");
            Assert(!flow.ToText().Contains("private-") && !flow.ToText().Contains("Probe.exe"), "Flow report leaked metadata");
            var empty = new DiagnosticReport();
            Diagnostics.AnalyzeConnections(new JavaScriptSerializer().Deserialize<Dictionary<string, object>>("{\"connections\":[]}"), new[] { "Probe.exe" }, empty);
            Assert(empty.Rows[0].Status == "注意" && empty.Rows[0].Message.Contains("空闲"), "No active connections must not claim definite routing failure");
            Assert(!Diagnostics.Explain(new IOException("secret-user subscription-token")).Contains("secret-user"), "Raw exception reached report");

            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                var accepted = listener.AcceptTcpClientAsync();
                string url = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port;
                var attempt = Task.Run(delegate
                {
                    try { Diagnostics.ReadApi(url, "", "/version", 250); return "unexpected-success"; }
                    catch (Exception ex) { return Diagnostics.Explain(ex); }
                });
                Assert(accepted.Wait(2000), "Timeout fixture did not accept connection");
                using (TcpClient socket = accepted.Result)
                {
                    Assert(attempt.Wait(2500) && attempt.Result.Contains("超时"), "Unresponsive controller must time out");
                }
            }
            finally { listener.Stop(); }
            Console.WriteLine("PASS diagnostics: live APIs, auth failure, occupied port, no automatic internet probe, process filtering, privacy and timeout");
        }
    }
}
