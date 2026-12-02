using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using BenteOffice.Presentation.Model;
using BenteOffice.Presentation.Rendering;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using ModelDoc = BenteOffice.Presentation.Model.PresentationDocument;
using PackageDoc = DocumentFormat.OpenXml.Packaging.PresentationDocument;

namespace BenteOffice.Presentation.IO
{
    /// <summary>
    /// Export nach PowerPoint (.pptx). Das Paket (Teile, Beziehungen, Inhaltstypen) wird mit dem
    /// Open-XML-SDK angelegt, die XML-Inhalte werden direkt geschrieben.
    /// </summary>
    public static class PptxExporter
    {
        internal static readonly XNamespace A = "http://schemas.openxmlformats.org/drawingml/2006/main";
        internal static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        internal static readonly XNamespace P = "http://schemas.openxmlformats.org/presentationml/2006/main";
        internal const string CustomPropertyName = "BentePraesentationFolien";
        private const long Emu = 12700;
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static void Save(ModelDoc pres, string path)
        {
            var tmp = path + ".tmp";
            if (File.Exists(tmp)) File.Delete(tmp);
            try
            {
                using (var doc = PackageDoc.Create(tmp, PresentationDocumentType.Presentation))
                    Write(doc, pres);
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
            finally
            {
                if (File.Exists(tmp)) try { File.Delete(tmp); } catch { }
            }
        }

        private static void Write(PackageDoc doc, ModelDoc pres)
        {
            var presPart = doc.AddPresentationPart();
            var theme = presPart.AddNewPart<ThemePart>();
            Feed(theme, ThemeXml());

            var master = presPart.AddNewPart<SlideMasterPart>();
            master.AddPart(theme);
            var layouts = new Dictionary<SlideLayout, SlideLayoutPart>();
            var standard = DesignCatalog.Get(DesignCatalog.DefaultKey);
            foreach (SlideLayout l in Enum.GetValues(typeof(SlideLayout)))
            {
                var lp = master.AddNewPart<SlideLayoutPart>();
                lp.AddPart(master);
                Feed(lp, LayoutXml(l, standard, pres.SlideSize));
                layouts[l] = lp;
            }
            Feed(master, MasterXml(master, layouts, standard, pres.SlideSize));

            var notesMaster = presPart.AddNewPart<NotesMasterPart>();
            var notesTheme = notesMaster.AddNewPart<ThemePart>();
            Feed(notesTheme, ThemeXml());
            Feed(notesMaster, NotesMasterXml());

            var backgrounds = new Dictionary<string, ImagePart>();
            var pictures = new Dictionary<byte[], ImagePart>();
            var slideIds = new List<string>();
            var info = new StringBuilder();

            foreach (var slide in pres.Slides)
            {
                var sp = presPart.AddNewPart<SlidePart>();
                sp.AddPart(layouts[slide.Layout]);
                var xml = SlideXml(pres, slide, sp, backgrounds, pictures);
                if (!string.IsNullOrWhiteSpace(slide.Notes))
                {
                    var np = sp.AddNewPart<NotesSlidePart>();
                    np.AddPart(sp);
                    np.AddPart(notesMaster);
                    Feed(np, NotesXml(slide.Notes));
                }
                Feed(sp, xml);
                slideIds.Add(presPart.GetIdOfPart(sp));
                if (info.Length > 0) info.Append(';');
                info.Append(slide.DesignKey).Append(',').Append(slide.Layout).Append(',')
                    .Append(slide.Background.IsEmpty ? "-" : Hex(slide.Background));
            }

            Feed(presPart, PresentationXml(pres, presPart.GetIdOfPart(master), presPart.GetIdOfPart(notesMaster), slideIds));

            var custom = doc.AddCustomFilePropertiesPart();
            XNamespace cp = "http://schemas.openxmlformats.org/officeDocument/2006/custom-properties";
            XNamespace vt = "http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes";
            Feed(custom, new XElement(cp + "Properties", new XAttribute(XNamespace.Xmlns + "vt", vt),
                new XElement(cp + "property",
                    new XAttribute("fmtid", "{D5CDD505-2E9C-101B-9397-08002B2CF9AE}"),
                    new XAttribute("pid", 2),
                    new XAttribute("name", CustomPropertyName),
                    new XElement(vt + "lpwstr", info.ToString()))));

            try
            {
                doc.PackageProperties.Title = string.IsNullOrEmpty(pres.Title) ? (pres.Slides.Count > 0 ? pres.Slides[0].TitleText : "") : pres.Title;
                doc.PackageProperties.Creator = string.IsNullOrEmpty(pres.Author) ? Environment.UserName : pres.Author;
                doc.PackageProperties.Created = DateTime.Now;
                doc.PackageProperties.Modified = DateTime.Now;
            }
            catch { }
        }

        private static void Feed(OpenXmlPart part, XElement root)
        {
            using (var ms = new MemoryStream())
            {
                var settings = new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = false };
                using (var w = XmlWriter.Create(ms, settings))
                    new XDocument(new XDeclaration("1.0", "UTF-8", "yes"), root).Save(w);
                ms.Position = 0;
                part.FeedData(ms);
            }
        }

