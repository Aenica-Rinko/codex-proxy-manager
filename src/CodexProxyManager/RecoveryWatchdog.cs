// Copyright (c) 2026 Rinko
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace CodexProxyManager
{
    internal static class RecoveryWatchdog
    {
        internal static void Run(string[] args)
        { Run(args, new WindowsSystemProxyAdapter()); }

        internal static void Run(string[] args, ISystemProxyAdapter adapter)
        {
            if (args == null || args.Length < 5) return;
            int managerPid;
            int corePid;
            if (!Int32.TryParse(args[1], out managerPid) || !Int32.TryParse(args[2], out corePid)) return;
            string statePath = args[3];
            string logPath = args[4];
            try
            {
                if (!File.Exists(statePath)) return;
                ProxyState owned = Program.ReadState(statePath);
                if (owned.CorePid != corePid || (args.Length >= 7 && owned.SessionId != args[6])) return;
                if (owned.ManagerPid > 0 && owned.ManagerPid != managerPid) return;
                while (IsProcessRunning(managerPid, owned.ManagerStartUtcTicks))
                {
                    // A normal stop removes the session state before the manager exits.
                    // Exit immediately so old watchdog processes cannot accumulate.
                    if (!File.Exists(statePath) || !OwnsSession(Program.ReadState(statePath), owned)) return;
                    Thread.Sleep(1000);
                }
                SessionRecoveryLock.Run(statePath, delegate
                {
                    if (!File.Exists(statePath)) return;
                    var current = Program.ReadState(statePath);
                    if (!OwnsSession(current, owned)) return;
                    Program.AppendLog(logPath, "Watchdog detected an unexpected manager exit.");
                    // On failure keep the journal and core for the next manager's CleanupPending retry.
                    Program.RestoreProxy(current, logPath, adapter, delegate { Program.WriteState(statePath, current); });
                    StopRecordedCore(current, current.CoreExecutablePath);
                    ProxySessionService.DeleteSessionFile(Path.Combine(Path.GetDirectoryName(statePath), "session-config.yaml"));
                    ProxySessionService.DeleteSessionFile(statePath);
                    Program.AppendLog(logPath, "Watchdog cleanup finished.");
                });
            }
            catch (Exception ex) { Program.AppendLog(logPath, "Watchdog error: " + ex.Message); }
        }

        internal static bool OwnsSession(ProxyState current, ProxyState owned)
        {
            return current != null && owned != null && current.CorePid == owned.CorePid &&
                String.Equals(current.SessionId, owned.SessionId, StringComparison.Ordinal);
        }

        internal static void StopRecordedCore(ProxyState state, string expectedPath)
        {
            if (state.CorePid <= 0 || state.CoreStartUtcTicks <= 0 || String.IsNullOrEmpty(expectedPath) ||
                String.IsNullOrEmpty(state.CoreExecutablePath) || !PrivacyLog.SafePath(expectedPath) ||
                !String.Equals(Path.GetFullPath(expectedPath), Path.GetFullPath(state.CoreExecutablePath), StringComparison.OrdinalIgnoreCase) ||
                !String.Equals(Path.GetFileName(expectedPath), "mihomo.exe", StringComparison.OrdinalIgnoreCase)) return;
            Process core;
            try { core = Process.GetProcessById(state.CorePid); } catch (ArgumentException) { return; }
            using (core)
            {
                if (core.HasExited || core.StartTime.ToUniversalTime().Ticks != state.CoreStartUtcTicks ||
                    !String.Equals(core.MainModule.FileName, Path.GetFullPath(expectedPath), StringComparison.OrdinalIgnoreCase)) return;
                if (!ProcessIdentity.TryTerminate(core, expectedPath, state.CoreStartUtcTicks) && !core.HasExited)
                    throw new IOException("无法核实残留核心已停止。");
                ProxySessionService.ConfirmCoreExited(delegate { return core.WaitForExit(5000); });
            }
        }

        internal static bool IsProcessRunning(int pid, long startTicks)
        {
            try
            {
                using (Process process = Process.GetProcessById(pid))
                    return !process.HasExited && (startTicks <= 0 || process.StartTime.ToUniversalTime().Ticks == startTicks);
            }
            catch { return false; }
        }
    }

}
