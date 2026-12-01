// Copyright (c) 2026 Rinko
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace CodexProxyManager
{
    internal interface IManagerShell : IWin32Window
    {
        Form Window { get; }
        bool ScreenshotPrivacy { get; }
        event EventHandler StartRequested, StopRequested, TestRequested, FastestRequested, RefreshProvidersRequested;
        event EventHandler ProfilesRequested, ApplicationsRequested, ProcessesRequested, DiagnosticsRequested, GroupsRequested, PrivacyRequested, ExitRequested;
        event Action<string> NodeSwitchRequested, NodeProbeRequested;
        void SetScreenshotPrivacy(bool value);
        void SetThemePreferenceRoot(string root);
        void SetLocalProxyEndpoint(string endpoint);
        void SetProfileName(string name);
        void SetApplicationName(string name);
        void SetNodeProfile(string root, string id);
        void SetReadiness(LaunchReadiness readiness);
        void UpdateNodes(IList<NodeInfo> nodes, string current);
        void UpdateStatus(bool active, string status, string node, double down, double up, long totalDown, long totalUp, int connections, bool pending = false);
        void UpdateStatusWithIndicator(bool active, string status, string node, double down, double up, long totalDown, long totalUp, int connections, bool pending, EntryIndicator? indicator);
        void SetBusy(bool value, string message);
        void RecordEvent(SessionEvent kind);
        bool TryShowFeedback(string message, ToolTipIcon kind);
        void ShowDashboard();
        IEnumerable<string> FavoriteNodes();
    }
}