        // ------------------------------------------------------------------
        // Hilfen
        // ------------------------------------------------------------------

        private static long E(float pt) { return (long)Math.Round(pt * Emu); }
        private static string Hex(Color c) { return c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }

        private static XElement Srgb(Color c)
        {
            var x = new XElement(A + "srgbClr", new XAttribute("val", Hex(c)));
            if (c.A < 255) x.Add(new XElement(A + "alpha", new XAttribute("val", (int)(c.A / 255.0 * 100000))));
            return x;
        }

        private static XElement Solid(Color c) { return new XElement(A + "solidFill", Srgb(c)); }

        private static XElement Xfrm(RectangleF b, bool flipH = false, bool flipV = false)
        {
            var x = new XElement(A + "xfrm");
            if (flipH) x.Add(new XAttribute("flipH", 1));
            if (flipV) x.Add(new XAttribute("flipV", 1));
            x.Add(new XElement(A + "off", new XAttribute("x", E(b.X)), new XAttribute("y", E(b.Y))));
            x.Add(new XElement(A + "ext", new XAttribute("cx", Math.Max(0, E(b.Width))), new XAttribute("cy", Math.Max(0, E(b.Height)))));
            return x;
        }

        private static XElement GroupProps()
        {
            return new XElement(P + "grpSpPr",
                new XElement(A + "xfrm",
                    new XElement(A + "off", new XAttribute("x", 0), new XAttribute("y", 0)),
                    new XElement(A + "ext", new XAttribute("cx", 0), new XAttribute("cy", 0)),
                    new XElement(A + "chOff", new XAttribute("x", 0), new XAttribute("y", 0)),
                    new XElement(A + "chExt", new XAttribute("cx", 0), new XAttribute("cy", 0))));
        }

        private static XElement TreeStart()
        {
            return new XElement(P + "spTree",
                new XElement(P + "nvGrpSpPr",
                    new XElement(P + "cNvPr", new XAttribute("id", 1), new XAttribute("name", "")),
                    new XElement(P + "cNvGrpSpPr"),
                    new XElement(P + "nvPr")),
                GroupProps());
        }

        private static XElement Root(XName name)
        {
            return new XElement(name,
                new XAttribute(XNamespace.Xmlns + "a", A),
                new XAttribute(XNamespace.Xmlns + "r", R),
                new XAttribute(XNamespace.Xmlns + "p", P));
        }

        private static string CleanText(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            foreach (var ch in s)
                if (ch == '\t' || ch >= 0x20 && ch != 0xFFFE && ch != 0xFFFF) sb.Append(ch);
            return sb.ToString();
        }

        internal static string PlaceholderType(PlaceholderKind k, SlideLayout layout)
        {
            switch (k)
            {
                case PlaceholderKind.Title: return layout == SlideLayout.TitleSlide ? "ctrTitle" : "title";
                case PlaceholderKind.Subtitle: return "subTitle";
                default: return null;
            }
        }

        private static XElement Ph(PlaceholderKind k, SlideLayout layout)
        {
            var ph = new XElement(P + "ph");
            var type = PlaceholderType(k, layout);
            if (type != null) ph.Add(new XAttribute("type", type));
            if (k == PlaceholderKind.Subtitle || k == PlaceholderKind.Body) ph.Add(new XAttribute("idx", 1));
            if (k == PlaceholderKind.Body2) ph.Add(new XAttribute("idx", 2));
            if (k == PlaceholderKind.Body && layout == SlideLayout.TwoColumns) ph.Add(new XAttribute("sz", "half"));
            if (k == PlaceholderKind.Body2) ph.Add(new XAttribute("sz", "half"));
            return ph;
        }

        // ------------------------------------------------------------------
        // Folien
        // ------------------------------------------------------------------

