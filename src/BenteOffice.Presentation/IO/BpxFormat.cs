using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using BenteOffice.Presentation.Model;

namespace BenteOffice.Presentation.IO
{
    /// <summary>
    /// Eigenes Dateiformat .bpx: ZIP-Archiv mit "presentation.xml" und den Grafiken unter "media/".
    /// </summary>
    public static class BpxFormat
    {
        public const string Extension = ".bpx";
        private const string MainEntry = "presentation.xml";
        private const string MarkerEntry = "format";
        private const string Marker = "BentePraesentation/1";
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        // ======================= Speichern =======================

        public static void Save(PresentationDocument pres, string path)
        {
            var tmp = path + ".tmp";
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write))
                Save(pres, fs);
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        public static void Save(PresentationDocument pres, Stream stream)
        {
            var media = new Dictionary<byte[], string>(ReferenceEqualityComparer.Instance);
            var xml = ToXml(pres, media, true);
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
            {
                var marker = zip.CreateEntry(MarkerEntry, CompressionLevel.NoCompression);
                using (var w = new StreamWriter(marker.Open())) w.Write(Marker);
                var main = zip.CreateEntry(MainEntry, CompressionLevel.Optimal);
                using (var s = main.Open()) xml.Save(s);
                foreach (var kv in media)
                {
                    var e = zip.CreateEntry(kv.Value, CompressionLevel.Fastest);
                    using (var s = e.Open()) s.Write(kv.Key, 0, kv.Key.Length);
                }
            }
        }

        /// <summary>Serialisiert die Präsentation; Grafiken werden in <paramref name="media"/> gesammelt (oder eingebettet).</summary>
        public static XDocument ToXml(PresentationDocument pres, Dictionary<byte[], string> media, bool external)
        {
            var root = new XElement("presentation",
                new XAttribute("version", "1"),
                new XAttribute("width", F(pres.Width)),
                new XAttribute("height", F(pres.Height)));
            if (!string.IsNullOrEmpty(pres.Title)) root.Add(new XAttribute("title", pres.Title));
            if (!string.IsNullOrEmpty(pres.Author)) root.Add(new XAttribute("author", pres.Author));
            foreach (var s in pres.Slides) root.Add(SlideToXml(s, media, external));
            return new XDocument(root);
        }

        public static XElement SlideToXml(Slide s, Dictionary<byte[], string> media, bool external)
        {
            var x = new XElement("slide",
                new XAttribute("layout", s.Layout),
                new XAttribute("design", s.DesignKey ?? DesignCatalog.DefaultKey),
                new XAttribute("transition", s.Transition),
                new XAttribute("speed", s.TransitionSpeed),
                new XAttribute("advanceOnClick", s.AdvanceOnClick),
                new XAttribute("advanceAfter", F(s.AdvanceAfter)));
            if (!s.Background.IsEmpty) x.Add(new XAttribute("background", C(s.Background)));
            foreach (var e in s.Elements) x.Add(ElementToXml(e, media, external));
            if (!string.IsNullOrEmpty(s.Notes)) x.Add(new XElement("notes", s.Notes));
            return x;
        }

        public static XElement ElementToXml(SlideElement e, Dictionary<byte[], string> media, bool external)
        {
            var sh = e as ShapeElement;
            if (sh != null)
            {
                var x = new XElement("shape", new XAttribute("kind", sh.Kind));
                AddBounds(x, sh.Bounds);
                if (sh.Placeholder != PlaceholderKind.None) x.Add(new XAttribute("placeholder", sh.Placeholder));
                if (!sh.FillColor.IsEmpty) x.Add(new XAttribute("fill", C(sh.FillColor)));
                if (!sh.LineColor.IsEmpty) x.Add(new XAttribute("line", C(sh.LineColor)));
                x.Add(new XAttribute("lineWidth", F(sh.LineWidth)));
                if (sh.FlipH) x.Add(new XAttribute("flipH", true));
                if (sh.FlipV) x.Add(new XAttribute("flipV", true));
                if (sh.Anchor != VerticalAnchor.Top) x.Add(new XAttribute("anchor", sh.Anchor));
                if (!sh.WordWrap) x.Add(new XAttribute("wrap", false));
                if (sh.AutoGrow) x.Add(new XAttribute("autoGrow", true));
                foreach (var p in sh.Paragraphs)
                {
                    var px = new XElement("p");
                    if (p.Align != TextAlign.Left) px.Add(new XAttribute("align", p.Align));
                    if (p.Level != 0) px.Add(new XAttribute("level", p.Level));
                    if (p.Bullet.HasValue) px.Add(new XAttribute("bullet", p.Bullet.Value));
                    foreach (var r in p.Runs)
                    {
                        var rx = new XElement("r", r.Text ?? "");
                        if (!string.IsNullOrEmpty(r.Font)) rx.Add(new XAttribute("font", r.Font));
                        if (r.Size > 0) rx.Add(new XAttribute("size", F(r.Size)));
                        if (r.Bold.HasValue) rx.Add(new XAttribute("bold", r.Bold.Value));
                        if (r.Italic.HasValue) rx.Add(new XAttribute("italic", r.Italic.Value));
                        if (r.Underline.HasValue) rx.Add(new XAttribute("underline", r.Underline.Value));
                        if (!r.Color.IsEmpty) rx.Add(new XAttribute("color", C(r.Color)));
                        px.Add(rx);
                    }
                    x.Add(px);
                }
                return x;
            }
            var pic = e as PictureElement;
            if (pic != null)
            {
                var x = new XElement("picture");
                AddBounds(x, pic.Bounds);
                if (!pic.LineColor.IsEmpty) { x.Add(new XAttribute("line", C(pic.LineColor))); x.Add(new XAttribute("lineWidth", F(pic.LineWidth))); }
                if (pic.Data != null)
                {
                    if (external)
                    {
                        string name;
                        if (!media.TryGetValue(pic.Data, out name))
                        {
                            name = "media/image" + (media.Count + 1) + pic.Extension;
                            media[pic.Data] = name;
                        }
                        x.Add(new XAttribute("src", name));
                    }
                    else x.Add(new XAttribute("data", Convert.ToBase64String(pic.Data)));
                }
                return x;
            }
            return new XElement("unknown");
        }

