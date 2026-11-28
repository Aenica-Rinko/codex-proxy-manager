// Copyright (c) 2026 Rinko
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Threading;

namespace CodexProxyManager
{
    internal enum SessionPhase { Idle, Starting, Active, Stopping, Exiting, CleanupPending }

    internal struct TrafficRates
    {
        internal double DownloadBytesPerSecond;
        internal double UploadBytesPerSecond;
        internal long DownloadTotal;
        internal long UploadTotal;
    }

    // Encapsulates cumulative-to-rate traffic sampling so UI orchestration
    // does not track raw sample timestamps inline.
    internal sealed class TrafficMeter
    {
        private DateTime previousSampleUtc = DateTime.MinValue;
        private long previousDownloadTotal;
        private long previousUploadTotal;

        internal long PreviousDownloadTotal { get { return previousDownloadTotal; } }
        internal long PreviousUploadTotal { get { return previousUploadTotal; } }

        internal TrafficRates Record(TrafficSnapshot snapshot, DateTime utcNow)
        {
            if (snapshot == null) throw new ArgumentNullException("snapshot");
            double seconds = Math.Max(0.2, (utcNow - previousSampleUtc).TotalSeconds);
            double down = previousSampleUtc == DateTime.MinValue
                ? 0 : Math.Max(0, snapshot.DownloadTotal - previousDownloadTotal) / seconds;
            double up = previousSampleUtc == DateTime.MinValue
                ? 0 : Math.Max(0, snapshot.UploadTotal - previousUploadTotal) / seconds;
            previousSampleUtc = utcNow;
            previousDownloadTotal = snapshot.DownloadTotal;
            previousUploadTotal = snapshot.UploadTotal;
            return new TrafficRates
            {
                DownloadBytesPerSecond = down,
                UploadBytesPerSecond = up,
                DownloadTotal = snapshot.DownloadTotal,
                UploadTotal = snapshot.UploadTotal
            };
        }

        internal void ClearSampleTimestamp()
        {
            previousSampleUtc = DateTime.MinValue;
        }

        internal void Reset()
        {
            previousSampleUtc = DateTime.MinValue;
            previousDownloadTotal = 0;
            previousUploadTotal = 0;
        }
    }

    // Centralizes ManagerContext session lifecycle phase, single-flight operation gating,
    // revision invalidation, and periodic tick counters.
    internal sealed class SessionCoordinator
    {
        internal const int MissingTargetAutoStopTicks = 4;
        internal const int CatalogRefreshTickInterval = 5;
        internal const int HealthCheckTickInterval = 30;

        private readonly object gate = new object();
        private SessionPhase phase = SessionPhase.Idle;
        private bool busy;
        private bool coreReachable;
        private bool sawTarget;
        private int revision;
        private int missingTargetTicks;
        private int dashboardTicks;
        private int healthCheckTicks;
        private int healthCheckRunning;
        private int readinessRevision = -1;
        private DateTime nextReadinessCheckUtc = DateTime.MinValue;

        internal SessionPhase Phase { get { lock (gate) { return phase; } } }
        internal bool IsActive { get { lock (gate) { return phase == SessionPhase.Active; } } }
        internal bool IsBusy { get { lock (gate) { return busy; } } }
        internal bool IsExiting { get { lock (gate) { return phase == SessionPhase.Exiting; } } }
        internal bool CoreReachable { get { lock (gate) { return coreReachable; } } set { lock (gate) { coreReachable = value; } } }
        internal int Revision { get { return Volatile.Read(ref revision); } }
        internal int ReadinessRevision { get { lock (gate) { return readinessRevision; } } }

        internal int IncrementRevision()
        {
            return Interlocked.Increment(ref revision);
        }

        internal bool TryBeginOperation(bool requireActive, bool requireIdle, out int opRevision)
        {
            lock (gate)
            {
                opRevision = Volatile.Read(ref revision);
                if (busy || phase == SessionPhase.Exiting || phase == SessionPhase.CleanupPending) return false;
                if (requireActive && phase != SessionPhase.Active) return false;
                if (requireIdle && phase != SessionPhase.Idle) return false;
                busy = true;
                opRevision = Interlocked.Increment(ref revision);
                return true;
            }
        }

        internal bool TryBeginStart(out int opRevision)
        {
            lock (gate)
            {
                opRevision = Volatile.Read(ref revision);
                if (busy || phase != SessionPhase.Idle) return false;
                busy = true;
                phase = SessionPhase.Starting;
                opRevision = Interlocked.Increment(ref revision);
                return true;
            }
        }