        private static XElement SlideXml(ModelDoc pres, Slide slide, SlidePart part, Dictionary<string, ImagePart> backgrounds, Dictionary<byte[], ImagePart> pictures)
        {
            var design = slide.Design;
            var cSld = new XElement(P + "cSld");

            // Hintergrund: einfache Designs als Volltonfarbe, sonst als Bild (Verlauf + Zierelemente)
            var bgPr = new XElement(P + "bgPr");
            if (design.IsPlain || (!slide.Background.IsEmpty && design.Accent == AccentStyle.None))
            {
                bgPr.Add(Solid(slide.Background.IsEmpty ? design.BackTop : slide.Background));
            }
            else
            {
                var key = design.Key + "|" + Hex(slide.Background) + slide.Background.IsEmpty + "|" + slide.Layout + "|" + pres.Width + "x" + pres.Height;
                ImagePart img;
                if (!backgrounds.TryGetValue(key, out img))
                {
                    img = part.AddImagePart(ImagePartType.Png);
                    using (var ms = new MemoryStream())
                    {
                        int w = 1600, h = (int)Math.Round(w * pres.Height / pres.Width);
                        using (var bmp = new Bitmap(w, h))
                        {
                            using (var g = Graphics.FromImage(bmp))
                            {
                                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                                g.ScaleTransform(w / pres.Width, w / pres.Width);
                                design.DrawBackground(g, pres.SlideSize, slide.Layout == SlideLayout.TitleSlide, slide.Background);
                            }
                            bmp.Save(ms, ImageFormat.Png);
                        }
                        ms.Position = 0;
                        img.FeedData(ms);
                    }
                    backgrounds[key] = img;
                }
                else part.AddPart(img);
                bgPr.Add(new XElement(A + "blipFill", new XAttribute("dpi", 0), new XAttribute("rotWithShape", 1),
                    new XElement(A + "blip", new XAttribute(R + "embed", part.GetIdOfPart(img))),
                    new XElement(A + "srcRect"),
                    new XElement(A + "stretch", new XElement(A + "fillRect"))));
            }
            bgPr.Add(new XElement(A + "effectLst"));
            cSld.Add(new XElement(P + "bg", bgPr));

            var tree = TreeStart();
            int id = 2;
            foreach (var e in slide.Elements)
            {
                var sh = e as ShapeElement;
                if (sh != null) { tree.Add(ShapeXml(design, slide.Layout, sh, id, ShapeName(sh, id))); id++; continue; }
                var pic = e as PictureElement;
                if (pic != null && pic.Data != null)
                {
                    ImagePart ip;
                    if (!pictures.TryGetValue(pic.Data, out ip))
                    {
                        ip = part.AddImagePart(ImageTypeFor(pic.Extension));
                        using (var ms = new MemoryStream(pic.Data)) ip.FeedData(ms);
                        pictures[pic.Data] = ip;
                    }
                    else
                    {
                        try { part.AddPart(ip); } catch (InvalidOperationException) { }
                    }
                    tree.Add(PictureXml(pic, id, part.GetIdOfPart(ip)));
                    id++;
                }
            }
            cSld.Add(tree);

            var root = Root(P + "sld");
            root.Add(cSld);
            root.Add(new XElement(P + "clrMapOvr", new XElement(A + "masterClrMapping")));
            var tr = TransitionXml(slide);
            if (tr != null) root.Add(tr);
            return root;
        }

        private static ImagePartType ImageTypeFor(string ext)
        {
            switch (ext)
            {
                case ".jpg": return ImagePartType.Jpeg;
                case ".gif": return ImagePartType.Gif;
                case ".bmp": return ImagePartType.Bmp;
                case ".tif": return ImagePartType.Tiff;
                case ".emf": return ImagePartType.Emf;
                case ".wmf": return ImagePartType.Wmf;
                default: return ImagePartType.Png;
            }
        }

        private static string ShapeName(ShapeElement s, int id)
        {
            switch (s.Placeholder)
            {
                case PlaceholderKind.Title: return "Titel " + (id - 1);
                case PlaceholderKind.Subtitle: return "Untertitel " + (id - 1);
                case PlaceholderKind.Body:
                case PlaceholderKind.Body2: return "Textplatzhalter " + (id - 1);
            }
            return ModelNames.Shape(s.Kind) + " " + (id - 1);
        }

        private static string Preset(ShapeKind k)
        {
            switch (k)
            {
                case ShapeKind.RoundedRectangle: return "roundRect";
                case ShapeKind.Ellipse: return "ellipse";
                case ShapeKind.Triangle: return "triangle";
                case ShapeKind.BlockArrow: return "rightArrow";
                case ShapeKind.Line:
                case ShapeKind.Arrow: return "line";
                default: return "rect";
            }
        }

        private static XElement ShapeXml(DesignTemplate design, SlideLayout layout, ShapeElement s, int id, string name)
        {
            var cNvSpPr = new XElement(P + "cNvSpPr");
            if (s.IsPlaceholder) cNvSpPr.Add(new XElement(A + "spLocks", new XAttribute("noGrp", 1)));
            else if (s.Kind == ShapeKind.TextBox) cNvSpPr.Add(new XAttribute("txBox", 1));
            var nvPr = new XElement(P + "nvPr");
            if (s.IsPlaceholder) nvPr.Add(Ph(s.Placeholder, layout));

            var spPr = new XElement(P + "spPr");
            bool flipV = s.FlipV && (s.IsLine || s.Kind == ShapeKind.Triangle);
            bool flipH = s.FlipH && (s.IsLine || s.Kind == ShapeKind.BlockArrow);
            spPr.Add(Xfrm(s.Bounds, flipH, flipV));
            spPr.Add(new XElement(A + "prstGeom", new XAttribute("prst", Preset(s.Kind)), new XElement(A + "avLst")));
            if (!s.IsLine) spPr.Add(s.FillColor.IsEmpty ? new XElement(A + "noFill") : Solid(s.FillColor));
            var ln = new XElement(A + "ln");
            if (!s.LineColor.IsEmpty && s.LineWidth > 0)
            {
                ln.Add(new XAttribute("w", E(s.LineWidth)));
                ln.Add(Solid(s.LineColor));
                if (s.Kind == ShapeKind.Arrow) ln.Add(new XElement(A + "tailEnd", new XAttribute("type", "triangle")));
            }
            else ln.Add(new XElement(A + "noFill"));
            spPr.Add(ln);

            var sp = new XElement(P + "sp",
                new XElement(P + "nvSpPr",
                    new XElement(P + "cNvPr", new XAttribute("id", id), new XAttribute("name", name)),
                    cNvSpPr, nvPr),
                spPr);

            if (!s.IsLine && (s.Paragraphs.Count > 0 || s.IsPlaceholder))
                sp.Add(TextBodyXml(design, s));
            return sp;
        }

