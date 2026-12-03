using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using BenteOffice.Presentation.Model;
using DocumentFormat.OpenXml.Packaging;
using ModelDoc = BenteOffice.Presentation.Model.PresentationDocument;
using PackageDoc = DocumentFormat.OpenXml.Packaging.PresentationDocument;

namespace BenteOffice.Presentation.IO
{
    /// <summary>
    /// Import von PowerPoint-Dateien (.pptx). Übernommen werden Folien, Textfelder und Platzhalter
    /// (mit Absätzen und Zeichenformaten), einfache Formen, Linien, Grafiken, Hintergründe, Notizen
    /// und Übergänge. Unbekannte Inhalte werden übersprungen.
    /// </summary>
    public static class PptxImporter
    {
        private static readonly XNamespace A = PptxExporter.A;
        private static readonly XNamespace R = PptxExporter.R;
        private static readonly XNamespace P = PptxExporter.P;
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private const float Emu = 12700f;

        private sealed class Ctx
        {
            public Dictionary<string, Color> Scheme = new Dictionary<string, Color>();
            public Dictionary<string, string> ClrMap = new Dictionary<string, string>();
            public string MajorFont = "Arial", MinorFont = "Arial";
            public XElement MasterRoot, LayoutRoot, DefaultTextStyle;
            public OpenXmlPart MasterPart, LayoutPart;
            public SizeF Size;
        }

        public static ModelDoc Load(string path)
        {
            using (var doc = PackageDoc.Open(path, false))
                return Load(doc);
        }

        private static XElement Xml(OpenXmlPart part)
        {
            if (part == null) return null;
            try
            {
                using (var s = part.GetStream(FileMode.Open, FileAccess.Read))
                    return XDocument.Load(s).Root;
            }
            catch { return null; }
        }

        private static ModelDoc Load(PackageDoc doc)
        {
            var presPart = doc.PresentationPart;
            if (presPart == null) throw new InvalidDataException("Die Datei enthält keine Präsentation.");
            var presXml = Xml(presPart);
            var pres = new ModelDoc();
            var sz = presXml.Element(P + "sldSz");
            if (sz != null)
            {
                float cx = L(sz, "cx", 9144000) / Emu, cy = L(sz, "cy", 6858000) / Emu;
                if (cx > 36 && cy > 36) pres.SlideSize = new SizeF(cx, cy);
            }
            try { pres.Title = doc.PackageProperties.Title ?? ""; pres.Author = doc.PackageProperties.Creator ?? ""; } catch { }

            var ctx = new Ctx { Size = pres.SlideSize, DefaultTextStyle = presXml.Element(P + "defaultTextStyle") };
            var theme = presPart.ThemePart ?? presPart.SlideMasterParts.Select(m => m.ThemePart).FirstOrDefault(t => t != null);
            ReadTheme(ctx, Xml(theme));

            // Zusatzinformationen aus Bente Präsentation (Designs je Folie)
            string[] bente = null;
            try
            {
                var cp = doc.CustomFilePropertiesPart;
                var cx = Xml(cp);
                if (cx != null)
                {
                    var prop = cx.Elements().FirstOrDefault(e => (string)e.Attribute("name") == PptxExporter.CustomPropertyName);
                    if (prop != null) bente = prop.Value.Split(';');
                }
            }
            catch { }

            var idList = presXml.Element(P + "sldIdLst");
            int index = 0;
            if (idList != null)
            {
                foreach (var sid in idList.Elements(P + "sldId"))
                {
                    var rid = (string)sid.Attribute(R + "id");
                    SlidePart part = null;
                    try { part = presPart.GetPartById(rid) as SlidePart; } catch { }
                    if (part == null) continue;
                    string[] info = bente != null && bente.Length == idList.Elements(P + "sldId").Count() ? bente[index].Split(',') : null;
                    try { pres.Slides.Add(ReadSlide(ctx, part, info)); }
                    catch { pres.Slides.Add(new Slide { Layout = SlideLayout.Blank }); }
                    index++;
                }
            }
            if (pres.Slides.Count == 0)
            {
                var s = new Slide();
                LayoutEngine.ApplyLayout(pres, s, SlideLayout.TitleSlide);
                pres.Slides.Add(s);
            }
            return pres;
        }

        private static void ReadTheme(Ctx ctx, XElement theme)
        {
            if (theme == null) return;
            var scheme = theme.Descendants(A + "clrScheme").FirstOrDefault();
            if (scheme != null)
            {
                foreach (var e in scheme.Elements())
                {
                    var c = BaseColor(e.Elements().FirstOrDefault(), ctx, false);
                    if (!c.IsEmpty) ctx.Scheme[e.Name.LocalName] = c;
                }
            }
            var fonts = theme.Descendants(A + "fontScheme").FirstOrDefault();
            if (fonts != null)
            {
                var maj = fonts.Element(A + "majorFont");
                var min = fonts.Element(A + "minorFont");
                var mj = maj != null ? (string)maj.Element(A + "latin")?.Attribute("typeface") : null;
                var mn = min != null ? (string)min.Element(A + "latin")?.Attribute("typeface") : null;
                if (!string.IsNullOrEmpty(mj)) ctx.MajorFont = mj;
                if (!string.IsNullOrEmpty(mn)) ctx.MinorFont = mn;
            }
        }

        // ------------------------------------------------------------------
        // Folie
        // ------------------------------------------------------------------

        private sealed class PhInfo
        {
            public string Type;
            public int Idx = -1;
        }