        internal bool TryBeginStop(out int opRevision)
        {
            lock (gate)
            {
                opRevision = Volatile.Read(ref revision);
                if (busy || phase == SessionPhase.Exiting) return false;
                busy = true;
                phase = SessionPhase.Stopping;
                opRevision = Interlocked.Increment(ref revision);
                return true;
            }
        }

        internal bool TryBeginExit(out int opRevision)
        {
            lock (gate)
            {
                opRevision = Volatile.Read(ref revision);
                if (busy || phase == SessionPhase.Exiting) return false;
                busy = true;
                phase = SessionPhase.Exiting;
                opRevision = Interlocked.Increment(ref revision);
                return true;
            }
        }

        internal void CompleteStartSuccess()
        {
            lock (gate)
            {
                phase = SessionPhase.Active;
                sawTarget = true;
                missingTargetTicks = 0;
                coreReachable = true;
                busy = false;
            }
        }

        internal bool CompleteCleanup(Action stop)
        {
            // Never hold the coordinator lock across process I/O. The caller owns the
            // lifecycle operation; a failed stop must not release the session as idle.
            try { stop(); }
            catch
            {
                lock (gate)
                {
                    Interlocked.Increment(ref revision);
                    phase = SessionPhase.CleanupPending;
                    coreReachable = false;
                }
                throw;
            }
            lock (gate)
            {
                bool wasActive = sawTarget;
                Interlocked.Increment(ref revision);
                if (phase != SessionPhase.Exiting) phase = SessionPhase.Idle;
                coreReachable = false;
                sawTarget = false;
                missingTargetTicks = 0;
                dashboardTicks = 0;
                healthCheckTicks = 0;
                return wasActive;
            }
        }

        internal void EndOperation()
        {
            lock (gate)
            {
                busy = false;
                if (phase == SessionPhase.Starting) phase = SessionPhase.Idle;
                else if (phase == SessionPhase.Stopping || phase == SessionPhase.Exiting)
                {
                    phase = SessionPhase.CleanupPending;
                    coreReachable = false;
                }
            }
        }

        internal bool RecordTargetPresence(bool running)
        {
            lock (gate)
            {
                if (phase != SessionPhase.Active || !sawTarget) return false;
                if (running) { missingTargetTicks = 0; return false; }
                return ++missingTargetTicks >= MissingTargetAutoStopTicks;
            }
        }

        internal bool ShouldRefreshCatalog(int currentNodeCount)
        {
            lock (gate)
            {
                return currentNodeCount == 0 || ++dashboardTicks % CatalogRefreshTickInterval == 0;
            }
        }

        internal void ForceCatalogRefreshNextTick()
        {
            lock (gate) { dashboardTicks = CatalogRefreshTickInterval - 1; }
        }

        internal bool ShouldTriggerHealthCheck(bool autoFailover)
        {
            lock (gate)
            {
                if (!autoFailover || phase != SessionPhase.Active || busy) return false;
                if (++healthCheckTicks < HealthCheckTickInterval) return false;
                healthCheckTicks = 0;
                return true;
            }
        }

        internal bool TryEnterHealthCheck()
        {
            return Interlocked.CompareExchange(ref healthCheckRunning, 1, 0) == 0;
        }

        internal void ExitHealthCheck()
        {
            Interlocked.Exchange(ref healthCheckRunning, 0);
        }

        internal bool NeedsReadinessCheck(int currentRevision, DateTime utcNow, out bool revisionChanged)
        {
            lock (gate)
            {
                revisionChanged = readinessRevision != currentRevision;
                if (!revisionChanged && utcNow < nextReadinessCheckUtc) return false;
                return true;
            }
        }

        internal void ScheduleNextReadinessCheck(DateTime utcNow, int seconds)
        {
            lock (gate) { nextReadinessCheckUtc = utcNow.AddSeconds(seconds); }
        }

        internal void RecordReadinessApplied(int appliedRevision, DateTime utcNow, int seconds)
        {
            lock (gate)
            {
                readinessRevision = appliedRevision;
                nextReadinessCheckUtc = utcNow.AddSeconds(seconds);
            }
        }

        internal void InvalidateReadinessSchedule()
        {
            lock (gate) { nextReadinessCheckUtc = DateTime.MinValue; }
        }
    }
}