        private static XElement TextBodyXml(DesignTemplate design, ShapeElement s)
        {
            var bodyPr = new XElement(A + "bodyPr", new XAttribute("rtlCol", 0));
            if (!s.WordWrap) bodyPr.Add(new XAttribute("wrap", "none"));
            bodyPr.Add(new XAttribute("anchor", s.Anchor == VerticalAnchor.Middle ? "ctr" : s.Anchor == VerticalAnchor.Bottom ? "b" : "t"));
            bodyPr.Add(s.AutoGrow ? new XElement(A + "spAutoFit") : new XElement(A + "noAutofit"));
            var body = new XElement(P + "txBody", bodyPr, new XElement(A + "lstStyle"));

            bool bodyLike = LayoutEngine.IsBodyLike(s);
            var paragraphs = s.Paragraphs.Count > 0 ? s.Paragraphs : new List<TextParagraph> { new TextParagraph() };
            foreach (var p in paragraphs)
            {
                var px = new XElement(A + "p");
                var pPr = new XElement(A + "pPr");
                var bullet = LayoutEngine.EffectiveBullet(s, p);
                var firstRun = p.Runs.FirstOrDefault(r => r.Text.Length > 0) ?? p.Runs.FirstOrDefault();
                var firstFmt = LayoutEngine.Resolve(design, s, p, firstRun);
                float indent = p.Level * LayoutEngine.LevelIndent;
                if (bullet != BulletStyle.None)
                {
                    float hang = Math.Max(firstFmt.Size * 0.85f, 18f);
                    pPr.Add(new XAttribute("marL", E(indent + hang)), new XAttribute("indent", -E(hang)));
                }
                else if (indent > 0 || bodyLike) pPr.Add(new XAttribute("marL", E(indent)), new XAttribute("indent", 0));
                if (p.Level > 0) pPr.Add(new XAttribute("lvl", Math.Min(8, p.Level)));
                pPr.Add(new XAttribute("algn", p.Align == TextAlign.Center ? "ctr" : p.Align == TextAlign.Right ? "r" : p.Align == TextAlign.Justify ? "just" : "l"));
                if (bodyLike) pPr.Add(new XElement(A + "spcBef", new XElement(A + "spcPct", new XAttribute("val", 20000))));
                if (bullet == BulletStyle.Bullet)
                {
                    var bc = design.BulletColor.IsEmpty ? firstFmt.Color : design.BulletColor;
                    if (firstRun != null && !firstRun.Color.IsEmpty) bc = firstRun.Color;
                    char ch = LayoutEngine.BulletCharFor(design, p.Level);
                    pPr.Add(new XElement(A + "buClr", Srgb(bc)));
                    pPr.Add(new XElement(A + "buFont", new XAttribute("typeface", "Arial")));
                    pPr.Add(new XElement(A + "buChar", new XAttribute("char", ch.ToString())));
                }
                else if (bullet == BulletStyle.Number)
                {
                    pPr.Add(new XElement(A + "buFont", new XAttribute("typeface", "+mj-lt")));
                    pPr.Add(new XElement(A + "buAutoNum", new XAttribute("type", "arabicPeriod")));
                }
                else pPr.Add(new XElement(A + "buNone"));
                px.Add(pPr);

                foreach (var r in p.Runs)
                {
                    if (string.IsNullOrEmpty(r.Text)) continue;
                    var f = LayoutEngine.Resolve(design, s, p, r);
                    px.Add(new XElement(A + "r", RunProps(A + "rPr", f), new XElement(A + "t", CleanText(r.Text))));
                }
                px.Add(RunProps(A + "endParaRPr", firstFmt));
                body.Add(px);
            }
            return body;
        }

        private static XElement RunProps(XName name, ResolvedFormat f)
        {
            var x = new XElement(name, new XAttribute("lang", "de-DE"),
                new XAttribute("sz", (int)Math.Round(Math.Max(1, Math.Min(4000, f.Size)) * 100)),
                new XAttribute("b", f.Bold ? 1 : 0),
                new XAttribute("i", f.Italic ? 1 : 0));
            if (f.Underline) x.Add(new XAttribute("u", "sng"));
            x.Add(new XAttribute("dirty", 0));
            x.Add(Solid(f.Color));
            x.Add(new XElement(A + "latin", new XAttribute("typeface", f.Font ?? "Arial")));
            x.Add(new XElement(A + "cs", new XAttribute("typeface", f.Font ?? "Arial")));
            return x;
        }

