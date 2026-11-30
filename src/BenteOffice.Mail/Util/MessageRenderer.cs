using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using BenteOffice.Common;
using Microsoft.Exchange.WebServices.Data;

namespace BenteOffice.Mail.Util
{
    /// <summary>Für die Anzeige vorbereitete Nachricht (HTML-Datei mit eingebetteten Bildern).</summary>
    public class RenderedMessage
    {
        public Item Item { get; set; }
        public string HtmlPath { get; set; }
        public string HtmlPathWithImages { get; set; }
        public int BlockedImages { get; set; }
        public List<Attachment> VisibleAttachments { get; set; }
    }

    internal static class MessageRenderer
    {
        private static string TempRoot { get { return Path.Combine(AppPaths.TempDirectory, "mail"); } }

        public static RenderedMessage Render(Item item, bool blockImages)
        {
            var key = item.Id != null ? item.Id.UniqueId : Guid.NewGuid().ToString();
            var dir = Path.Combine(TempRoot, Hash(key));
            Directory.CreateDirectory(dir);

            string html;
            if (item.Body == null || item.Body.Text == null) html = "";
            else if (item.Body.BodyType == BodyType.Text) html = "<div style=\"font-family:Arial;font-size:10pt\">" + HtmlUtil.TextToHtml(item.Body.Text) + "</div>";
            else html = item.Body.Text;
            html = HtmlUtil.Sanitize(html);

            var visible = new List<Attachment>();
            if (item.HasAttachments || item.Attachments.Count > 0)
            {
                foreach (var a in item.Attachments)
                {
                    var fa = a as FileAttachment;
                    bool referenced = fa != null && !string.IsNullOrEmpty(fa.ContentId) &&
                                      html.IndexOf("cid:" + fa.ContentId, StringComparison.OrdinalIgnoreCase) >= 0;
                    if (referenced)
                    {
                        try
                        {
                            var name = SafeFileName(string.IsNullOrEmpty(fa.Name) ? fa.ContentId : fa.Name);
                            var path = Path.Combine(dir, "cid_" + Hash(fa.ContentId).Substring(0, 8) + "_" + name);
                            if (!File.Exists(path)) fa.Load(path);
                            html = ReplaceIgnoreCase(html, "cid:" + fa.ContentId, Uri.EscapeUriString(Path.GetFileName(path)));
                        }
                        catch
                        {
                            visible.Add(a);
                        }
                    }
                    else
                    {
                        visible.Add(a);
                    }
                }
            }

            var full = HtmlUtil.WrapDocument(html);
            var fullPath = Path.Combine(dir, "message_full.html");
            File.WriteAllText(fullPath, full, new UTF8Encoding(true));

            int blocked = 0;
            var shownPath = fullPath;
            if (blockImages)
            {
                var safe = HtmlUtil.BlockRemoteImages(full, out blocked);
                if (blocked > 0)
                {
                    shownPath = Path.Combine(dir, "message.html");
                    File.WriteAllText(shownPath, safe, new UTF8Encoding(true));
                }
            }

            return new RenderedMessage
            {
                Item = item,
                HtmlPath = shownPath,
                HtmlPathWithImages = fullPath,
                BlockedImages = blocked,
                VisibleAttachments = visible
            };
        }

        private static string ReplaceIgnoreCase(string s, string find, string repl)
        {
            var sb = new StringBuilder();
            int pos = 0;
            while (true)
            {
                int i = s.IndexOf(find, pos, StringComparison.OrdinalIgnoreCase);
                if (i < 0) break;
                sb.Append(s, pos, i - pos).Append(repl);
                pos = i + find.Length;
            }
            sb.Append(s, pos, s.Length - pos);
            return sb.ToString();
        }

        public static string SafeFileName(string name)
        {
            if (string.IsNullOrEmpty(name)) name = "Anlage";
            foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            if (name.Length > 120) name = name.Substring(0, 120);
            return name;
        }

        private static string Hash(string s)
        {
            using (var sha = SHA1.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(s))).Replace("-", "").Substring(0, 24);
        }

        /// <summary>Speichert eine Anlage in einen temporären Ordner und öffnet sie mit dem zugehörigen Programm.</summary>
        public static string SaveAttachmentToTemp(Attachment a)
        {
            var dir = Path.Combine(TempRoot, "open", Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(dir);
            var fa = a as FileAttachment;
            if (fa != null)
            {
                var path = Path.Combine(dir, SafeFileName(fa.Name));
                fa.Load(path);
                try { File.SetAttributes(path, FileAttributes.ReadOnly); } catch { }
                return path;
            }
            var ia = a as ItemAttachment;
            if (ia != null)
            {
                ia.Load(ItemSchema.MimeContent);
                var path = Path.Combine(dir, SafeFileName((ia.Name ?? "Nachricht")) + ".eml");
                File.WriteAllBytes(path, ia.Item.MimeContent.Content);
                return path;
            }
            throw new NotSupportedException("Dieser Anlagentyp wird nicht unterstützt.");
        }

        public static void SaveAttachment(Attachment a, string path)
        {
            var fa = a as FileAttachment;
            if (fa != null) { fa.Load(path); return; }
            var ia = a as ItemAttachment;
            if (ia != null)
            {
                ia.Load(ItemSchema.MimeContent);
                File.WriteAllBytes(path, ia.Item.MimeContent.Content);
                return;
            }
            throw new NotSupportedException("Dieser Anlagentyp wird nicht unterstützt.");
        }

        public static void OpenFile(string path)
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }

        public static void CleanupTemp()
        {
            try { if (Directory.Exists(TempRoot)) Directory.Delete(TempRoot, true); } catch { }
        }

        public static string AttachmentLabel(Attachment a)
        {
            var fa = a as FileAttachment;
            var name = a.Name;
            if (string.IsNullOrEmpty(name)) name = a is ItemAttachment ? "Nachricht" : "Anlage";
            int size = 0;
            try { size = a.Size; } catch { }
            return size > 0 ? name + " (" + Ui.FormatSize(size) + ")" : name;
        }

        public static string FormatRecipients(IEnumerable<EmailAddress> list)
        {
            if (list == null) return "";
            return string.Join("; ", list.Select(FormatAddress));
        }

        public static string FormatAddress(EmailAddress a)
        {
            if (a == null) return "";
            if (string.IsNullOrEmpty(a.Name) || a.Name == a.Address) return a.Address ?? "";
            if (string.IsNullOrEmpty(a.Address) || a.RoutingType == "EX") return a.Name;
            return a.Name + " [" + a.Address + "]";
        }
    }
}