        private static Slide ReadSlide(Ctx ctx, SlidePart part, string[] info)
        {
            var root = Xml(part);
            ctx.LayoutPart = part.SlideLayoutPart;
            ctx.LayoutRoot = Xml(ctx.LayoutPart);
            ctx.MasterPart = part.SlideLayoutPart != null ? part.SlideLayoutPart.SlideMasterPart : null;
            ctx.MasterRoot = Xml(ctx.MasterPart);
            ctx.ClrMap.Clear();
            var map = ctx.MasterRoot != null ? ctx.MasterRoot.Element(P + "clrMap") : null;
            if (map != null) foreach (var a in map.Attributes()) ctx.ClrMap[a.Name.LocalName] = a.Value;
            var ovr = root.Element(P + "clrMapOvr");
            var ovrMap = ovr != null ? ovr.Element(A + "overrideClrMapping") : null;
            if (ovrMap != null) foreach (var a in ovrMap.Attributes()) ctx.ClrMap[a.Name.LocalName] = a.Value;

            var slide = new Slide();
            bool fromBente = info != null && info.Length >= 3 && DesignCatalog.Exists(info[0]);
            if (fromBente)
            {
                slide.DesignKey = DesignCatalog.Get(info[0]).Key;
                SlideLayout lay;
                if (Enum.TryParse(info[1], out lay)) slide.Layout = lay;
                if (info[2] != "-") slide.Background = BpxFormat.ParseColor(info[2]);
            }
            else
            {
                slide.DesignKey = DesignCatalog.DefaultKey;
                slide.Layout = GuessLayout(ctx.LayoutRoot);
            }

            // Hintergrund
            if (!fromBente)
            {
                var bgImage = ReadBackground(ctx, root, part, slide);
                if (bgImage == null && slide.Background.IsEmpty && ctx.LayoutRoot != null) bgImage = ReadBackground(ctx, ctx.LayoutRoot, ctx.LayoutPart, slide);
                if (bgImage == null && slide.Background.IsEmpty && ctx.MasterRoot != null) bgImage = ReadBackground(ctx, ctx.MasterRoot, ctx.MasterPart, slide);
                if (bgImage != null)
                    slide.Elements.Add(new PictureElement { Data = bgImage, Bounds = new RectangleF(0, 0, ctx.Size.Width, ctx.Size.Height) });
                if (slide.Background.ToArgb() == Color.White.ToArgb()) slide.Background = Color.Empty;
            }

            var tree = root.Element(P + "cSld") != null ? root.Element(P + "cSld").Element(P + "spTree") : null;
            if (tree != null) ReadTree(ctx, tree, part, slide, null, fromBente);

            if (!fromBente) slide.Layout = InferLayout(slide, slide.Layout, ctx.LayoutRoot != null);

            // Notizen
            try
            {
                var np = part.NotesSlidePart;
                var nx = Xml(np);
                if (nx != null)
                {
                    var body = nx.Descendants(P + "sp").FirstOrDefault(sp =>
                    {
                        var ph = sp.Descendants(P + "ph").FirstOrDefault();
                        return ph != null && (string)ph.Attribute("type") == "body";
                    });
                    if (body != null)
                    {
                        var lines = body.Descendants(A + "p").Select(p => string.Concat(p.Descendants().Where(d => d.Name == A + "t").Select(t => t.Value)));
                        slide.Notes = string.Join(Environment.NewLine, lines).TrimEnd();
                    }
                }
            }
            catch { }

            ReadTransition(root, slide);
            return slide;
        }

        private static SlideLayout GuessLayout(XElement layout)
        {
            var type = layout != null ? (string)layout.Attribute("type") : null;
            switch (type)
            {
                case "title": return SlideLayout.TitleSlide;
                case "titleOnly": return SlideLayout.TitleOnly;
                case "blank": return SlideLayout.Blank;
                case "twoObj":
                case "twoTxTwoObj":
                case "twoColTx":
                case "txAndObj":
                case "objAndTx":
                case "twoObjAndTx":
                    return SlideLayout.TwoColumns;
                case "obj":
                case "tx":
                case "objTx":
                    return SlideLayout.TitleAndText;
            }
            return SlideLayout.TitleAndText;
        }

        private static SlideLayout InferLayout(Slide s, SlideLayout guess, bool hadLayout)
        {
            bool title = s.FindPlaceholder(PlaceholderKind.Title) != null;
            bool sub = s.FindPlaceholder(PlaceholderKind.Subtitle) != null;
            bool body = s.FindPlaceholder(PlaceholderKind.Body) != null;
            bool body2 = s.FindPlaceholder(PlaceholderKind.Body2) != null;
            if (sub) return SlideLayout.TitleSlide;
            if (body2) return SlideLayout.TwoColumns;
            if (body) return SlideLayout.TitleAndText;
            if (title) return guess == SlideLayout.TitleSlide ? SlideLayout.TitleSlide : SlideLayout.TitleOnly;
            return hadLayout && guess == SlideLayout.Blank ? SlideLayout.Blank : (s.Elements.Count == 0 ? SlideLayout.Blank : SlideLayout.Blank);
        }

        private static byte[] ReadBackground(Ctx ctx, XElement root, OpenXmlPart part, Slide slide)
        {
            var cSld = root.Element(P + "cSld");
            var bg = cSld != null ? cSld.Element(P + "bg") : null;
            if (bg == null) return null;
            var bgPr = bg.Element(P + "bgPr");
            if (bgPr != null)
            {
                var blip = bgPr.Element(A + "blipFill");
                if (blip != null)
                {
                    var data = ReadBlip(blip, part);
                    if (data != null) return data;
                }
                var c = FillColor(bgPr, ctx);
                if (!c.IsEmpty) slide.Background = c;
                else slide.Background = Color.White;
                return null;
            }
            var bgRef = bg.Element(P + "bgRef");
            if (bgRef != null)
            {
                var c = BaseColor(bgRef.Elements().FirstOrDefault(), ctx);
                slide.Background = c.IsEmpty ? Color.White : c;
            }
            return null;
        }