        private static void AddBounds(XElement x, RectangleF b)
        {
            x.Add(new XAttribute("x", F(b.X)), new XAttribute("y", F(b.Y)), new XAttribute("w", F(b.Width)), new XAttribute("h", F(b.Height)));
        }

        // ======================= Laden =======================

        public static bool LooksLikeBpx(string path)
        {
            try
            {
                using (var zip = ZipFile(path))
                    return zip.GetEntry(MainEntry) != null;
            }
            catch { return false; }
        }

        private static ZipArchive ZipFile(string path)
        {
            return new ZipArchive(File.OpenRead(path), ZipArchiveMode.Read, false);
        }

        public static PresentationDocument Load(string path)
        {
            using (var fs = File.OpenRead(path))
                return Load(fs);
        }

        public static PresentationDocument Load(Stream stream)
        {
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Read, true))
            {
                var main = zip.GetEntry(MainEntry);
                if (main == null) throw new InvalidDataException("Die Datei ist keine gültige Bente-Präsentation.");
                XDocument doc;
                using (var s = main.Open()) doc = XDocument.Load(s);
                var cache = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
                Func<string, byte[]> resolve = name =>
                {
                    byte[] data;
                    if (cache.TryGetValue(name, out data)) return data;
                    var entry = zip.GetEntry(name);
                    if (entry == null) return null;
                    using (var s = entry.Open())
                    using (var ms = new MemoryStream())
                    {
                        s.CopyTo(ms);
                        data = ms.ToArray();
                    }
                    cache[name] = data;
                    return data;
                };
                return FromXml(doc, resolve);
            }
        }

        public static PresentationDocument FromXml(XDocument doc, Func<string, byte[]> resolve)
        {
            var root = doc.Root;
            if (root == null || root.Name != "presentation") throw new InvalidDataException("Unbekanntes Dateiformat.");
            var pres = new PresentationDocument
            {
                SlideSize = new SizeF(Math.Max(36, PF(root, "width", PresentationDocument.DefaultWidth)), Math.Max(36, PF(root, "height", PresentationDocument.DefaultHeight))),
                Title = (string)root.Attribute("title") ?? "",
                Author = (string)root.Attribute("author") ?? ""
            };
            foreach (var sx in root.Elements("slide")) pres.Slides.Add(SlideFromXml(sx, resolve));
            return pres;
        }

        public static Slide SlideFromXml(XElement sx, Func<string, byte[]> resolve)
        {
            var s = new Slide
            {
                Layout = PE(sx, "layout", SlideLayout.TitleAndText),
                DesignKey = (string)sx.Attribute("design") ?? DesignCatalog.DefaultKey,
                Background = PC(sx, "background"),
                Transition = PE(sx, "transition", TransitionKind.None),
                TransitionSpeed = PE(sx, "speed", TransitionSpeed.Medium),
                AdvanceOnClick = PB(sx, "advanceOnClick", true),
                AdvanceAfter = PF(sx, "advanceAfter", 0),
                Notes = (string)sx.Element("notes") ?? ""
            };
            if (!DesignCatalog.Exists(s.DesignKey)) s.DesignKey = DesignCatalog.DefaultKey;
            foreach (var ex in sx.Elements())
            {
                var e = ElementFromXml(ex, resolve);
                if (e != null) s.Elements.Add(e);
            }
            return s;
        }

        public static SlideElement ElementFromXml(XElement ex, Func<string, byte[]> resolve)
        {
            if (ex.Name == "shape")
            {
                var sh = new ShapeElement
                {
                    Kind = PE(ex, "kind", ShapeKind.TextBox),
                    Bounds = PBounds(ex),
                    Placeholder = PE(ex, "placeholder", PlaceholderKind.None),
                    FillColor = PC(ex, "fill"),
                    LineColor = PC(ex, "line"),
                    LineWidth = PF(ex, "lineWidth", 0.75f),
                    FlipH = PB(ex, "flipH", false),
                    FlipV = PB(ex, "flipV", false),
                    Anchor = PE(ex, "anchor", VerticalAnchor.Top),
                    WordWrap = PB(ex, "wrap", true),
                    AutoGrow = PB(ex, "autoGrow", false)
                };
                foreach (var px in ex.Elements("p"))
                {
                    var p = new TextParagraph
                    {
                        Align = PE(px, "align", TextAlign.Left),
                        Level = Math.Max(0, Math.Min(8, (int)PF(px, "level", 0)))
                    };
                    var b = (string)px.Attribute("bullet");
                    BulletStyle bs;
                    if (b != null && Enum.TryParse(b, out bs)) p.Bullet = bs;
                    foreach (var rx in px.Elements("r"))
                    {
                        var r = new TextRun(rx.Value)
                        {
                            Font = (string)rx.Attribute("font"),
                            Size = PF(rx, "size", 0),
                            Bold = PNB(rx, "bold"),
                            Italic = PNB(rx, "italic"),
                            Underline = PNB(rx, "underline"),
                            Color = PC(rx, "color")
                        };
                        p.Runs.Add(r);
                    }
                    if (p.Runs.Count == 0) p.Runs.Add(new TextRun());
                    sh.Paragraphs.Add(p);
                }
                if (sh.Paragraphs.Count == 0 && sh.IsPlaceholder) sh.Paragraphs.Add(new TextParagraph(""));
                return sh;
            }
            if (ex.Name == "picture")
            {
                var pic = new PictureElement { Bounds = PBounds(ex), LineColor = PC(ex, "line"), LineWidth = PF(ex, "lineWidth", 0.75f) };
                var src = (string)ex.Attribute("src");
                var data = (string)ex.Attribute("data");
                if (src != null && resolve != null) pic.Data = resolve(src);
                else if (data != null)
                {
                    try { pic.Data = Convert.FromBase64String(data); } catch { }
                }
                return pic.Data != null ? pic : null;
            }
            return null;
        }

        // ======================= Hilfen =======================

        private static string F(float f) { return f.ToString("0.###", Inv); }
        private static string C(Color c) { return (c.A < 255 ? c.A.ToString("X2") : "") + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }

        private static float PF(XElement x, string name, float def)
        {
            var v = (string)x.Attribute(name);
            float f;
            return v != null && float.TryParse(v, NumberStyles.Float, Inv, out f) && !float.IsNaN(f) && !float.IsInfinity(f) ? f : def;
        }

        private static bool PB(XElement x, string name, bool def)
        {
            var v = (string)x.Attribute(name);
            bool b;
            return v != null && bool.TryParse(v, out b) ? b : def;
        }

        private static bool? PNB(XElement x, string name)
        {
            var v = (string)x.Attribute(name);
            bool b;
            return v != null && bool.TryParse(v, out b) ? b : (bool?)null;
        }

        private static T PE<T>(XElement x, string name, T def) where T : struct
        {
            var v = (string)x.Attribute(name);
            T t;
            return v != null && Enum.TryParse(v, true, out t) && Enum.IsDefined(typeof(T), t) ? t : def;
        }

        public static Color PC(XElement x, string name)
        {
            return ParseColor((string)x.Attribute(name));
        }

        public static Color ParseColor(string v)
        {
            if (string.IsNullOrEmpty(v)) return Color.Empty;
            v = v.TrimStart('#');
            int n;
            if (!int.TryParse(v, NumberStyles.HexNumber, Inv, out n)) return Color.Empty;
            if (v.Length == 6) return Color.FromArgb(255, (n >> 16) & 255, (n >> 8) & 255, n & 255);
            if (v.Length == 8) return Color.FromArgb((n >> 24) & 255, (n >> 16) & 255, (n >> 8) & 255, n & 255);
            return Color.Empty;
        }

        private static RectangleF PBounds(XElement x)
        {
            return new RectangleF(PF(x, "x", 0), PF(x, "y", 0), Math.Max(0, PF(x, "w", 0)), Math.Max(0, PF(x, "h", 0)));
        }

        private sealed class ReferenceEqualityComparer : IEqualityComparer<byte[]>
        {
            public static readonly ReferenceEqualityComparer Instance = new ReferenceEqualityComparer();
            public bool Equals(byte[] a, byte[] b) { return ReferenceEquals(a, b); }
            public int GetHashCode(byte[] o) { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o); }
        }
    }
}