        private static XElement PictureXml(PictureElement pic, int id, string relId)
        {
            var spPr = new XElement(P + "spPr", Xfrm(pic.Bounds), new XElement(A + "prstGeom", new XAttribute("prst", "rect"), new XElement(A + "avLst")));
            if (!pic.LineColor.IsEmpty && pic.LineWidth > 0)
                spPr.Add(new XElement(A + "ln", new XAttribute("w", E(pic.LineWidth)), Solid(pic.LineColor)));
            return new XElement(P + "pic",
                new XElement(P + "nvPicPr",
                    new XElement(P + "cNvPr", new XAttribute("id", id), new XAttribute("name", "Grafik " + (id - 1))),
                    new XElement(P + "cNvPicPr", new XElement(A + "picLocks", new XAttribute("noChangeAspect", 1))),
                    new XElement(P + "nvPr")),
                new XElement(P + "blipFill",
                    new XElement(A + "blip", new XAttribute(R + "embed", relId)),
                    new XElement(A + "stretch", new XElement(A + "fillRect"))),
                spPr);
        }

        private static XElement TransitionXml(Slide s)
        {
            if (s.Transition == TransitionKind.None && s.AdvanceOnClick && s.AdvanceAfter <= 0) return null;
            var tr = new XElement(P + "transition",
                new XAttribute("spd", s.TransitionSpeed == TransitionSpeed.Fast ? "fast" : s.TransitionSpeed == TransitionSpeed.Slow ? "slow" : "med"));
            if (!s.AdvanceOnClick) tr.Add(new XAttribute("advClick", 0));
            if (s.AdvanceAfter > 0) tr.Add(new XAttribute("advTm", (int)Math.Round(s.AdvanceAfter * 1000)));
            switch (s.Transition)
            {
                case TransitionKind.Fade: tr.Add(new XElement(P + "fade")); break;
                case TransitionKind.WipeLeft: tr.Add(new XElement(P + "wipe", new XAttribute("dir", "l"))); break;
                case TransitionKind.WipeDown: tr.Add(new XElement(P + "wipe", new XAttribute("dir", "d"))); break;
                case TransitionKind.PushLeft: tr.Add(new XElement(P + "push", new XAttribute("dir", "l"))); break;
                case TransitionKind.PushUp: tr.Add(new XElement(P + "push", new XAttribute("dir", "u"))); break;
                case TransitionKind.CoverLeft: tr.Add(new XElement(P + "cover", new XAttribute("dir", "l"))); break;
                case TransitionKind.Dissolve: tr.Add(new XElement(P + "dissolve")); break;
                case TransitionKind.Circle: tr.Add(new XElement(P + "circle")); break;
                case TransitionKind.Blinds: tr.Add(new XElement(P + "blinds", new XAttribute("dir", "horz"))); break;
                case TransitionKind.Checkerboard: tr.Add(new XElement(P + "checker", new XAttribute("dir", "horz"))); break;
            }
            return tr;
        }

        private static XElement NotesXml(string notes)
        {
            var body = new XElement(P + "txBody", new XElement(A + "bodyPr"), new XElement(A + "lstStyle"));
            foreach (var line in notes.Replace("\r\n", "\n").Split('\n'))
            {
                var p = new XElement(A + "p");
                if (line.Length > 0) p.Add(new XElement(A + "r", new XElement(A + "rPr", new XAttribute("lang", "de-DE"), new XAttribute("dirty", 0)), new XElement(A + "t", CleanText(line))));
                p.Add(new XElement(A + "endParaRPr", new XAttribute("lang", "de-DE"), new XAttribute("dirty", 0)));
                body.Add(p);
            }
            var tree = TreeStart();
            tree.Add(new XElement(P + "sp",
                new XElement(P + "nvSpPr",
                    new XElement(P + "cNvPr", new XAttribute("id", 2), new XAttribute("name", "Folienbildplatzhalter 1")),
                    new XElement(P + "cNvSpPr", new XElement(A + "spLocks", new XAttribute("noGrp", 1), new XAttribute("noRot", 1), new XAttribute("noChangeAspect", 1))),
                    new XElement(P + "nvPr", new XElement(P + "ph", new XAttribute("type", "sldImg")))),
                new XElement(P + "spPr")));
            tree.Add(new XElement(P + "sp",
                new XElement(P + "nvSpPr",
                    new XElement(P + "cNvPr", new XAttribute("id", 3), new XAttribute("name", "Notizenplatzhalter 2")),
                    new XElement(P + "cNvSpPr", new XElement(A + "spLocks", new XAttribute("noGrp", 1))),
                    new XElement(P + "nvPr", new XElement(P + "ph", new XAttribute("type", "body"), new XAttribute("idx", 1)))),
                new XElement(P + "spPr"),
                body));
            var root = Root(P + "notes");
            root.Add(new XElement(P + "cSld", tree));
            root.Add(new XElement(P + "clrMapOvr", new XElement(A + "masterClrMapping")));
            return root;
        }

        // ------------------------------------------------------------------
        // Präsentation, Master, Layouts, Design (Theme)
        // ------------------------------------------------------------------