        private static byte[] ReadBlip(XElement blipFill, OpenXmlPart part)
        {
            var blip = blipFill.Element(A + "blip");
            var rid = blip != null ? (string)blip.Attribute(R + "embed") : null;
            if (rid == null || part == null) return null;
            try
            {
                var ip = part.GetPartById(rid);
                using (var s = ip.GetStream(FileMode.Open, FileAccess.Read))
                using (var ms = new MemoryStream())
                {
                    s.CopyTo(ms);
                    var data = ms.ToArray();
                    var ext = PictureElement.DetectExtension(data);
                    if (ext == ".png" && !(data.Length > 2 && data[0] == 0x89)) return null; // unbekanntes Format (z. B. SVG)
                    return data;
                }
            }
            catch { return null; }
        }

        private static void ReadTransition(XElement root, Slide slide)
        {
            var candidates = root.Elements(P + "transition").ToList();
            foreach (var ac in root.Elements().Where(e => e.Name.LocalName == "AlternateContent"))
            {
                foreach (var branch in ac.Elements())
                    candidates.AddRange(branch.Elements().Where(e => e.Name.LocalName == "transition"));
            }
            if (candidates.Count == 0) return;
            XElement chosen = null;
            TransitionKind kind = TransitionKind.None;
            foreach (var c in candidates)
            {
                var k = MapTransition(c.Elements().FirstOrDefault());
                if (k.HasValue) { chosen = c; kind = k.Value; break; }
            }
            if (chosen == null) { chosen = candidates[0]; kind = chosen.HasElements ? TransitionKind.Fade : TransitionKind.None; }
            slide.Transition = kind;
            var spd = (string)chosen.Attribute("spd");
            slide.TransitionSpeed = spd == "fast" ? TransitionSpeed.Fast : spd == "slow" ? TransitionSpeed.Slow : TransitionSpeed.Medium;
            var dur = (string)chosen.Attribute(XName.Get("dur", "http://schemas.microsoft.com/office/powerpoint/2010/main"));
            int ms;
            if (dur != null && int.TryParse(dur, out ms)) slide.TransitionSpeed = ms <= 500 ? TransitionSpeed.Fast : ms >= 1000 ? TransitionSpeed.Slow : TransitionSpeed.Medium;
            slide.AdvanceOnClick = (string)chosen.Attribute("advClick") != "0" && (string)chosen.Attribute("advClick") != "false";
            var tm = (string)chosen.Attribute("advTm");
            if (tm != null && int.TryParse(tm, out ms)) slide.AdvanceAfter = ms / 1000f;
        }

        private static TransitionKind? MapTransition(XElement e)
        {
            if (e == null) return null;
            var dir = (string)e.Attribute("dir");
            switch (e.Name.LocalName)
            {
                case "fade": return TransitionKind.Fade;
                case "wipe": return dir == "d" || dir == "u" ? TransitionKind.WipeDown : TransitionKind.WipeLeft;
                case "push": return dir == "u" || dir == "d" ? TransitionKind.PushUp : TransitionKind.PushLeft;
                case "cover":
                case "pull": return TransitionKind.CoverLeft;
                case "dissolve":
                case "randomBar": return TransitionKind.Dissolve;
                case "circle":
                case "zoom":
                case "plus":
                case "diamond":
                case "wedge": return TransitionKind.Circle;
                case "blinds":
                case "comb": return TransitionKind.Blinds;
                case "checker": return TransitionKind.Checkerboard;
                case "cut": return TransitionKind.None;
                case "split":
                case "strips":
                case "wheel":
                case "newsflash":
                case "random": return TransitionKind.Fade;
            }
            return null;
        }

        // ------------------------------------------------------------------
        // Formen
        // ------------------------------------------------------------------

        private delegate RectangleF Mapper(RectangleF r);

        private static void ReadTree(Ctx ctx, XElement tree, SlidePart part, Slide slide, Mapper map, bool fromBente)
        {
            foreach (var e in tree.Elements())
            {
                try
                {
                    switch (e.Name.LocalName)
                    {
                        case "sp":
                        case "cxnSp":
                            {
                                var s = ReadShape(ctx, e, slide, map, fromBente);
                                if (s != null) slide.Elements.Add(s);
                            }
                            break;
                        case "pic":
                            {
                                var p = ReadPicture(ctx, e, part, map);
                                if (p != null) slide.Elements.Add(p);
                            }
                            break;
                        case "grpSp":
                            ReadTree(ctx, e, part, slide, GroupMapper(e, map), fromBente);
                            break;
                        case "AlternateContent":
                            {
                                var branch = e.Elements().LastOrDefault(b => b.Name.LocalName == "Fallback") ?? e.Elements().FirstOrDefault(b => b.Name.LocalName == "Choice");
                                if (branch != null) ReadTree(ctx, branch, part, slide, map, fromBente);
                            }
                            break;
                    }
                }
                catch
                {
                    // unbekannte oder fehlerhafte Elemente überspringen
                }
            }
        }

