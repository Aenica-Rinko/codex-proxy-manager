using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using YamlDotNet.RepresentationModel;

namespace CodexProxyManager
{
    public sealed class ManagedApplication
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Executable { get; set; }
        public string LaunchMode { get; set; }
        public string ProfileId { get; set; }
        public bool? Enabled { get; set; }
        // Missing in old settings: request the WebRTC restriction on the next launch.
        public bool? LimitWebRtc { get; set; }
        public bool RestrictBrowserDns { get; set; }
        public bool DisableQuic { get; set; }
        public bool IncludeAppDirectoryChildren { get; set; }
        public List<string> ExtraProcessNames { get; set; }
        public ManagedApplication() { ExtraProcessNames = new List<string>(); }
        public override string ToString() { return Name; }
    }

    // These fixed strings are safe to return to either editor; never include a path or input.
    internal sealed class ApplicationScopeException : ArgumentException
    {
        internal ApplicationScopeException(bool directory) : base(directory ?
            "子进程代理要求程序位于安全、独立的安装子目录。不能选择盘符根、系统／共享根、链接或无法安全识别的路径。" :
            "附加子进程最多 16 个不同的 EXE 文件名。只允许文字、数字、下划线、点、空格和连字符，禁止 Mihomo 和管理器自身。") { }
    }

    internal static class ApplicationConfiguration
    {
        internal const int ExtraProcessTextLimit = 4096;
        internal const string InAppMode = "in-app";
        internal const string AppIsolation = "app-isolation";
        internal const string SystemProxy = "system-proxy";

        internal static string ValidateProxyMode(string mode)
        {
            if (mode == AppIsolation || mode == SystemProxy) return mode;
            throw new InvalidDataException("请选择有效的代理工作模式。");
        }

        internal static bool UsesInAppProxy(ManagedApplication app)
        { return app != null && app.Id != "codex" && app.LaunchMode == InAppMode; }
        private static readonly Regex ProcessName = new Regex(@"\A[\p{L}\p{N}_. -]+\.exe\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex LegacyProxyRule = new Regex(@"\APROCESS-NAME,(ChatGPT\.exe|codex\.exe),([^,\r\n]+)\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex LegacyChinaRule = new Regex(@"\AAND,\(\(PROCESS-NAME,(ChatGPT\.exe|codex\.exe)\),\((GEOSITE,cn|GEOIP,CN)\)\),DIRECT\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly string[] ProtectedNames = { "mihomo.exe", "CodexProxyManager.exe" };
        private static readonly HashSet<string> SharedRoots = new HashSet<string>(new[] {
            "Windows", "System32", "SysWOW64", "WinSxS", "Program Files", "Program Files (x86)",
            "ProgramData", "Users", "Documents and Settings", "Common Files", "WindowsApps", "AppData",
            "Local", "LocalLow", "Roaming", "Programs", "Packages", "Microsoft", "Temp", "Tmp",
            "Desktop", "Downloads", "Documents", "Public", "Default", "Default User", "All Users",
            "OneDrive", "System Volume Information", "$Recycle.Bin"
        }, StringComparer.OrdinalIgnoreCase);

        internal static ManagedApplication DefaultApplication()
        {
            return new ManagedApplication { Id = "codex", Name = "Codex", LaunchMode = "chromium" };
        }

        internal static void Normalize(ManagerSettings settings)
        {
            if (settings == null) throw new InvalidDataException("设置文件无效。");
            var profileIds = new HashSet<string>(StringComparer.Ordinal);
            if (settings.Profiles != null)
                foreach (ProxyProfileDefinition profile in settings.Profiles)
                    if (profile == null || String.IsNullOrWhiteSpace(profile.Id) || !profileIds.Add(profile.Id))
                        throw new InvalidDataException("代理档案标识为空或重复；请修复设置，原文件未修改。");
            if (settings.Applications == null) settings.Applications = new List<ManagedApplication>();
            var applicationIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (ManagedApplication app in settings.Applications)
                if (app != null && (String.IsNullOrWhiteSpace(app.Id) || !applicationIds.Add(app.Id)))
                    throw new InvalidDataException("应用标识为空或重复；请修复设置，原文件未修改。");
            if (!settings.Applications.Exists(delegate(ManagedApplication app) { return app != null && app.Id == "codex"; }))
                settings.Applications.Insert(0, DefaultApplication());
            settings.Applications.RemoveAll(delegate(ManagedApplication app) { return app == null; });
            if (!settings.Applications.Exists(delegate(ManagedApplication app) { return app.Id == settings.ActiveApplicationId; }))
                settings.ActiveApplicationId = "codex";
            bool migrateEnabled = settings.Applications.All(app => !app.Enabled.HasValue);
            bool migrateMode = settings.ProxyMode == null;
            if (migrateMode) settings.ProxyMode = AppIsolation;
            ValidateProxyMode(settings.ProxyMode);
            foreach (ManagedApplication app in settings.Applications)
            {
                if (app.Id == "codex")
                {
                    app.Name = "Codex"; app.LaunchMode = "chromium"; app.Executable = null;
                    app.IncludeAppDirectoryChildren = false; app.ExtraProcessNames = new List<string>();
                }
                else app.ExtraProcessNames = NormalizeExtraProcessNames(app.ExtraProcessNames);
                if (!String.IsNullOrEmpty(app.ProfileId) && settings.Profiles != null &&
                    !settings.Profiles.Exists(delegate(ProxyProfileDefinition profile) { return profile.Id == app.ProfileId; }))
                    app.ProfileId = null;
                if (migrateEnabled) app.Enabled = app.Id == settings.ActiveApplicationId;
                if (migrateMode && app.Id == settings.ActiveApplicationId && !String.IsNullOrEmpty(app.ProfileId))
                    settings.ActiveProfileId = app.ProfileId; // Preserve the old effective profile during migration.
            }
        }

        internal static void Validate(ManagedApplication app)
        {
            if (app == null || String.IsNullOrWhiteSpace(app.Name)) throw new InvalidDataException("请填写应用名称。");
            if (app.Id == "codex") { app.LaunchMode = "chromium"; return; }
            if (app.LaunchMode != "chromium" && app.LaunchMode != "environment" && !UsesInAppProxy(app))
                throw new InvalidDataException("请选择代理启动方式。");
            if (String.IsNullOrWhiteSpace(app.Executable) || !Path.IsPathRooted(app.Executable) || !File.Exists(app.Executable))
                throw new InvalidDataException("请选择已安装应用的 EXE 文件。");
            string name = Path.GetFileName(app.Executable);
            if (!ProcessName.IsMatch(name) || IsProtected(name))
                throw new InvalidDataException("程序名须以 .exe 结尾，且不能包含逗号、引号或括号等规则字符。");
            app.ExtraProcessNames = NormalizeExtraProcessNames(app.ExtraProcessNames);
            if ((app.IncludeAppDirectoryChildren || app.ExtraProcessNames.Count != 0) && !CanScopeDirectory(app.Executable))
                throw new ApplicationScopeException(true);
        }

        private static bool IsProtected(string value)
        { return ProtectedNames.Contains(value, StringComparer.OrdinalIgnoreCase); }

        internal static List<string> ParseExtraProcessNames(string text)
        {
            if (text != null && text.Length > ExtraProcessTextLimit) throw new ApplicationScopeException(false);
            return NormalizeExtraProcessNames((text ?? "").Split(new[] { ',', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(name => name.Trim(' ', '\t')).Where(name => name.Length != 0));
        }

        private static List<string> NormalizeExtraProcessNames(IEnumerable<string> source)
        {
            var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var names = new List<string>();
            if (source == null) return names;
            foreach (string value in source)
            {
                if (value == null || value.Any(Char.IsControl)) throw new ApplicationScopeException(false);
                string name = value.Trim(' ');
                if (name.Length > 128 || !ProcessName.IsMatch(name) || IsProtected(name)) throw new ApplicationScopeException(false);
                if (!unique.Add(name)) continue;
                if (names.Count == 16) throw new ApplicationScopeException(false);
                names.Add(name);
            }
            return names;
        }

        internal static bool CanScopeDirectory(string executable)
        {
            try
            {
                if (!IsRulePath(executable) || !Regex.IsMatch(executable, @"\A[A-Za-z]:[\\/]")) return false;
                string full = Path.GetFullPath(executable);
                string directory = Path.GetDirectoryName(full);
                if (String.IsNullOrEmpty(directory) || directory == Path.GetPathRoot(full) ||
                    !PrivacyLog.SafePath(full) || !Directory.Exists(directory)) return false;
                string[] parts = directory.Substring(Path.GetPathRoot(full).Length).Split('\\');
                // Don't accept short-name aliases, dot segments, or unusual trailing dots/spaces.
                string[] inputParts = executable.Substring(3).Split(new[] { '\\', '/' });
                if (inputParts.Any(p => p.Length == 0 || p.EndsWith(".", StringComparison.Ordinal) ||
                    p.EndsWith(" ", StringComparison.Ordinal) || p.Contains("~"))) return false;
                string leaf = parts[parts.Length - 1];
                if (SharedRoots.Contains(leaf) || leaf.StartsWith("OneDrive - ", StringComparison.OrdinalIgnoreCase)) return false;
                if (parts.Length == 2 && (Equal(parts[0], "Users") || Equal(parts[0], "Documents and Settings"))) return false;
                if (parts.Any(p => Equal(p, "Windows") || Equal(p, "System32") || Equal(p, "SysWOW64") ||
                    Equal(p, "WinSxS") || Equal(p, "WindowsApps") || Equal(p, "Common Files"))) return false;
                foreach (Environment.SpecialFolder folder in new[] { Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.DesktopDirectory,
                    Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData,
                    Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.CommonDesktopDirectory,
                    Environment.SpecialFolder.CommonDocuments, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
                {
                    string shared = Environment.GetFolderPath(folder);
                    if (!String.IsNullOrEmpty(shared) && Equal(directory, shared.TrimEnd('\\'))) return false;
                }
                string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\');
                return !Equal(directory, Path.GetTempPath().TrimEnd('\\')) && (windows.Length == 0 ||
                    (!Equal(directory, windows) && !directory.StartsWith(windows + "\\", StringComparison.OrdinalIgnoreCase)));
            }
            catch (Exception) { return false; }
        }

        private static bool Equal(string a, string b) { return String.Equals(a, b, StringComparison.OrdinalIgnoreCase); }

        private static bool IsRulePath(string path)
        {
            return !String.IsNullOrEmpty(path) && path.Length <= 1024 && !path.StartsWith(@"\\?\", StringComparison.Ordinal) &&
                !path.StartsWith(@"\\.\", StringComparison.Ordinal) && !path.Any(c => Char.IsControl(c) || Char.IsSurrogate(c) ||
                    Char.GetUnicodeCategory(c) == UnicodeCategory.Format || c == '\u2028' || c == '\u2029') &&
                path.IndexOfAny(new[] { '<', '>', '"', '|', '?', '*' }) < 0 && path.IndexOf(':', Math.Min(2, path.Length)) < 0;
        }

        internal static string ResolveExecutable(ManagedApplication app)
        {
            Validate(app);
            return app.Id == "codex" ? ProcessProxyLauncher.FindCodexExecutable() : Path.GetFullPath(app.Executable);
        }

        internal static ProxyProfileDefinition ResolveProfile(ManagerSettings settings, ManagedApplication app)
        {
            string id = String.IsNullOrEmpty(app.ProfileId) ? settings.ActiveProfileId : app.ProfileId;
            ProxyProfileDefinition profile = settings.Profiles.Find(delegate(ProxyProfileDefinition item) { return item.Id == id; });
            if (profile == null) throw new InvalidDataException("所选应用没有可用的代理档案。");
            return profile;
        }

        internal static string BuildSessionConfig(string yaml, ManagedApplication app)
        {
            if (app == null || app.Id == "codex") return yaml;
            Validate(app);
            string full = Path.GetFullPath(app.Executable);
            if (!IsRulePath(app.Executable) || !IsRulePath(full)) throw new ApplicationScopeException(true);
            var doc = new YamlStream();
            using (var input = new StringReader(yaml)) doc.Load(input);
            var root = doc.Documents.Count == 1 ? doc.Documents[0].RootNode as YamlMappingNode : null;
            YamlNode rulesNode;
            var rules = root != null && root.Children.TryGetValue(new YamlScalarNode("rules"), out rulesNode)
                ? rulesNode as YamlSequenceNode : null;
            if (rules == null || rules.Children.Count == 0) throw MissingRules();
            var terminal = rules.Children[rules.Children.Count - 1] as YamlScalarNode;
            if (terminal == null || !Equal(terminal.Value, "MATCH,DIRECT")) throw MissingRules();

            string[] lines = Regex.Split(yaml, "(?<=\n)");
            var managed = new SortedSet<int>();
            string target = null;
            foreach (YamlNode rule in rules.Children)
            {
                var scalar = rule as YamlScalarNode;
                if (scalar == null || scalar.Value == null) throw MissingRules();
                Match proxy = LegacyProxyRule.Match(scalar.Value);
                if (!proxy.Success && !LegacyChinaRule.IsMatch(scalar.Value)) continue;
                if (proxy.Success)
                {
                    string next = proxy.Groups[2].Value;
                    if (target != null && !String.Equals(next, target, StringComparison.Ordinal)) throw MissingRules();
                    target = next;
                }
                int start = checked((int)scalar.Start.Line - 1);
                if (scalar.End.Line != scalar.Start.Line || start < 0 || start >= lines.Length ||
                    !Regex.IsMatch(lines[start], @"\A[ ]*-[ \t]+") || !managed.Add(start)) throw MissingRules();
            }
            if (target == null || managed.Count == 0) throw MissingRules();

            var replacement = new List<string>();
            if (app.IncludeAppDirectoryChildren)
                foreach (string protectedName in ProtectedNames) replacement.Add("PROCESS-NAME," + protectedName + ",DIRECT");
            AppendApplicationRules(replacement, target, app, full);

            // Only rewrite recognized YAML scalars; preserve the untouched text (including comments and node topology).
            return RewriteRuleLines(lines, managed, replacement);
        }

        internal static string BuildSessionConfig(string yaml, IList<ManagedApplication> applications, string proxyMode)
        {
            ValidateProxyMode(proxyMode);
            var enabled = (applications ?? new List<ManagedApplication>()).Where(app => app != null && app.Enabled == true).ToArray();
            if (proxyMode == AppIsolation && enabled.Length == 0)
                throw new InvalidOperationException("应用隔离模式至少需要启用一个应用。请在“管理应用”中勾选后重试。");
            var doc = new YamlStream();
            using (var input = new StringReader(yaml)) doc.Load(input);
            var root = doc.Documents.Count == 1 ? doc.Documents[0].RootNode as YamlMappingNode : null;
            YamlNode rulesNode;
            var rules = root != null && root.Children.TryGetValue(new YamlScalarNode("rules"), out rulesNode)
                ? rulesNode as YamlSequenceNode : null;
            if (rules == null || rules.Children.Count == 0 || !Equal((rules.Children.Last() as YamlScalarNode ?? new YamlScalarNode("")).Value, "MATCH,DIRECT"))
                throw MissingRules();
            string[] lines = Regex.Split(yaml, "(?<=\n)");
            var allRules = new SortedSet<int>();
            var local = new List<string>();
            string target = null;
            foreach (YamlNode node in rules.Children)
            {
                var scalar = node as YamlScalarNode;
                if (scalar == null || scalar.Value == null) throw MissingRules();
                int start = checked((int)scalar.Start.Line - 1);
                if (scalar.End.Line != scalar.Start.Line || start < 0 || start >= lines.Length ||
                    !Regex.IsMatch(lines[start], @"\A[ ]*-[ \t]+") || !allRules.Add(start)) throw MissingRules();
                Match proxy = LegacyProxyRule.Match(scalar.Value);
                if (proxy.Success)
                {
                    string next = proxy.Groups[2].Value;
                    if (next.Any(Char.IsControl) || next.Trim().Length == 0 ||
                        (target != null && !String.Equals(target, next, StringComparison.Ordinal))) throw MissingRules();
                    target = next;
                }
                if (StandardLocalRule(scalar.Value)) local.Add(scalar.Value);
            }
            if (target == null) throw MissingRules();
            var output = new List<string>();
            foreach (string protectedName in ProtectedNames) output.Add("PROCESS-NAME," + protectedName + ",DIRECT");
            output.AddRange(local);
            if (proxyMode == SystemProxy)
            {
                output.Add("GEOSITE,cn,DIRECT");
                output.Add("GEOIP,CN,DIRECT");
            }
            else
            {
                foreach (ManagedApplication app in enabled)
                {
                    Validate(app);
                    if (app.Id == "codex")
                    {
                        AppendScopedRules(output, target, "PROCESS-NAME,ChatGPT.exe");
                        AppendScopedRules(output, target, "PROCESS-NAME,codex.exe");
                    }
                    else
                    {
                        string full = Path.GetFullPath(app.Executable);
                        if (!IsRulePath(app.Executable) || !IsRulePath(full) || !PrivacyLog.SafePath(full))
                            throw new ApplicationScopeException(true);
                        AppendApplicationRules(output, target, app, full);
                    }
                }
            }
            output.Add("MATCH," + (proxyMode == SystemProxy ? target : "DIRECT"));
            string result = RewriteRuleLines(lines, allRules, output.Distinct(StringComparer.OrdinalIgnoreCase));
            var verified = new YamlStream();
            using (var input = new StringReader(result)) verified.Load(input);
            return result;
        }

        private static bool StandardLocalRule(string rule)
        {
            return Equal(rule, "IP-CIDR,127.0.0.0/8,DIRECT,no-resolve") ||
                Equal(rule, "IP-CIDR,10.0.0.0/8,DIRECT,no-resolve") ||
                Equal(rule, "IP-CIDR,172.16.0.0/12,DIRECT,no-resolve") ||
                Equal(rule, "IP-CIDR,192.168.0.0/16,DIRECT,no-resolve") ||
                Equal(rule, "IP-CIDR6,::1/128,DIRECT,no-resolve");
        }

        internal static void ValidateCoreIsolation(string yaml, int port)
        {
            var stream = new YamlStream();
            using (var reader = new StringReader(yaml)) stream.Load(reader);
            var map = (YamlMappingNode)stream.Documents[0].RootNode;
            if (!Equal(YamlValue(map, "mode"), "rule") || !Equal(YamlValue(map, "allow-lan"), "false") ||
                !Equal(YamlValue(map, "find-process-mode"), "strict") ||
                YamlValue(map, "mixed-port") != port.ToString(CultureInfo.InvariantCulture)) throw UnsafeCore();
            string bind = YamlValue(map, "bind-address");
            if (!String.IsNullOrEmpty(bind) && bind != "127.0.0.1") throw UnsafeCore();
            foreach (string key in new[] { "port", "socks-port", "redir-port", "tproxy-port", "external-controller-tls",
                "external-controller-unix", "external-controller-pipe", "external-controller", "routing-mark", "interface-name" })
            {
                string value = YamlValue(map, key);
                if (!String.IsNullOrEmpty(value) && value != "0") throw UnsafeCore();
            }
            foreach (string key in new[] { "dns", "tun", "iptables" })
            {
                YamlNode node;
                if (map.Children.TryGetValue(new YamlScalarNode(key), out node) &&
                    (!(node is YamlMappingNode) || ((YamlMappingNode)node).Children.ContainsKey(new YamlScalarNode("<<")) ||
                    !Equal(YamlValue((YamlMappingNode)node, "enable") ?? "false", "false")))
                    throw UnsafeCore();
            }
            foreach (string key in new[] { "listeners", "inbounds", "tunnels", "<<" })
                if (map.Children.ContainsKey(new YamlScalarNode(key))) throw UnsafeCore();
        }

        private static string YamlValue(YamlMappingNode map, string key)
        {
            YamlNode node;
            if (!map.Children.TryGetValue(new YamlScalarNode(key), out node)) return null;
            var scalar = node as YamlScalarNode;
            if (scalar == null) throw UnsafeCore();
            return scalar.Value;
        }

        private static InvalidDataException UnsafeCore()
        { return new InvalidDataException("代理档案包含非预期监听器或系统网络功能，请用管理器重新生成档案。"); }

        private static void AppendApplicationRules(List<string> replacement, string target, ManagedApplication app, string full)
        {
            string main = Path.GetFileName(full);
            string directory = Path.GetDirectoryName(full).TrimEnd('\\') + "\\";
            string pathPredicate = "PROCESS-PATH-REGEX,(?i)^" + RegexLiteral(directory) + @".*\.exe$";
            AppendScopedRules(replacement, target, "PROCESS-NAME," + main, "PROCESS-PATH-REGEX,(?i)^" + RegexLiteral(full) + "$");
            foreach (string name in app.ExtraProcessNames)
                if (!Equal(name, main)) AppendScopedRules(replacement, target, "PROCESS-NAME," + name, pathPredicate);
            if (app.IncludeAppDirectoryChildren) AppendScopedRules(replacement, target, pathPredicate);
        }

        private static string RewriteRuleLines(string[] lines, SortedSet<int> managed, IEnumerable<string> replacement)
        {
            string prefix = Regex.Match(lines[managed.Min], @"\A[ ]*-[ \t]+").Value;
            string newline = lines[managed.Min].EndsWith("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
            var result = new StringBuilder();
            for (int i = 0; i < lines.Length; i++)
            {
                if (i == managed.Min)
                    foreach (string rule in replacement) result.Append(prefix).Append('\'').Append(rule.Replace("'", "''")).Append('\'').Append(newline);
                if (!managed.Contains(i)) result.Append(lines[i]);
            }
            return result.ToString();
        }

        private static InvalidDataException MissingRules()
        { return new InvalidDataException("此档案缺少标准应用分流规则或末尾直连兜底，请在管理器中重新创建档案。"); }

        private static void AppendScopedRules(List<string> rules, string target, params string[] predicates)
        {
            string body = "(" + String.Join("),(", predicates) + ")";
            rules.Add("AND,(" + body + ",(GEOSITE,cn)),DIRECT");
            rules.Add("AND,(" + body + ",(GEOIP,CN)),DIRECT");
            rules.Add(predicates.Length == 1 ? predicates[0] + "," + target : "AND,(" + body + ")," + target);
        }

        private static string RegexLiteral(string path)
        {
            // Encode literal metacharacters and Mihomo separators without inserting raw commas/parentheses.
            var safe = new StringBuilder();
            foreach (char value in path)
                if (@"\.^$|?*+[](){},".IndexOf(value) >= 0)
                    safe.Append(@"\x").Append(((int)value).ToString("X2", CultureInfo.InvariantCulture));
                else safe.Append(value);
            return safe.ToString();
        }

        internal static bool IsRunning(ManagedApplication app)
        {
            if (app == null || app.Id == "codex")
                return HasProcess("ChatGPT") || HasProcess("codex");
            string executable = Path.GetFullPath(app.Executable);
            Process[] processes = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(executable));
            try
            {
                foreach (Process process in processes)
                {
                    try
                    {
                        if (String.Equals(process.MainModule.FileName, executable, StringComparison.OrdinalIgnoreCase)) return true;
                    }
                    // If access is denied, conservatively keep the session alive / avoid relaunching.
                    catch { return true; }
                }
            }
            finally { foreach (Process process in processes) process.Dispose(); }
            return false;
        }

        private static bool HasProcess(string name)
        {
            Process[] processes = Process.GetProcessesByName(name);
            foreach (Process process in processes) process.Dispose();
            return processes.Length > 0;
        }
    }
}
