// Copyright (c) 2026 Rinko
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace CodexProxyManager
{
    internal sealed class SystemProxySnapshot
    {
        internal int? Enabled;
        internal string Server, Pac;
        internal bool Matches(SystemProxySnapshot other)
        {
            return Enabled == other.Enabled && String.Equals(Server, other.Server, StringComparison.Ordinal) &&
                String.Equals(Pac, other.Pac, StringComparison.Ordinal);
        }
    }

    internal interface ISystemProxyAdapter
    {
        SystemProxySnapshot Read();
        void SetServer(string value);
        void SetPac(string value);
        void SetEnabled(int? value);
        void Refresh();
    }

    internal sealed class WindowsSystemProxyAdapter : ISystemProxyAdapter
    {
        public SystemProxySnapshot Read()
        {
            using (var key = Open(false))
            {
                var enabled = ReadValue(key, "ProxyEnable", RegistryValueKind.DWord);
                return new SystemProxySnapshot { Enabled = enabled == null ? (int?)null : (int)enabled,
                    Server = (string)ReadValue(key, "ProxyServer", RegistryValueKind.String),
                    Pac = (string)ReadValue(key, "AutoConfigURL", RegistryValueKind.String) };
            }
        }

        private static RegistryKey Open(bool writable)
        {
            var key = Registry.CurrentUser.OpenSubKey(Program.InternetSettings, writable);
            if (key == null) throw new IOException("无法打开 Windows 代理设置。");
            return key;
        }
        private static object ReadValue(RegistryKey key, string name, RegistryValueKind kind)
        {
            object value = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (value != null && key.GetValueKind(name) != kind)
                throw new IOException("系统代理设置包含不支持的注册表类型，未更改。");
            return value;
        }
        private static void Write(string name, object value, RegistryValueKind kind)
        {
            using (var key = Open(true))
            {
                if (value == null) key.DeleteValue(name, false);
                else key.SetValue(name, value, kind);
            }
        }
        public void SetServer(string value) { Write("ProxyServer", value, RegistryValueKind.String); }
        public void SetPac(string value) { Write("AutoConfigURL", value, RegistryValueKind.String); }
        public void SetEnabled(int? value) { Write("ProxyEnable", value, RegistryValueKind.DWord); }
        public void Refresh() { NativeMethods.RefreshInternetSettings(); }
    }

    internal static class SystemProxyLease
    {
        internal static bool SafeEndpoint(string value)
        {
            const string prefix = "127.0.0.1:";
            int port;
            return value != null && value.StartsWith(prefix, StringComparison.Ordinal) &&
                Int32.TryParse(value.Substring(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out port) &&
                port >= 1024 && port <= 65535 && value == prefix + port.ToString(CultureInfo.InvariantCulture);
        }

        internal static void Apply(ISystemProxyAdapter adapter, ProxyState state, string endpoint, Action persist)
        {
            if (!SafeEndpoint(endpoint)) throw new InvalidDataException("系统代理入口无效。");
            var previous = adapter.Read();
            // An externally managed identical endpoint is not evidence of ownership.
            if (String.Equals(previous.Server, endpoint, StringComparison.Ordinal))
                throw new IOException("Windows 代理已引用相同入口，无法安全接管；请先检查系统设置。");
            state.NetworkMode = "system";
            state.ManagedProxyServer = endpoint;
            state.ProxyEnableMissing = !previous.Enabled.HasValue;
            state.ProxyEnable = previous.Enabled.GetValueOrDefault();
            state.HasProxyServer = previous.Server != null;
            state.ProxyServer = previous.Server;
            state.HasAutoConfigURL = previous.Pac != null;
            state.AutoConfigURL = previous.Pac;
            persist();
            if (!previous.Matches(adapter.Read()))
            {
                state.NetworkMode = "process";
                state.ManagedProxyServer = null;
                persist();
                throw new IOException("Windows 代理设置在启动时已变化，未接管。");
            }
            adapter.SetServer(endpoint); // Ownership marker first, so an interrupted write can be restored.
            adapter.SetPac(null);
            adapter.SetEnabled(1);
            state.SystemProxyApplied = true;
            persist();
            adapter.Refresh();
        }

        internal static bool Restore(ISystemProxyAdapter adapter, ProxyState state, string endpoint, Action persist)
        {
            if (!SafeEndpoint(endpoint)) throw new InvalidDataException("会话记录中的系统代理入口无效。");
            var previous = new SystemProxySnapshot { Enabled = state.ProxyEnableMissing ? (int?)null : state.ProxyEnable,
                Server = state.HasProxyServer ? state.ProxyServer ?? "" : null,
                Pac = state.HasAutoConfigURL ? state.AutoConfigURL ?? "" : null };
            var current = adapter.Read();
            if (!String.Equals(current.Server, endpoint, StringComparison.Ordinal))
            {
                // The last registry write may have succeeded while the WinINet refresh failed.
                if (!state.SystemProxyRestoreStarted || !previous.Matches(current)) return false;
                adapter.Refresh();
                return true;
            }
            bool interrupted = !state.SystemProxyApplied || state.SystemProxyRestoreStarted;
            if ((current.Enabled != 1 && (!interrupted || current.Enabled != previous.Enabled)) ||
                (current.Pac != null && (!interrupted || !String.Equals(current.Pac, previous.Pac, StringComparison.Ordinal))))
                return false; // Do not overwrite an external change to another managed value.

            state.SystemProxyRestoreStarted = true;
            persist();
            adapter.SetPac(previous.Pac);
            adapter.SetEnabled(previous.Enabled);
            adapter.SetServer(previous.Server); // Remove the ownership marker last.
            adapter.Refresh();
            return true;
        }
    }

    // Serialize state ownership and registry writes between the manager and its watchdog.
    internal static class SessionRecoveryLock
    {
        internal static void Run(string path, Action action)
        {
            string identity = Path.GetFullPath(path).ToUpperInvariant();
            string name;
            using (var hash = SHA256.Create())
                name = @"Global\CodexProxyState-" + BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(identity))).Replace("-", "");
            using (var mutex = new Mutex(false, name))
            {
                bool acquired;
                try { acquired = mutex.WaitOne(45000); }
                catch (AbandonedMutexException) { acquired = true; }
                if (!acquired) throw new IOException("会话清理正在进行，请重试。");
                try { action(); }
                finally { mutex.ReleaseMutex(); }
            }
        }
    }
}