        private static Mapper GroupMapper(XElement grp, Mapper outer)
        {
            var xfrm = grp.Element(P + "grpSpPr") != null ? grp.Element(P + "grpSpPr").Element(A + "xfrm") : null;
            if (xfrm == null) return outer;
            var off = xfrm.Element(A + "off"); var ext = xfrm.Element(A + "ext");
            var chOff = xfrm.Element(A + "chOff"); var chExt = xfrm.Element(A + "chExt");
            if (off == null || ext == null || chOff == null || chExt == null) return outer;
            float ox = L(off, "x", 0) / Emu, oy = L(off, "y", 0) / Emu, ew = L(ext, "cx", 0) / Emu, eh = L(ext, "cy", 0) / Emu;
            float cx = L(chOff, "x", 0) / Emu, cy = L(chOff, "y", 0) / Emu, cw = L(chExt, "cx", 0) / Emu, ch = L(chExt, "cy", 0) / Emu;
            float sx = cw > 0 ? ew / cw : 1, sy = ch > 0 ? eh / ch : 1;
            return r =>
            {
                var m = new RectangleF(ox + (r.X - cx) * sx, oy + (r.Y - cy) * sy, r.Width * sx, r.Height * sy);
                return outer != null ? outer(m) : m;
            };
        }

        private static PhInfo GetPh(XElement shape)
        {
            var nv = shape.Elements().FirstOrDefault(e => e.Name.LocalName.StartsWith("nv", StringComparison.Ordinal));
            var ph = nv != null ? nv.Descendants(P + "ph").FirstOrDefault() : null;
            if (ph == null) return null;
            var info = new PhInfo { Type = (string)ph.Attribute("type") ?? "body" };
            int idx;
            if (int.TryParse((string)ph.Attribute("idx"), out idx)) info.Idx = idx;
            if ((string)ph.Attribute("type") == null) info.Type = "obj";
            return info;
        }

        private static bool PhMatches(PhInfo want, PhInfo have)
        {
            if (have == null) return false;
            Func<string, string> norm = t => t == "ctrTitle" ? "title" : t == "obj" ? "body" : t;
            if (want.Idx >= 0 && have.Idx == want.Idx && want.Idx > 0) return true;
            if (norm(want.Type) == norm(have.Type)) return want.Idx <= 0 || have.Idx <= 0 || want.Idx == have.Idx || norm(want.Type) == "title" || norm(want.Type) == "subTitle";
            return false;
        }

        /// <summary>Entsprechender Platzhalter im Layout bzw. Master.</summary>
        private static XElement FindInherited(XElement root, PhInfo ph, bool master)
        {
            if (root == null || ph == null) return null;
            var tree = root.Element(P + "cSld") != null ? root.Element(P + "cSld").Element(P + "spTree") : null;
            if (tree == null) return null;
            var shapes = tree.Elements(P + "sp").ToList();
            if (!master)
            {
                var exact = shapes.FirstOrDefault(s => PhMatches(ph, GetPh(s)));
                if (exact != null) return exact;
            }
            Func<string, string> masterType = t => t == "ctrTitle" || t == "title" ? "title" : t == "dt" || t == "ftr" || t == "sldNum" ? t : "body";
            var want = masterType(ph.Type);
            return shapes.FirstOrDefault(s => { var h = GetPh(s); return h != null && masterType(h.Type) == want; });
        }

        private static XElement GetXfrm(XElement shape)
        {
            var spPr = shape.Elements().FirstOrDefault(e => e.Name.LocalName == "spPr" || e.Name.LocalName == "grpSpPr");
            return spPr != null ? spPr.Element(A + "xfrm") : null;
        }

        private static RectangleF? ReadXfrm(XElement xfrm)
        {
            if (xfrm == null) return null;
            var off = xfrm.Element(A + "off"); var ext = xfrm.Element(A + "ext");
            if (off == null || ext == null) return null;
            return new RectangleF(L(off, "x", 0) / Emu, L(off, "y", 0) / Emu, L(ext, "cx", 0) / Emu, L(ext, "cy", 0) / Emu);
        }

        private static PlaceholderKind RoleOf(PhInfo ph, Slide slide)
        {
            if (ph == null) return PlaceholderKind.None;
            switch (ph.Type)
            {
                case "title":
                case "ctrTitle": return slide.FindPlaceholder(PlaceholderKind.Title) == null ? PlaceholderKind.Title : PlaceholderKind.None;
                case "subTitle": return slide.FindPlaceholder(PlaceholderKind.Subtitle) == null ? PlaceholderKind.Subtitle : PlaceholderKind.None;
                case "body":
                case "obj":
                case "tbl":
                case "chart":
                case "dgm":
                case "media":
                case "clipArt":
                    if (slide.FindPlaceholder(PlaceholderKind.Body) == null) return PlaceholderKind.Body;
                    if (slide.FindPlaceholder(PlaceholderKind.Body2) == null) return PlaceholderKind.Body2;
                    return PlaceholderKind.None;
            }
            return PlaceholderKind.None;
        }

