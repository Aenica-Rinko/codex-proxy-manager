// Copyright (c) 2026 Rinko
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace CodexProxyManager
{
    internal sealed class ApplicationProcess
    {
        internal readonly int Id;
        internal readonly long Started;
        internal readonly string Executable;
        internal readonly bool HasWindow;
        internal ApplicationProcess(int id, long started, string executable, bool window)
        { Id = id; Started = started; Executable = executable; HasWindow = window; }
    }

    internal sealed class ApplicationProcessScan
    {
        internal readonly List<ApplicationProcess> Processes = new List<ApplicationProcess>();
        internal int Unverified;
    }

    internal enum TerminationResult { Ended, Gone, IdentityChanged, Failed }

    // Only the reviewed snapshot is actionable. No process-tree/name-based termination,
    // privilege escalation, command-line logging or automatic termination on refresh.
    internal static class ApplicationProcesses
    {
        internal static ApplicationProcessScan Scan(string executable)
        {
            string path = Path.GetFullPath(executable);
            var result = new ApplicationProcessScan();
            Process[] candidates = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path));
            try
            {
                foreach (Process process in candidates)
                {
                    try
                    {
                        if (process.HasExited) continue;
                        long started = process.StartTime.ToUniversalTime().Ticks;
                        string actual = process.MainModule.FileName;
                        if (!String.Equals(actual, path, StringComparison.OrdinalIgnoreCase)) continue;
                        if (result.Processes.Count >= 256) { result.Unverified++; continue; }
                        if (!process.HasExited)
                            result.Processes.Add(new ApplicationProcess(process.Id, started, path, process.MainWindowHandle != IntPtr.Zero));
                    }
                    catch { result.Unverified++; }
                }
            }
            finally { foreach (Process process in candidates) process.Dispose(); }
            return result;
        }

        internal static TerminationResult Terminate(ApplicationProcess reviewed, string executable, string protectedCore)
        {
            if (reviewed == null) return TerminationResult.IdentityChanged;
            string path = Path.GetFullPath(executable);
            using (Process self = Process.GetCurrentProcess())
                if (reviewed.Id == self.Id || String.Equals(path, self.MainModule.FileName, StringComparison.OrdinalIgnoreCase))
                    return TerminationResult.IdentityChanged;
            if (!String.Equals(path, reviewed.Executable, StringComparison.OrdinalIgnoreCase) ||
                String.Equals(path, protectedCore, StringComparison.OrdinalIgnoreCase)) return TerminationResult.IdentityChanged;
            try
            {
                using (Process process = Process.GetProcessById(reviewed.Id))
                {
                    // HasExited retains the process handle; match start time and full path
                    // again immediately before Kill to avoid acting on a recycled PID.
                    if (process.HasExited) return TerminationResult.Gone;
                    if (!ProcessIdentity.Matches(process, path, reviewed.Started)) return TerminationResult.IdentityChanged;
                    process.Kill();
                    return process.WaitForExit(2000) ? TerminationResult.Ended : TerminationResult.Failed;
                }
            }
            catch (ArgumentException) { return TerminationResult.Gone; }
            catch { return TerminationResult.Failed; }
        }
    }
}
