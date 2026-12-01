// Copyright (c) 2026 Rinko
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;

namespace CodexProxyManager
{
    internal static class WebUiResources
    {
        internal const string Origin = "https://app.codexproxy.local/";
        internal const string Csp = "default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self' data:; font-src 'self' data:; connect-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none';";
        internal const string Prefix = "CodexProxyManager.webui.";
        internal const string SecurityHeaders = "Content-Security-Policy: " + Csp +
            "\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\nCache-Control: no-store\r\n";

        internal static bool IsDocument(string url)
        {
            return String.Equals(url, Origin, StringComparison.Ordinal) ||
                String.Equals(url, Origin + "index.html", StringComparison.Ordinal);
        }

        internal static Stream Open(string url, out string mime)
        {
            mime = "text/plain";
            if (url == null || url.Length > 256 || !url.StartsWith(Origin, StringComparison.Ordinal)) return null;
            string name = url.Substring(Origin.Length);
            if (name.Length == 0) name = "index.html";
            // Check the unnormalized string before Uri or any unescaping is involved.
            if (!Regex.IsMatch(name, @"\A(?:[a-z0-9-]+/)*[a-z0-9-]+\.(?:html|css|js)\z", RegexOptions.CultureInvariant)) return null;
            string extension = Path.GetExtension(name);
            mime = extension == ".html" ? "text/html; charset=utf-8" :
                extension == ".css" ? "text/css; charset=utf-8" : "text/javascript; charset=utf-8";
            return typeof(WebUiResources).Assembly.GetManifestResourceStream(Prefix + name);
        }
    }
}