        private static ShapeElement ReadShape(Ctx ctx, XElement e, Slide slide, Mapper map, bool fromBente)
        {
            var ph = GetPh(e);
            if (ph != null && (ph.Type == "dt" || ph.Type == "ftr" || ph.Type == "sldNum" || ph.Type == "hdr" || ph.Type == "sldImg")) return null;
            var layoutPh = FindInherited(ctx.LayoutRoot, ph, false);
            var masterPh = FindInherited(ctx.MasterRoot, ph, true);

            var s = new ShapeElement { Placeholder = RoleOf(ph, slide) };
            var xfrm = GetXfrm(e);
            var bounds = ReadXfrm(xfrm) ?? (layoutPh != null ? ReadXfrm(GetXfrm(layoutPh)) : null) ?? (masterPh != null ? ReadXfrm(GetXfrm(masterPh)) : null);
            if (!bounds.HasValue)
            {
                if (s.Placeholder == PlaceholderKind.None) return null;
                var layout = s.Placeholder == PlaceholderKind.Subtitle ? SlideLayout.TitleSlide : slide.FindPlaceholder(PlaceholderKind.Body) != null || s.Placeholder == PlaceholderKind.Body2 ? SlideLayout.TwoColumns : SlideLayout.TitleAndText;
                bounds = LayoutEngine.PlaceholderRect(slide.Design, ctx.Size, layout, s.Placeholder);
            }
            var b = bounds.Value;
            if (map != null) b = map(b);
            s.Bounds = b;
            if (xfrm != null)
            {
                s.FlipH = B(xfrm, "flipH");
                s.FlipV = B(xfrm, "flipV");
            }

            var spPr = e.Element(P + "spPr");
            var geom = spPr != null ? spPr.Element(A + "prstGeom") : null;
            var prst = geom != null ? (string)geom.Attribute("prst") : (spPr != null && spPr.Element(A + "custGeom") != null ? "custom" : "rect");
            bool isConnector = e.Name.LocalName == "cxnSp";
            switch (prst)
            {
                case "roundRect":
                case "snip1Rect":
                case "round1Rect":
                case "round2SameRect": s.Kind = ShapeKind.RoundedRectangle; break;
                case "ellipse":
                case "donut":
                case "pie": s.Kind = ShapeKind.Ellipse; break;
                case "triangle":
                case "rtTriangle": s.Kind = ShapeKind.Triangle; break;
                case "rightArrow":
                case "notchedRightArrow":
                case "stripedRightArrow": s.Kind = ShapeKind.BlockArrow; break;
                case "leftArrow": s.Kind = ShapeKind.BlockArrow; s.FlipH = !s.FlipH; break;
                case "line":
                case "straightConnector1":
                case "bentConnector3":
                case "curvedConnector3": s.Kind = ShapeKind.Line; break;
                default: s.Kind = ShapeKind.Rectangle; break;
            }
            if (isConnector) s.Kind = ShapeKind.Line;

            // Füllung und Linie
            var style = e.Element(P + "style");
            Color fill = Color.Empty;
            bool fillSet = false;
            if (spPr != null)
            {
                if (spPr.Element(A + "noFill") != null) fillSet = true;
                else
                {
                    var c = FillColor(spPr, ctx);
                    if (!c.IsEmpty) { fill = c; fillSet = true; }
                }
            }
            if (!fillSet && style != null)
            {
                var fr = style.Element(A + "fillRef");
                if (fr != null && L(fr, "idx", 0) > 0) fill = BaseColor(fr.Elements().FirstOrDefault(), ctx);
            }
            s.FillColor = fill;

            Color line = Color.Empty;
            float lw = 0.75f;
            var ln = spPr != null ? spPr.Element(A + "ln") : null;
            bool lineSet = false;
            if (ln != null)
            {
                if (ln.Attribute("w") != null) lw = Math.Max(0.25f, L(ln, "w", 9525) / Emu);
                if (ln.Element(A + "noFill") != null) lineSet = true;
                else
                {
                    var c = FillColor(ln, ctx);
                    if (!c.IsEmpty) { line = c; lineSet = true; }
                }
                var tail = ln.Element(A + "tailEnd");
                var head = ln.Element(A + "headEnd");
                bool tailArrow = tail != null && (string)tail.Attribute("type") != null && (string)tail.Attribute("type") != "none";
                bool headArrow = head != null && (string)head.Attribute("type") != null && (string)head.Attribute("type") != "none";
                if (s.IsLine && (tailArrow || headArrow))
                {
                    s.Kind = ShapeKind.Arrow;
                    if (headArrow && !tailArrow) { s.FlipH = !s.FlipH; s.FlipV = !s.FlipV; }
                }
            }
            if (!lineSet && style != null)
            {
                var lr = style.Element(A + "lnRef");
                if (lr != null && L(lr, "idx", 0) > 0) line = BaseColor(lr.Elements().FirstOrDefault(), ctx);
            }
            s.LineColor = line;
            s.LineWidth = lw;
            if (s.IsLine && s.LineColor.IsEmpty && !lineSet) s.LineColor = Color.Black;

            // Text
            var txBody = e.Element(P + "txBody");
            if (txBody != null && !s.IsLine)
            {
                Color styleFont = Color.Empty;
                var fontRef = style != null ? style.Element(A + "fontRef") : null;
                if (fontRef != null) styleFont = BaseColor(fontRef.Elements().FirstOrDefault(), ctx);
                ReadText(ctx, s, txBody, ph, layoutPh, masterPh, slide.Design, styleFont);
                if (s.Kind == ShapeKind.Rectangle && s.FillColor.IsEmpty && s.LineColor.IsEmpty) s.Kind = ShapeKind.TextBox;
            }
            else if (s.Kind == ShapeKind.Rectangle && s.FillColor.IsEmpty && s.LineColor.IsEmpty && !s.IsPlaceholder)
                return null; // unsichtbar

            if (s.IsPlaceholder && s.Kind == ShapeKind.Rectangle && s.FillColor.IsEmpty && s.LineColor.IsEmpty) s.Kind = ShapeKind.TextBox;
            if (s.IsPlaceholder && s.Paragraphs.Count == 0) s.Paragraphs.Add(new TextParagraph(""));
            if (s.Placeholder == PlaceholderKind.None && s.Kind == ShapeKind.TextBox && !s.HasText) return null;
            return s;
        }