        private static XElement PresentationXml(ModelDoc pres, string masterRel, string notesMasterRel, List<string> slideRels)
        {
            var root = Root(P + "presentation");
            root.Add(new XAttribute("saveSubsetFonts", 1));
            root.Add(new XElement(P + "sldMasterIdLst", new XElement(P + "sldMasterId", new XAttribute("id", 2147483648L), new XAttribute(R + "id", masterRel))));
            root.Add(new XElement(P + "notesMasterIdLst", new XElement(P + "notesMasterId", new XAttribute(R + "id", notesMasterRel))));
            var ids = new XElement(P + "sldIdLst");
            uint sid = 256;
            foreach (var rel in slideRels) ids.Add(new XElement(P + "sldId", new XAttribute("id", sid++), new XAttribute(R + "id", rel)));
            if (slideRels.Count > 0) root.Add(ids);
            long cx = Math.Max(914400, Math.Min(51206400, E(pres.Width)));
            long cy = Math.Max(914400, Math.Min(51206400, E(pres.Height)));
            var sz = new XElement(P + "sldSz", new XAttribute("cx", cx), new XAttribute("cy", cy));
            if (cx == 9144000 && cy == 6858000) sz.Add(new XAttribute("type", "screen4x3"));
            root.Add(sz);
            root.Add(new XElement(P + "notesSz", new XAttribute("cx", 6858000), new XAttribute("cy", 9144000)));
            var dts = new XElement(P + "defaultTextStyle", new XElement(A + "defPPr", new XElement(A + "defRPr", new XAttribute("lang", "de-DE"))));
            for (int i = 1; i <= 5; i++)
                dts.Add(LevelProps(i, "l", (i - 1) * 457200, 0, 1800, "tx1", "+mn-lt", false));
            root.Add(dts);
            return root;
        }

        private static XElement LevelProps(int level, string algn, long marL, long indent, int sz, string scheme, string font, bool bullet, string bulletChar = "•")
        {
            var x = new XElement(A + ("lvl" + level + "pPr"),
                new XAttribute("marL", marL), new XAttribute("indent", indent), new XAttribute("algn", algn),
                new XAttribute("defTabSz", 914400), new XAttribute("rtl", 0), new XAttribute("eaLnBrk", 1),
                new XAttribute("latinLnBrk", 0), new XAttribute("hangingPunct", 1));
            if (bullet)
            {
                x.Add(new XElement(A + "spcBef", new XElement(A + "spcPct", new XAttribute("val", 20000))));
                x.Add(new XElement(A + "buFont", new XAttribute("typeface", "Arial")));
                x.Add(new XElement(A + "buChar", new XAttribute("char", bulletChar)));
            }
            else if (scheme == "tx1" && font == "+mj-lt")
            {
                x.Add(new XElement(A + "spcBef", new XElement(A + "spcPct", new XAttribute("val", 0))));
                x.Add(new XElement(A + "buNone"));
            }
            x.Add(new XElement(A + "defRPr", new XAttribute("sz", sz), new XAttribute("kern", 1200),
                new XElement(A + "solidFill", new XElement(A + "schemeClr", new XAttribute("val", scheme))),
                new XElement(A + "latin", new XAttribute("typeface", font)),
                new XElement(A + "ea", new XAttribute("typeface", font.Replace("lt", "ea"))),
                new XElement(A + "cs", new XAttribute("typeface", font.Replace("lt", "cs")))));
            return x;
        }

        private static XElement PlaceholderShapeXml(int id, string name, PlaceholderKind kind, SlideLayout layout, RectangleF bounds, string prompt)
        {
            var anchor = kind == PlaceholderKind.Title ? "ctr" : "t";
            return new XElement(P + "sp",
                new XElement(P + "nvSpPr",
                    new XElement(P + "cNvPr", new XAttribute("id", id), new XAttribute("name", name)),
                    new XElement(P + "cNvSpPr", new XElement(A + "spLocks", new XAttribute("noGrp", 1))),
                    new XElement(P + "nvPr", Ph(kind, layout))),
                new XElement(P + "spPr", Xfrm(bounds)),
                new XElement(P + "txBody",
                    new XElement(A + "bodyPr", new XAttribute("anchor", anchor)),
                    new XElement(A + "lstStyle"),
                    new XElement(A + "p",
                        new XElement(A + "r", new XElement(A + "rPr", new XAttribute("lang", "de-DE")), new XElement(A + "t", prompt)),
                        new XElement(A + "endParaRPr", new XAttribute("lang", "de-DE")))));
        }

