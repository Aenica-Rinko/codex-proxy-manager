// Copyright (c) 2026 Rinko
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace CodexProxyManager
{
    internal sealed class ProfileDraft
    {
        internal string Name, Kind, Value, Host, Protocol, Username, Password, Controller, Secret, Group;
        internal int Port;
        internal LocalImportPreview Preview;
    }

    internal sealed class ProfileService
    {
        private readonly string project, root, settingsPath;
        internal ProfileService(string project, string root)
        { this.project = project; this.root = root; settingsPath = Path.Combine(root, "settings.json"); }

        internal ManagerSettings Read(bool allowDefault = false)
        {
            if (!PrivacyLog.SafePath(settingsPath)) throw new InvalidDataException();
            if (!allowDefault || File.Exists(settingsPath)) return StartupConfiguration.ReadSettings(settingsPath);
            return new ManagerSettings { SchemaVersion = 1, ActiveProfileId = "", MixedPort = 17890,
                ControllerPort = 19090, ControllerSecret = Guid.NewGuid().ToString("N"), Profiles = new List<ProxyProfileDefinition>() };
        }
        internal void Save(ManagerSettings settings) { StartupConfiguration.WriteSettings(settingsPath, settings); }

        internal void Change(Action<ManagerSettings> change, Action<ManagerSettings> preflight)
        {
            ManagerSettings value = Read();
            change(value);
            if (preflight != null) preflight(value);
            Save(value);
        }
        internal static void Activate(ManagerSettings value, string id)
        {
            if (!value.Profiles.Exists(item => item.Id == id)) throw new InvalidDataException();
            value.ActiveProfileId = id;
            FollowActiveProfile(value);
        }
        internal static void FollowActiveProfile(ManagerSettings value)
        {
            ApplicationConfiguration.Normalize(value);
            value.Applications.Find(app => app.Id == value.ActiveApplicationId).ProfileId = null;
        }
        internal static void Delete(ManagerSettings value, string id)
        {
            if (value.Profiles.Count <= 1 || value.Profiles.RemoveAll(p => p.Id == id) != 1) throw new InvalidDataException();
            if (value.ActiveProfileId == id) value.ActiveProfileId = value.Profiles[0].Id;
            foreach (var app in value.Applications) if (app.ProfileId == id) app.ProfileId = null;
        }
        internal LocalImportPreview Analyze(string filename)
        { return LocalFileImport.Analyze(filename, snapshot => LocalFileImport.ValidateWithCore(project, root, snapshot)); }

        internal static bool ProbePort(string host, int port)
        {
            IPAddress address;
            if (String.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)) address = IPAddress.Loopback;
            else if (!IPAddress.TryParse(host, out address) || !IPAddress.IsLoopback(address)) throw new InvalidDataException("只能检查本地回环地址。");
            using (var tcp = new TcpClient(address.AddressFamily))
            {
                try
                {
                    IAsyncResult pending = tcp.BeginConnect(address, port, null, null);
                    using (pending.AsyncWaitHandle)
                    {
                        if (!pending.AsyncWaitHandle.WaitOne(1800)) return false;
                        tcp.EndConnect(pending);
                        return true;
                    }
                }
                catch { return false; }
            }
        }
        internal static int ProbeController(string address, string secret)
        {
            string url = StartupConfiguration.NormalizeControllerUrl(address);
            if (String.IsNullOrWhiteSpace(url)) throw new InvalidDataException();
            return ControllerProbe.Check(url, secret, 2500);
        }

        internal ProxyProfileDefinition Add(ManagerSettings value, ProfileDraft draft, Action<ManagerSettings> commit)
        {
            string name = (draft.Name ?? "").Trim();
            if (name.Length == 0 || name.Length > 120) throw new InvalidDataException("请填写有效的档案名称（最多 120 字）。");
            string id = "profile-" + Guid.NewGuid().ToString("N");
            string relative = Path.Combine("profiles", id, "config.yaml");
            string path = StartupConfiguration.ResolveUserPath(root, relative);
            string yaml = null, group = "Codex Proxy", controller = "", secret = "";
            ImportedLocalProfile staged = new ImportedLocalProfile { ConfigPath = path, ProfileDirectory = Path.GetDirectoryName(path) };
            try
            {
                switch (draft.Kind)
                {
                    case "subscription":
                        Uri uri;
                        if (!Uri.TryCreate(draft.Value, UriKind.Absolute, out uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
                            throw new InvalidDataException("请输入有效的 HTTP 或 HTTPS 订阅地址。");
                        yaml = ProviderConfigFactory.BuildHttpProvider(draft.Value, id, value.MixedPort);
                        break;
                    case "share-links":
                        if (!LooksLikeShareContent(draft.Value)) throw new InvalidDataException("分享链接或 Base64 内容无效。");
                        if (Encoding.UTF8.GetByteCount(draft.Value) > LocalFileImport.MaximumBytes) throw new InvalidDataException("分享内容超过 10 MiB。");
                        staged.ProviderPath = StartupConfiguration.ResolveUserPath(root, Path.Combine("core-data", "providers", id + ".txt"));
                        Directory.CreateDirectory(Path.GetDirectoryName(staged.ProviderPath));
                        LocalFileImport.CreateFile(staged.ProviderPath, draft.Value + Environment.NewLine, delegate { staged.ProviderCreated = true; });
                        yaml = ProviderConfigFactory.BuildFileProvider(id, value.MixedPort);
                        break;
                    case "local-upstream":
                    case "external-mihomo":
                        if (draft.Port == value.MixedPort || draft.Port == value.ControllerPort)
                            throw new InvalidDataException("上游端口不能与管理器本地端口相同。");
                        bool external = draft.Kind == "external-mihomo";
                        if (!external && draft.Protocol != "http" && draft.Protocol != "socks5") throw new InvalidDataException();
                        yaml = MihomoConfigFactory.BuildLocalUpstream(external ? "http" : draft.Protocol,
                            draft.Host, draft.Port, external ? "" : draft.Username, external ? "" : draft.Password, value.MixedPort);
                        if (external)
                        {
                            group = draft.Group; controller = StartupConfiguration.NormalizeControllerUrl(draft.Controller);
                            secret = draft.Secret;
                        }
                        break;
                    case "local-file":
                        if (draft.Preview == null) throw new InvalidDataException("请先预览本地文件。");
                        staged = LocalFileImport.SavePreview(root, draft.Preview, value.MixedPort);
                        id = staged.Id; relative = staged.RelativeConfig; group = staged.EntryGroup;
                        break;
                    default: throw new InvalidDataException("未知来源。");
                }

                if (yaml != null)
                {
                    if (Directory.Exists(staged.ProfileDirectory)) throw new IOException("档案目录已存在，未覆盖。");
                    Directory.CreateDirectory(staged.ProfileDirectory);
                    staged.ProfileDirectoryCreated = true;
                    LocalFileImport.CreateFile(path, yaml, delegate { staged.ConfigCreated = true; });
                }
                var profile = new ProxyProfileDefinition { Id = id, Name = name, Kind = draft.Kind,
                    ConfigFile = relative, ProxyGroupName = group, NodeControllerUrl = controller, NodeControllerSecret = secret };
                value.Profiles.Add(profile);
                Activate(value, id);
                commit(value);
                staged.Committed = true;
                return profile;
            }
            finally { staged.Dispose(); }
        }

        private static bool LooksLikeShareContent(string input)
        {
            if (String.IsNullOrWhiteSpace(input)) return false;
            if (input.Contains("://")) return true;
            string compact = new string(input.Where(c => !Char.IsWhiteSpace(c)).ToArray());
            return compact.Length >= 24 && compact.Length % 4 == 0 &&
                compact.All(c => Char.IsLetterOrDigit(c) || "+/=-_".IndexOf(c) >= 0);
        }
    }
}