        private static PictureElement ReadPicture(Ctx ctx, XElement e, SlidePart part, Mapper map)
        {
            var blipFill = e.Element(P + "blipFill");
            if (blipFill == null) return null;
            var data = ReadBlip(blipFill, part);
            if (data == null) return null;
            var ph = GetPh(e);
            var bounds = ReadXfrm(GetXfrm(e));
            if (!bounds.HasValue && ph != null)
            {
                var lp = FindInherited(ctx.LayoutRoot, ph, false) ?? FindInherited(ctx.MasterRoot, ph, true);
                if (lp != null) bounds = ReadXfrm(GetXfrm(lp));
            }
            if (!bounds.HasValue) return null;
            var b = bounds.Value;
            if (map != null) b = map(b);
            var pic = new PictureElement { Data = data, Bounds = b };
            var ln = e.Element(P + "spPr") != null ? e.Element(P + "spPr").Element(A + "ln") : null;
            if (ln != null && ln.Element(A + "noFill") == null)
            {
                var c = FillColor(ln, ctx);
                if (!c.IsEmpty) { pic.LineColor = c; pic.LineWidth = Math.Max(0.25f, L(ln, "w", 9525) / Emu); }
            }
            return pic;
        }

        // ------------------------------------------------------------------
        // Text
        // ------------------------------------------------------------------

        private static XElement LevelPr(XElement lstStyle, int level)
        {
            if (lstStyle == null) return null;
            return lstStyle.Element(A + ("lvl" + (level + 1) + "pPr"));
        }

        private static XElement ListStyleOf(XElement shape)
        {
            if (shape == null) return null;
            var tx = shape.Element(P + "txBody");
            return tx != null ? tx.Element(A + "lstStyle") : null;
        }

        private static XElement BodyPrOf(XElement shape)
        {
            if (shape == null) return null;
            var tx = shape.Element(P + "txBody");
            return tx != null ? tx.Element(A + "bodyPr") : null;
        }

        private static void ReadText(Ctx ctx, ShapeElement s, XElement txBody, PhInfo ph, XElement layoutPh, XElement masterPh, DesignTemplate design, Color styleFont)
        {
            var bodyPrs = new[] { txBody.Element(A + "bodyPr"), BodyPrOf(layoutPh), BodyPrOf(masterPh) };
            var anchor = bodyPrs.Where(b => b != null).Select(b => (string)b.Attribute("anchor")).FirstOrDefault(a => a != null);
            s.Anchor = anchor == "ctr" ? VerticalAnchor.Middle : anchor == "b" ? VerticalAnchor.Bottom : VerticalAnchor.Top;
            if (ph == null && anchor == null && s.Kind != ShapeKind.Rectangle) s.Anchor = VerticalAnchor.Top;
            if (ph == null && anchor == null && s.Kind != ShapeKind.TextBox && txBody.Parent != null && txBody.Parent.Element(P + "style") != null) s.Anchor = VerticalAnchor.Middle;
            var wrap = bodyPrs.Where(b => b != null).Select(b => (string)b.Attribute("wrap")).FirstOrDefault(a => a != null);
            s.WordWrap = wrap != "none";
            var bp = txBody.Element(A + "bodyPr");
            s.AutoGrow = bp != null && bp.Element(A + "spAutoFit") != null && ph == null;
            float fontScale = 1f;
            var norm = bp != null ? bp.Element(A + "normAutofit") : null;
            if (norm != null && norm.Attribute("fontScale") != null) fontScale = Math.Max(0.1f, L(norm, "fontScale", 100000) / 100000f);

            // Kette der Listenformatvorlagen je Ebene
            XElement txStyles = ctx.MasterRoot != null ? ctx.MasterRoot.Element(P + "txStyles") : null;
            XElement masterStyle = null;
            if (txStyles != null)
            {
                if (ph == null) masterStyle = null;
                else if (ph.Type == "title" || ph.Type == "ctrTitle") masterStyle = txStyles.Element(P + "titleStyle");
                else masterStyle = txStyles.Element(P + "bodyStyle");
            }
            var chainRoots = new List<XElement> { txBody.Element(A + "lstStyle"), ListStyleOf(layoutPh), ListStyleOf(masterPh) };
            if (masterStyle != null) chainRoots.Add(masterStyle);
            if (ph == null)
            {
                chainRoots.Add(ctx.DefaultTextStyle);
                if (txStyles != null) chainRoots.Add(txStyles.Element(P + "otherStyle"));
            }

            s.Paragraphs.Clear();
            foreach (var px in txBody.Elements(A + "p"))
            {
                var pPr = px.Element(A + "pPr");
                int level = pPr != null ? (int)Math.Max(0, Math.Min(8, L(pPr, "lvl", 0))) : 0;
                var chain = new List<XElement>();
                if (pPr != null) chain.Add(pPr);
                foreach (var cr in chainRoots) { var lp = LevelPr(cr, level); if (lp != null) chain.Add(lp); }

                var para = new TextParagraph { Level = level };
                var algn = chain.Select(c => (string)c.Attribute("algn")).FirstOrDefault(a => a != null);
                para.Align = algn == "ctr" ? TextAlign.Center : algn == "r" ? TextAlign.Right : algn == "just" || algn == "dist" ? TextAlign.Justify : TextAlign.Left;
                BulletStyle? bullet = null;
                foreach (var c in chain)
                {
                    if (c.Element(A + "buNone") != null) { bullet = BulletStyle.None; break; }
                    if (c.Element(A + "buChar") != null || c.Element(A + "buBlip") != null) { bullet = BulletStyle.Bullet; break; }
                    if (c.Element(A + "buAutoNum") != null) { bullet = BulletStyle.Number; break; }
                }
                if (s.Placeholder == PlaceholderKind.Title || s.Placeholder == PlaceholderKind.Subtitle) bullet = bullet == BulletStyle.None ? (BulletStyle?)null : bullet;
                var defaultBullet = LayoutEngine.IsBodyLike(s) ? BulletStyle.Bullet : BulletStyle.None;
                para.Bullet = bullet.HasValue && bullet.Value != defaultBullet ? bullet : null;

                var defRPrs = chain.Select(c => c.Element(A + "defRPr")).Where(d => d != null).ToList();
                var pending = new List<XElement>();
                foreach (var child in px.Elements())
                {
                    if (child.Name == A + "r" || child.Name == A + "fld")
                    {
                        var t = child.Element(A + "t");
                        var rPr = child.Element(A + "rPr");
                        bool explicitColor = rPr != null && (rPr.Element(A + "solidFill") != null || rPr.Element(A + "gradFill") != null);
                        var run = MakeRun(ctx, rPr, defRPrs, t != null ? t.Value : "", fontScale);
                        if (!explicitColor && !styleFont.IsEmpty) run.Color = styleFont;
                        para.Runs.Add(run);
                    }
                    else if (child.Name == A + "br")
                    {
                        para.Runs.Add(new TextRun("\v"));
                    }
                }
                if (para.Runs.Count == 0)
                {
                    var end = MakeRun(ctx, px.Element(A + "endParaRPr"), defRPrs, "", fontScale);
                    para.Runs.Add(end);
                }

                // Zeilenumbrüche (a:br) in eigene Absätze aufteilen
                foreach (var split in SplitBreaks(para))
                {
                    foreach (var r in split.Runs)
                    {
                        var resolved = ToResolved(design, s, split, r);
                        LayoutEngine.Store(design, s, split.Level, r, resolved);
                    }
                    split.Normalize();
                    s.Paragraphs.Add(split);
                }
            }
            // abschließende leere Absätze in Platzhaltern entfernen
            while (s.Paragraphs.Count > 1 && s.Paragraphs[s.Paragraphs.Count - 1].IsEmpty) s.Paragraphs.RemoveAt(s.Paragraphs.Count - 1);
        }