        private static XElement MasterXml(SlideMasterPart master, Dictionary<SlideLayout, SlideLayoutPart> layouts, DesignTemplate design, SizeF size)
        {
            var tree = TreeStart();
            tree.Add(PlaceholderShapeXml(2, "Titelplatzhalter 1", PlaceholderKind.Title, SlideLayout.TitleAndText,
                LayoutEngine.PlaceholderRect(design, size, SlideLayout.TitleAndText, PlaceholderKind.Title), "Titelmasterformat durch Klicken bearbeiten"));
            var bodyPh = PlaceholderShapeXml(3, "Textplatzhalter 2", PlaceholderKind.Body, SlideLayout.TitleAndText,
                LayoutEngine.PlaceholderRect(design, size, SlideLayout.TitleAndText, PlaceholderKind.Body), "Textmasterformat bearbeiten");
            // im Master ist der Textplatzhalter vom Typ "body"
            var ph = bodyPh.Descendants(P + "ph").First();
            ph.SetAttributeValue("type", "body");
            tree.Add(bodyPh);

            var root = Root(P + "sldMaster");
            root.Add(new XElement(P + "cSld",
                new XElement(P + "bg", new XElement(P + "bgRef", new XAttribute("idx", 1001), new XElement(A + "schemeClr", new XAttribute("val", "bg1")))),
                tree));
            root.Add(ClrMap(P + "clrMap"));
            var ids = new XElement(P + "sldLayoutIdLst");
            uint lid = 2147483649;
            foreach (var kv in layouts)
                ids.Add(new XElement(P + "sldLayoutId", new XAttribute("id", lid++), new XAttribute(R + "id", master.GetIdOfPart(kv.Value))));
            root.Add(ids);

            var title = new XElement(P + "titleStyle", LevelProps(1, "ctr", 0, 0, 4400, "tx1", "+mj-lt", false));
            var body = new XElement(P + "bodyStyle");
            int[] sizes = { 3200, 2800, 2400, 2000, 2000, 2000, 2000, 2000, 2000 };
            string[] chars = { "•", "–", "•", "–", "»", "•", "•", "•", "•" };
            for (int i = 1; i <= 9; i++)
            {
                long hang = 342900;
                body.Add(LevelProps(i, "l", (i - 1) * 457200 + hang, -hang, sizes[i - 1], "tx1", "+mn-lt", true, chars[i - 1]));
            }
            var other = new XElement(P + "otherStyle", new XElement(A + "defPPr", new XElement(A + "defRPr", new XAttribute("lang", "de-DE"))));
            for (int i = 1; i <= 9; i++) other.Add(LevelProps(i, "l", (i - 1) * 457200, 0, 1800, "tx1", "+mn-lt", false));
            root.Add(new XElement(P + "txStyles", title, body, other));
            return root;
        }

        private static XElement ClrMap(XName name)
        {
            return new XElement(name,
                new XAttribute("bg1", "lt1"), new XAttribute("tx1", "dk1"), new XAttribute("bg2", "lt2"), new XAttribute("tx2", "dk2"),
                new XAttribute("accent1", "accent1"), new XAttribute("accent2", "accent2"), new XAttribute("accent3", "accent3"),
                new XAttribute("accent4", "accent4"), new XAttribute("accent5", "accent5"), new XAttribute("accent6", "accent6"),
                new XAttribute("hlink", "hlink"), new XAttribute("folHlink", "folHlink"));
        }

        private static XElement LayoutXml(SlideLayout layout, DesignTemplate design, SizeF size)
        {
            string type;
            switch (layout)
            {
                case SlideLayout.TitleSlide: type = "title"; break;
                case SlideLayout.TitleOnly: type = "titleOnly"; break;
                case SlideLayout.Blank: type = "blank"; break;
                case SlideLayout.TwoColumns: type = "twoObj"; break;
                default: type = "obj"; break;
            }
            var tree = TreeStart();
            int id = 2;
            foreach (var k in LayoutEngine.PlaceholdersOf(layout))
            {
                string prompt = k == PlaceholderKind.Title ? "Titelmasterformat durch Klicken bearbeiten" : k == PlaceholderKind.Subtitle ? "Formatvorlage des Untertitelmasters durch Klicken bearbeiten" : "Textmasterformat bearbeiten";
                string name = k == PlaceholderKind.Title ? "Titel " + (id - 1) : k == PlaceholderKind.Subtitle ? "Untertitel " + (id - 1) : "Inhaltsplatzhalter " + (id - 1);
                var sp = PlaceholderShapeXml(id, name, k, layout, LayoutEngine.PlaceholderRect(design, size, layout, k), prompt);
                if (k == PlaceholderKind.Subtitle)
                {
                    // Untertitel: zentriert, ohne Aufzählungszeichen
                    var lst = sp.Descendants(A + "lstStyle").First();
                    lst.Add(new XElement(A + "lvl1pPr", new XAttribute("marL", 0), new XAttribute("indent", 0), new XAttribute("algn", "ctr"),
                        new XElement(A + "buNone"),
                        new XElement(A + "defRPr", new XAttribute("sz", 3200))));
                }
                tree.Add(sp);
                id++;
            }
            var root = Root(P + "sldLayout");
            root.Add(new XAttribute("type", type), new XAttribute("preserve", 1));
            root.Add(new XElement(P + "cSld", new XAttribute("name", ModelNames.Layout(layout)), tree));
            root.Add(new XElement(P + "clrMapOvr", new XElement(A + "masterClrMapping")));
            return root;
        }

