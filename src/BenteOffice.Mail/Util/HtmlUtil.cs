using System;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace BenteOffice.Mail.Util
{
    internal static class HtmlUtil
    {
        private static readonly Regex ScriptRx = new Regex(@"<script\b[^>]*>.*?</script\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
        private static readonly Regex ObjectRx = new Regex(@"<(object|embed|applet|iframe|frame|frameset)\b[^>]*>(.*?</\1\s*>)?", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
        private static readonly Regex EventAttrRx = new Regex(@"\s+on[a-z]+\s*=\s*(""[^""]*""|'[^']*'|[^\s>]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex JsUrlRx = new Regex(@"(href|src)\s*=\s*([""']?)\s*(javascript|vbscript):[^""'>\s]*\2", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex MetaRefreshRx = new Regex(@"<meta[^>]+http-equiv\s*=\s*[""']?refresh[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RemoteImgRx = new Regex(@"(<img\b[^>]*?\bsrc\s*=\s*)([""']?)(https?:[^""'\s>]+)\2", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RemoteBgRx = new Regex(@"(background(-image)?\s*[:=]\s*(url\()?\s*[""']?)(https?:[^""')\s>]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex TagRx = new Regex(@"<[^>]+>", RegexOptions.Compiled);
        private static readonly Regex BodyOpenRx = new Regex(@"<body\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>Entfernt aktive Inhalte (Skripte, Objekte, Ereignisattribute).</summary>
        public static string Sanitize(string html)
        {
            if (string.IsNullOrEmpty(html)) return "";
            html = ScriptRx.Replace(html, "");
            html = ObjectRx.Replace(html, "");
            html = EventAttrRx.Replace(html, "");
            html = JsUrlRx.Replace(html, "$1=\"#\"");
            html = MetaRefreshRx.Replace(html, "");
            return html;
        }

        /// <summary>Ersetzt externe Bilder (Datenschutz – wie in Office 2003). Liefert die Anzahl blockierter Bilder.</summary>
        public static string BlockRemoteImages(string html, out int blocked)
        {
            int count = 0;
            html = RemoteImgRx.Replace(html, m => { count++; return m.Groups[1].Value + "\"about:blank\" data-blocked=\"" + WebUtility.HtmlEncode(m.Groups[3].Value) + "\""; });
            html = RemoteBgRx.Replace(html, m => { count++; return m.Groups[1].Value + "about:blank"; });
            blocked = count;
            return html;
        }

        public static string TextToHtml(string text)
        {
            if (text == null) return "";
            var enc = WebUtility.HtmlEncode(text).Replace("\r\n", "\n").Replace("\n", "<br>\n");
            // Links anklickbar machen
            enc = Regex.Replace(enc, @"(https?://[^\s<]+)", "<a href=\"$1\">$1</a>");
            return enc;
        }

        public static string HtmlToText(string html)
        {
            if (string.IsNullOrEmpty(html)) return "";
            var s = Regex.Replace(html, @"<(style|script)\b.*?</\1>", "", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            s = Regex.Replace(s, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"</(p|div|tr|h[1-6]|li)>", "\n", RegexOptions.IgnoreCase);
            s = TagRx.Replace(s, "");
            s = WebUtility.HtmlDecode(s);
            s = Regex.Replace(s, @"\n{3,}", "\n\n");
            return s.Trim();
        }

        /// <summary>Fügt eine Basis-Formatvorlage ein, damit Mails ohne eigene Schrift wie Outlook 2003 aussehen.</summary>
        public static string WrapDocument(string bodyHtml, string extraHead = "")
        {
            var head = "<meta http-equiv=\"Content-Type\" content=\"text/html; charset=utf-8\">" +
                       "<meta http-equiv=\"X-UA-Compatible\" content=\"IE=edge\">" +
                       "<style>body{font-family:Arial,Helvetica,sans-serif;font-size:10pt;margin:8px;} blockquote{margin-left:8px;padding-left:8px;border-left:2px solid #1010FF;}</style>" + extraHead;
            if (bodyHtml.IndexOf("<html", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                var idx = bodyHtml.IndexOf("<head", StringComparison.OrdinalIgnoreCase);
                if (idx >= 0)
                {
                    var end = bodyHtml.IndexOf('>', idx);
                    if (end > 0) return bodyHtml.Insert(end + 1, head);
                }
                var hidx = bodyHtml.IndexOf("<html", StringComparison.OrdinalIgnoreCase);
                var hend = bodyHtml.IndexOf('>', hidx);
                return bodyHtml.Insert(hend + 1, "<head>" + head + "</head>");
            }
            return "<!DOCTYPE html><html><head>" + head + "</head><body>" + bodyHtml + "</body></html>";
        }

        /// <summary>Extrahiert den Inhalt von &lt;body&gt; (für Editor und Zitate).</summary>
        public static string ExtractBody(string html)
        {
            if (string.IsNullOrEmpty(html)) return "";
            var m = BodyOpenRx.Match(html);
            if (!m.Success) return html;
            var start = m.Index + m.Length;
            var end = html.LastIndexOf("</body", StringComparison.OrdinalIgnoreCase);
            if (end < start) end = html.Length;
            return html.Substring(start, end - start);
        }

        public static string Encode(string s) { return WebUtility.HtmlEncode(s ?? ""); }
    }
}