        private static IEnumerable<TextParagraph> SplitBreaks(TextParagraph p)
        {
            if (!p.Runs.Any(r => r.Text.Contains("\v"))) { yield return p; yield break; }
            var cur = new TextParagraph { Align = p.Align, Level = p.Level, Bullet = p.Bullet };
            foreach (var r in p.Runs)
            {
                var parts = r.Text.Split('\v');
                for (int i = 0; i < parts.Length; i++)
                {
                    if (i > 0)
                    {
                        if (cur.Runs.Count == 0) cur.Runs.Add(r.CloneEmpty());
                        yield return cur;
                        cur = new TextParagraph { Align = p.Align, Level = p.Level, Bullet = p.Bullet };
                    }
                    var nr = r.Clone();
                    nr.Text = parts[i];
                    cur.Runs.Add(nr);
                }
            }
            if (cur.Runs.Count == 0) cur.Runs.Add(new TextRun());
            yield return cur;
        }

        /// <summary>Zwischenspeicher für die aufgelösten Werte eines Laufs (in TextRun-Feldern, Werte sind gesetzt oder geerbt).</summary>
        private static ResolvedFormat ToResolved(DesignTemplate d, ShapeElement s, TextParagraph p, TextRun r)
        {
            return LayoutEngine.Resolve(d, s, p, r);
        }

        private static TextRun MakeRun(Ctx ctx, XElement rPr, List<XElement> defaults, string text, float fontScale)
        {
            var run = new TextRun(text);
            var all = new List<XElement>();
            if (rPr != null) all.Add(rPr);
            all.AddRange(defaults);

            var sz = all.Select(x => (string)x.Attribute("sz")).FirstOrDefault(v => v != null);
            int szv;
            if (sz != null && int.TryParse(sz, out szv) && szv > 0) run.Size = (float)Math.Round(szv / 100f * fontScale * 2, MidpointRounding.AwayFromZero) / 2f;

            var b = all.Select(x => (string)x.Attribute("b")).FirstOrDefault(v => v != null);
            if (b != null) run.Bold = b == "1" || b == "true";
            var i = all.Select(x => (string)x.Attribute("i")).FirstOrDefault(v => v != null);
            if (i != null) run.Italic = i == "1" || i == "true";
            var u = all.Select(x => (string)x.Attribute("u")).FirstOrDefault(v => v != null);
            if (u != null) run.Underline = u != "none";

            foreach (var x in all)
            {
                if (x.Element(A + "solidFill") != null || x.Element(A + "gradFill") != null)
                {
                    var c = FillColor(x, ctx);
                    if (!c.IsEmpty) { run.Color = c; break; }
                }
            }
            foreach (var x in all)
            {
                var latin = x.Element(A + "latin");
                var face = latin != null ? (string)latin.Attribute("typeface") : null;
                if (string.IsNullOrEmpty(face)) continue;
                if (face.StartsWith("+mj", StringComparison.Ordinal)) face = ctx.MajorFont;
                else if (face.StartsWith("+mn", StringComparison.Ordinal)) face = ctx.MinorFont;
                run.Font = face;
                break;
            }
            return run;
        }

        // ------------------------------------------------------------------
        // Farben
        // ------------------------------------------------------------------

        /// <summary>Farbe einer Füllung (solidFill, gradFill: erste Farbe) innerhalb des Elements.</summary>
        private static Color FillColor(XElement container, Ctx ctx)
        {
            var solid = container.Element(A + "solidFill");
            if (solid != null) return BaseColor(solid.Elements().FirstOrDefault(), ctx);
            var grad = container.Element(A + "gradFill");
            if (grad != null)
            {
                var gs = grad.Descendants(A + "gs").FirstOrDefault();
                if (gs != null) return BaseColor(gs.Elements().FirstOrDefault(), ctx);
            }
            var patt = container.Element(A + "pattFill");
            if (patt != null)
            {
                var fg = patt.Element(A + "fgClr");
                if (fg != null) return BaseColor(fg.Elements().FirstOrDefault(), ctx);
            }
            return Color.Empty;
        }