        private static XElement NotesMasterXml()
        {
            var tree = TreeStart();
            tree.Add(new XElement(P + "sp",
                new XElement(P + "nvSpPr",
                    new XElement(P + "cNvPr", new XAttribute("id", 2), new XAttribute("name", "Folienbildplatzhalter 1")),
                    new XElement(P + "cNvSpPr", new XElement(A + "spLocks", new XAttribute("noGrp", 1), new XAttribute("noRot", 1), new XAttribute("noChangeAspect", 1))),
                    new XElement(P + "nvPr", new XElement(P + "ph", new XAttribute("type", "sldImg"), new XAttribute("idx", 2)))),
                new XElement(P + "spPr", Xfrm(new RectangleF(90, 54, 360, 270)), new XElement(A + "prstGeom", new XAttribute("prst", "rect"), new XElement(A + "avLst")),
                    new XElement(A + "noFill"), new XElement(A + "ln", new XAttribute("w", 12700), Solid(Color.Black)))));
            tree.Add(new XElement(P + "sp",
                new XElement(P + "nvSpPr",
                    new XElement(P + "cNvPr", new XAttribute("id", 3), new XAttribute("name", "Notizenplatzhalter 2")),
                    new XElement(P + "cNvSpPr", new XElement(A + "spLocks", new XAttribute("noGrp", 1))),
                    new XElement(P + "nvPr", new XElement(P + "ph", new XAttribute("type", "body"), new XAttribute("sz", "quarter"), new XAttribute("idx", 3)))),
                new XElement(P + "spPr", Xfrm(new RectangleF(54, 342, 432, 324)), new XElement(A + "prstGeom", new XAttribute("prst", "rect"), new XElement(A + "avLst"))),
                new XElement(P + "txBody", new XElement(A + "bodyPr"), new XElement(A + "lstStyle"),
                    new XElement(A + "p", new XElement(A + "r", new XElement(A + "rPr", new XAttribute("lang", "de-DE")), new XElement(A + "t", "Textmasterformat bearbeiten"))))));
            var root = Root(P + "notesMaster");
            root.Add(new XElement(P + "cSld",
                new XElement(P + "bg", new XElement(P + "bgRef", new XAttribute("idx", 1001), new XElement(A + "schemeClr", new XAttribute("val", "bg1")))),
                tree));
            root.Add(ClrMap(P + "clrMap"));
            root.Add(new XElement(P + "notesStyle", LevelProps(1, "l", 0, 0, 1200, "tx1", "+mn-lt", false)));
            return root;
        }

        private static XElement ThemeXml()
        {
            Func<string, string, XElement> c = (name, hex) => new XElement(A + name, new XElement(A + "srgbClr", new XAttribute("val", hex)));
            Func<XElement> phSolid = () => new XElement(A + "solidFill", new XElement(A + "schemeClr", new XAttribute("val", "phClr")));
            Func<string, XElement> font = face => new XElement(A + "latin", new XAttribute("typeface", face));
            return new XElement(A + "theme", new XAttribute(XNamespace.Xmlns + "a", A), new XAttribute("name", "Bente"),
                new XElement(A + "themeElements",
                    new XElement(A + "clrScheme", new XAttribute("name", "Bente"),
                        new XElement(A + "dk1", new XElement(A + "sysClr", new XAttribute("val", "windowText"), new XAttribute("lastClr", "000000"))),
                        new XElement(A + "lt1", new XElement(A + "sysClr", new XAttribute("val", "window"), new XAttribute("lastClr", "FFFFFF"))),
                        c("dk2", "1F3864"), c("lt2", "EEECE1"),
                        c("accent1", "3366CC"), c("accent2", "FF9900"), c("accent3", "33996B"),
                        c("accent4", "8064A2"), c("accent5", "4BACC6"), c("accent6", "C0504D"),
                        c("hlink", "0000FF"), c("folHlink", "800080")),
                    new XElement(A + "fontScheme", new XAttribute("name", "Bente"),
                        new XElement(A + "majorFont", font("Arial"), new XElement(A + "ea", new XAttribute("typeface", "")), new XElement(A + "cs", new XAttribute("typeface", ""))),
                        new XElement(A + "minorFont", font("Arial"), new XElement(A + "ea", new XAttribute("typeface", "")), new XElement(A + "cs", new XAttribute("typeface", "")))),
                    new XElement(A + "fmtScheme", new XAttribute("name", "Bente"),
                        new XElement(A + "fillStyleLst", phSolid(), phSolid(), phSolid()),
                        new XElement(A + "lnStyleLst",
                            new XElement(A + "ln", new XAttribute("w", 9525), phSolid()),
                            new XElement(A + "ln", new XAttribute("w", 25400), phSolid()),
                            new XElement(A + "ln", new XAttribute("w", 38100), phSolid())),
                        new XElement(A + "effectStyleLst",
                            new XElement(A + "effectStyle", new XElement(A + "effectLst")),
                            new XElement(A + "effectStyle", new XElement(A + "effectLst")),
                            new XElement(A + "effectStyle", new XElement(A + "effectLst"))),
                        new XElement(A + "bgFillStyleLst", phSolid(), phSolid(), phSolid()))),
                new XElement(A + "objectDefaults"),
                new XElement(A + "extraClrSchemeLst"));
        }
    }
}