        private static Color BaseColor(XElement c, Ctx ctx, bool resolveScheme = true)
        {
            if (c == null) return Color.Empty;
            Color baseColor = Color.Empty;
            switch (c.Name.LocalName)
            {
                case "srgbClr":
                    baseColor = BpxFormat.ParseColor((string)c.Attribute("val"));
                    break;
                case "sysClr":
                    baseColor = BpxFormat.ParseColor((string)c.Attribute("lastClr"));
                    if (baseColor.IsEmpty) baseColor = (string)c.Attribute("val") == "window" ? Color.White : Color.Black;
                    break;
                case "schemeClr":
                    if (!resolveScheme) return Color.Empty;
                    {
                        var val = (string)c.Attribute("val") ?? "tx1";
                        string mapped;
                        if (ctx.ClrMap.TryGetValue(val, out mapped)) val = mapped;
                        else if (val == "bg1") val = "lt1";
                        else if (val == "tx1") val = "dk1";
                        else if (val == "bg2") val = "lt2";
                        else if (val == "tx2") val = "dk2";
                        Color sc;
                        if (ctx.Scheme.TryGetValue(val, out sc)) baseColor = sc;
                        else baseColor = val.StartsWith("lt", StringComparison.Ordinal) ? Color.White : Color.Black;
                    }
                    break;
                case "prstClr":
                    {
                        var name = (string)c.Attribute("val") ?? "black";
                        try { baseColor = Color.FromName(char.ToUpperInvariant(name[0]) + name.Substring(1)); } catch { }
                        if (!baseColor.IsKnownColor) baseColor = Color.Black;
                        baseColor = Color.FromArgb(baseColor.R, baseColor.G, baseColor.B);
                    }
                    break;
                case "scrgbClr":
                    baseColor = Color.FromArgb(Pct(c, "r"), Pct(c, "g"), Pct(c, "b"));
                    break;
                case "hslClr":
                    baseColor = FromHsl(L(c, "hue", 0) / 60000.0, L(c, "sat", 0) / 100000.0, L(c, "lum", 0) / 100000.0);
                    break;
                default:
                    return Color.Empty;
            }
            if (baseColor.IsEmpty) return baseColor;
            return ApplyModifiers(baseColor, c);
        }

        private static int Pct(XElement c, string a) { return (int)Math.Max(0, Math.Min(255, L(c, a, 0) / 100000.0 * 255)); }

        private static Color ApplyModifiers(Color c, XElement el)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
            int alpha = 255;
            foreach (var m in el.Elements())
            {
                double v = L(m, "val", 0) / 100000.0;
                switch (m.Name.LocalName)
                {
                    case "lumMod":
                    case "lumOff":
                        {
                            double h, s, l;
                            ToHsl(r, g, b, out h, out s, out l);
                            if (m.Name.LocalName == "lumMod") l *= v; else l += v;
                            l = Math.Max(0, Math.Min(1, l));
                            var nc = FromHsl(h, s, l);
                            r = nc.R / 255.0; g = nc.G / 255.0; b = nc.B / 255.0;
                        }
                        break;
                    case "tint":
                        r = r + (1 - r) * (1 - v); g = g + (1 - g) * (1 - v); b = b + (1 - b) * (1 - v);
                        break;
                    case "shade":
                        r *= v; g *= v; b *= v;
                        break;
                    case "alpha":
                        alpha = (int)Math.Max(0, Math.Min(255, v * 255));
                        break;
                }
            }
            Func<double, int> to = x => (int)Math.Round(Math.Max(0, Math.Min(1, x)) * 255);
            return Color.FromArgb(alpha, to(r), to(g), to(b));
        }

        private static void ToHsl(double r, double g, double b, out double h, out double s, out double l)
        {
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            l = (max + min) / 2;
            if (max - min < 1e-9) { h = 0; s = 0; return; }
            double d = max - min;
            s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
            if (max == r) h = (g - b) / d + (g < b ? 6 : 0);
            else if (max == g) h = (b - r) / d + 2;
            else h = (r - g) / d + 4;
            h *= 60;
        }

        private static Color FromHsl(double h, double s, double l)
        {
            Func<double, double, double, double> hue = (p, q, t) =>
            {
                if (t < 0) t += 1;
                if (t > 1) t -= 1;
                if (t < 1.0 / 6) return p + (q - p) * 6 * t;
                if (t < 0.5) return q;
                if (t < 2.0 / 3) return p + (q - p) * (2.0 / 3 - t) * 6;
                return p;
            };
            double r, g, b;
            if (s < 1e-9) r = g = b = l;
            else
            {
                double q = l < 0.5 ? l * (1 + s) : l + s - l * s, p = 2 * l - q, hh = h / 360.0;
                r = hue(p, q, hh + 1.0 / 3); g = hue(p, q, hh); b = hue(p, q, hh - 1.0 / 3);
            }
            Func<double, int> to = x => (int)Math.Round(Math.Max(0, Math.Min(1, x)) * 255);
            return Color.FromArgb(to(r), to(g), to(b));
        }

        // ------------------------------------------------------------------

        private static long L(XElement e, string name, long def)
        {
            var v = (string)e.Attribute(name);
            long l;
            return v != null && long.TryParse(v, NumberStyles.Integer, Inv, out l) ? l : def;
        }

        private static bool B(XElement e, string name)
        {
            var v = (string)e.Attribute(name);
            return v == "1" || v == "true";
        }
    }
}
