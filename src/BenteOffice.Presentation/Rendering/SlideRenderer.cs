using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Linq;
using BenteOffice.Presentation.Model;

namespace BenteOffice.Presentation.Rendering
{
    public sealed class RenderOptions
    {
        /// <summary>Leere Platzhalter mit Rahmen und Aufforderungstext zeichnen (Bearbeitungsansicht).</summary>
        public bool ShowPrompts;
        /// <summary>Element, das gerade bearbeitet wird (nur Form, kein Text).</summary>
        public SlideElement EditingElement;

        public static readonly RenderOptions Show = new RenderOptions();
        public static readonly RenderOptions Editor = new RenderOptions { ShowPrompts = true };
    }

    /// <summary>
    /// Zeichnet Folien mit GDI+ in Folienkoordinaten (Punkt). Der Textumbruch wird unabhängig von der
    /// Zoomstufe berechnet, damit Miniaturansicht, Bearbeitung, Druck und Bildschirmpräsentation gleich umbrechen.
    /// </summary>
    public static class SlideRenderer
    {
        public const float InsetX = 7.2f, InsetY = 3.6f;

        /// <summary>Zeichnet eine Folie in das Zielrechteck (Gerätekoordinaten).</summary>
        public static void Render(Graphics g, PresentationDocument pres, Slide slide, RectangleF target, RenderOptions options = null)
        {
            options = options ?? RenderOptions.Show;
            var state = g.Save();
            try
            {
                float scale = target.Width / pres.Width;
                g.SetClip(target);
                g.TranslateTransform(target.X, target.Y);
                g.ScaleTransform(scale, scale);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                RenderCore(g, pres, slide, scale, options);
            }
            finally { g.Restore(state); }
        }

        public static Bitmap RenderBitmap(PresentationDocument pres, Slide slide, int width, int height = 0, RenderOptions options = null)
        {
            if (height <= 0) height = Math.Max(1, (int)Math.Round(width * pres.Height / pres.Width));
            var bmp = new Bitmap(Math.Max(1, width), Math.Max(1, height), PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White);
                Render(g, pres, slide, new RectangleF(0, 0, width, height), options);
            }
            return bmp;
        }

        private static void RenderCore(Graphics g, PresentationDocument pres, Slide slide, float scale, RenderOptions options)
        {
            var design = slide.Design;
            design.DrawBackground(g, pres.SlideSize, slide.Layout == SlideLayout.TitleSlide, slide.Background);
            using (var fonts = new FontCache())
            {
                foreach (var e in slide.Elements)
                {
                    try
                    {
                        var sh = e as ShapeElement;
                        if (sh != null) DrawShape(g, design, sh, scale, options, fonts);
                        var pic = e as PictureElement;
                        if (pic != null) DrawPicture(g, pic);
                    }
                    catch
                    {
                        // ein fehlerhaftes Element soll die Folie nicht unbrauchbar machen
                    }
                }
            }
        }

        // ------------------------------------------------------------------
        // Formen
        // ------------------------------------------------------------------

        public static GraphicsPath ShapePath(ShapeElement s)
        {
            var b = s.Bounds;
            var path = new GraphicsPath();
            switch (s.Kind)
            {
                case ShapeKind.RoundedRectangle:
                    {
                        float r = Math.Max(0.5f, Math.Min(b.Width, b.Height) * 0.1667f);
                        float d = r * 2;
                        path.AddArc(b.X, b.Y, d, d, 180, 90);
                        path.AddArc(b.Right - d, b.Y, d, d, 270, 90);
                        path.AddArc(b.Right - d, b.Bottom - d, d, d, 0, 90);
                        path.AddArc(b.X, b.Bottom - d, d, d, 90, 90);
                        path.CloseFigure();
                    }
                    break;
                case ShapeKind.Ellipse:
                    path.AddEllipse(b);
                    break;
                case ShapeKind.Triangle:
                    if (s.FlipV) path.AddPolygon(new[] { new PointF(b.X, b.Y), new PointF(b.Right, b.Y), new PointF(b.X + b.Width / 2, b.Bottom) });
                    else path.AddPolygon(new[] { new PointF(b.X + b.Width / 2, b.Y), new PointF(b.Right, b.Bottom), new PointF(b.X, b.Bottom) });
                    break;
                case ShapeKind.BlockArrow:
                    {
                        float head = Math.Min(b.Width, b.Height * 0.5f);
                        float t = b.Height * 0.25f;
                        var pts = new[]
                        {
                            new PointF(0, t), new PointF(b.Width - head, t), new PointF(b.Width - head, 0), new PointF(b.Width, b.Height / 2),
                            new PointF(b.Width - head, b.Height), new PointF(b.Width - head, b.Height - t), new PointF(0, b.Height - t)
                        };
                        for (int i = 0; i < pts.Length; i++)
                            pts[i] = new PointF(b.X + (s.FlipH ? b.Width - pts[i].X : pts[i].X), b.Y + pts[i].Y);
                        path.AddPolygon(pts);
                    }
                    break;
                default:
                    path.AddRectangle(b);
                    break;
            }
            return path;
        }

        private static void DrawShape(Graphics g, DesignTemplate design, ShapeElement s, float scale, RenderOptions options, FontCache fonts)
        {
            if (s.IsLine)
            {
                DrawLine(g, s);
                return;
            }

            if (s.Kind != ShapeKind.TextBox || !s.FillColor.IsEmpty || !s.LineColor.IsEmpty)
            {
                using (var path = ShapePath(s))
                {
                    if (!s.FillColor.IsEmpty)
                        using (var b = new SolidBrush(s.FillColor)) g.FillPath(b, path);
                    if (!s.LineColor.IsEmpty && s.LineWidth > 0)
                        using (var p = new Pen(s.LineColor, s.LineWidth) { LineJoin = LineJoin.Miter }) g.DrawPath(p, path);
                }
            }

            bool editing = ReferenceEquals(options.EditingElement, s);
            if (s.IsPlaceholder && !s.HasText && options.ShowPrompts)
            {
                if (!editing)
                {
                    using (var pen = new Pen(Color.FromArgb(150, 150, 150), 1f / scale) { DashStyle = DashStyle.Dash })
                        g.DrawRectangle(pen, s.Bounds.X, s.Bounds.Y, s.Bounds.Width, s.Bounds.Height);
                    var prompt = (ShapeElement)s.Clone();
                    var para = s.Paragraphs.Count > 0 ? s.Paragraphs[0].Clone() : new TextParagraph();
                    para.Runs = new List<TextRun> { new TextRun(LayoutEngine.PromptOf(s.Placeholder)) };
                    if (s.Paragraphs.Count > 0 && s.Paragraphs[0].Runs.Count > 0)
                    {
                        var src = s.Paragraphs[0].Runs[0];
                        para.Runs[0] = src.Clone();
                        para.Runs[0].Text = LayoutEngine.PromptOf(s.Placeholder);
                    }
                    prompt.Paragraphs = new List<TextParagraph> { para };
                    DrawText(g, design, prompt, fonts);
                }
                return;
            }
            if (editing) return;
            if (s.HasText || s.Paragraphs.Count > 0) DrawText(g, design, s, fonts);
        }

        private static void DrawLine(Graphics g, ShapeElement s)
        {
            if (s.LineColor.IsEmpty) return;
            var a = s.LineStart;
            var b = s.LineEnd;
            float w = Math.Max(0.25f, s.LineWidth);
            using (var pen = new Pen(s.LineColor, w) { StartCap = LineCap.Flat, EndCap = LineCap.Flat })
            {
                if (s.Kind == ShapeKind.Arrow)
                {
                    float dx = b.X - a.X, dy = b.Y - a.Y;
                    float len = (float)Math.Sqrt(dx * dx + dy * dy);
                    if (len < 0.01f) return;
                    float ux = dx / len, uy = dy / len;
                    float head = Math.Max(6f, w * 3.5f), half = head * 0.45f;
                    head = Math.Min(head, len);
                    var basePt = new PointF(b.X - ux * head, b.Y - uy * head);
                    g.DrawLine(pen, a, new PointF(basePt.X + ux * 0.5f, basePt.Y + uy * 0.5f));
                    var tri = new[] { b, new PointF(basePt.X - uy * half, basePt.Y + ux * half), new PointF(basePt.X + uy * half, basePt.Y - ux * half) };
                    using (var br = new SolidBrush(s.LineColor)) g.FillPolygon(br, tri);
                }
                else g.DrawLine(pen, a, b);
            }
        }

        private static void DrawPicture(Graphics g, PictureElement p)
        {
            var img = p.Image;
            if (img != null) g.DrawImage(img, p.Bounds);
            else
            {
                using (var pen = new Pen(Color.Gray, 1f)) g.DrawRectangle(pen, p.Bounds.X, p.Bounds.Y, p.Bounds.Width, p.Bounds.Height);
                g.DrawLine(Pens.Gray, p.Bounds.Location, new PointF(p.Bounds.Right, p.Bounds.Bottom));
            }
            if (!p.LineColor.IsEmpty && p.LineWidth > 0)
                using (var pen = new Pen(p.LineColor, p.LineWidth)) g.DrawRectangle(pen, p.Bounds.X, p.Bounds.Y, p.Bounds.Width, p.Bounds.Height);
        }

        // ------------------------------------------------------------------
        // Text
        // ------------------------------------------------------------------

        /// <summary>Innenbereich für Text (bei Ellipse und Dreieck verkleinert).</summary>
        public static RectangleF TextRect(ShapeElement s)
        {
            var b = s.Bounds;
            switch (s.Kind)
            {
                case ShapeKind.Ellipse:
                    {
                        float kx = b.Width * 0.1465f, ky = b.Height * 0.1465f;
                        b = new RectangleF(b.X + kx, b.Y + ky, b.Width - 2 * kx, b.Height - 2 * ky);
                    }
                    break;
                case ShapeKind.Triangle:
                    b = s.FlipV ? new RectangleF(b.X + b.Width * 0.25f, b.Y, b.Width * 0.5f, b.Height * 0.5f)
                                : new RectangleF(b.X + b.Width * 0.25f, b.Y + b.Height * 0.5f, b.Width * 0.5f, b.Height * 0.5f);
                    break;
                case ShapeKind.BlockArrow:
                    b = new RectangleF(b.X, b.Y + b.Height * 0.25f, b.Width * 0.75f, b.Height * 0.5f);
                    break;
            }
            return new RectangleF(b.X + InsetX, b.Y + InsetY, Math.Max(1, b.Width - 2 * InsetX), Math.Max(1, b.Height - 2 * InsetY));
        }

        public static void DrawText(Graphics g, DesignTemplate design, ShapeElement s, FontCache fonts)
        {
            var rect = TextRect(s);
            var layout = TextLayoutEngine.Layout(design, s, rect.Width, fonts);
            float y = rect.Y;
            if (s.Anchor == VerticalAnchor.Middle) y += (rect.Height - layout.Height) / 2;
            else if (s.Anchor == VerticalAnchor.Bottom) y += rect.Height - layout.Height;
            if (s.Kind != ShapeKind.TextBox && s.Anchor == VerticalAnchor.Middle && layout.Height > rect.Height) y = rect.Y + (rect.Height - layout.Height) / 2;

            using (var sf = TextLayoutEngine.CreateFormat())
            {
                foreach (var line in layout.Lines)
                {
                    float lx = rect.X + line.X;
                    float baseY = y + line.Y + line.Ascent;
                    if (line.Bullet != null)
                    {
                        using (var b = new SolidBrush(line.BulletColor))
                            g.DrawString(line.Bullet, line.BulletFont, b, rect.X + line.BulletX, baseY - TextLayoutEngine.Ascent(line.BulletFont), sf);
                    }
                    foreach (var t in line.Tokens)
                    {
                        using (var b = new SolidBrush(t.Color))
                            g.DrawString(t.Text, t.Font, b, lx + t.X, baseY - t.Ascent, sf);
                    }
                }
            }
        }

        /// <summary>Höhe, die ein Textfeld für seinen Text benötigt (inkl. Innenabstand).</summary>
        public static float MeasureTextHeight(DesignTemplate design, ShapeElement s, float width)
        {
            using (var fonts = new FontCache())
            {
                var probe = (ShapeElement)s.Clone();
                probe.Bounds = new RectangleF(s.Bounds.X, s.Bounds.Y, width, 1000);
                var rect = TextRect(probe);
                var layout = TextLayoutEngine.Layout(design, s, rect.Width, fonts);
                return layout.Height + 2 * InsetY;
            }
        }

        /// <summary>Breite der längsten Zeile ohne Umbruch (für Textfelder ohne Zeilenumbruch).</summary>
        public static float MeasureTextWidth(DesignTemplate design, ShapeElement s)
        {
            using (var fonts = new FontCache())
            {
                var layout = TextLayoutEngine.Layout(design, s, 100000f, fonts);
                float w = 0;
                foreach (var l in layout.Lines) w = Math.Max(w, l.X + l.Width);
                return w + 2 * InsetX;
            }
        }
    }

    /// <summary>Zwischenspeicher für Schriftarten während eines Zeichenvorgangs.</summary>
    public sealed class FontCache : IDisposable
    {
        private readonly Dictionary<string, Font> _fonts = new Dictionary<string, Font>();

        public Font Get(string family, float size, FontStyle style)
        {
            size = Math.Max(1f, size);
            var key = family + "|" + size.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + (int)style;
            Font f;
            if (_fonts.TryGetValue(key, out f)) return f;
            try { f = new Font(family, size, style, GraphicsUnit.Pixel); }
            catch
            {
                try { f = new Font(FontFamily.GenericSansSerif, size, style, GraphicsUnit.Pixel); }
                catch { f = new Font(FontFamily.GenericSansSerif, size, FontStyle.Regular, GraphicsUnit.Pixel); }
            }
            _fonts[key] = f;
            return f;
        }

        public void Dispose()
        {
            foreach (var f in _fonts.Values) f.Dispose();
            _fonts.Clear();
        }
    }

    public sealed class LaidToken
    {
        public string Text;
        public Font Font;
        public Color Color;
        public float X, Width, Ascent;
    }

    public sealed class LaidLine
    {
        public float X, Y, Width, Height, Ascent;
        public List<LaidToken> Tokens = new List<LaidToken>();
        public string Bullet;
        public Font BulletFont;
        public Color BulletColor;
        public float BulletX;
    }

    public sealed class TextLayout
    {
        public List<LaidLine> Lines = new List<LaidLine>();
        public float Height;
    }

    /// <summary>Zeilenumbruch mit gemischten Formatierungen, Aufzählungszeichen und Einzügen.</summary>
    public static class TextLayoutEngine
    {
        private static readonly object Sync = new object();
        private static Bitmap _measureBmp;
        private static Graphics _measure;

        private static Graphics Measure
        {
            get
            {
                if (_measure == null)
                {
                    _measureBmp = new Bitmap(1, 1);
                    _measureBmp.SetResolution(96, 96);
                    _measure = Graphics.FromImage(_measureBmp);
                    _measure.PageUnit = GraphicsUnit.Pixel;
                    _measure.TextRenderingHint = TextRenderingHint.AntiAlias;
                }
                return _measure;
            }
        }

        public static StringFormat CreateFormat()
        {
            var sf = (StringFormat)StringFormat.GenericTypographic.Clone();
            sf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
            sf.Trimming = StringTrimming.None;
            return sf;
        }

        public static float Ascent(Font f)
        {
            var fam = f.FontFamily;
            return f.Size * fam.GetCellAscent(f.Style) / Math.Max(1, fam.GetEmHeight(f.Style));
        }

        public static float LineHeight(Font f)
        {
            var fam = f.FontFamily;
            return f.Size * fam.GetLineSpacing(f.Style) / Math.Max(1, fam.GetEmHeight(f.Style));
        }

        public static float MeasureWidth(string text, Font f)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            lock (Sync)
            {
                using (var sf = CreateFormat())
                    return Measure.MeasureString(text, f, new PointF(0, 0), sf).Width;
            }
        }

        private struct Piece
        {
            public string Text;
            public ResolvedFormat Format;
        }

        public static TextLayout Layout(DesignTemplate design, ShapeElement s, float width, FontCache fonts)
        {
            var result = new TextLayout();
            float y = 0;
            bool bodyLike = LayoutEngine.IsBodyLike(s);
            var numberCounters = new int[10];
            int lastNumberLevel = -1;

            for (int pi = 0; pi < s.Paragraphs.Count; pi++)
            {
                var p = s.Paragraphs[pi];
                var bullet = LayoutEngine.EffectiveBullet(s, p);
                int level = Math.Max(0, Math.Min(8, p.Level));
                var firstFmt = LayoutEngine.Resolve(design, s, p, p.Runs.FirstOrDefault(r => r.Text.Length > 0) ?? p.Runs.FirstOrDefault());
                var firstFont = fonts.Get(firstFmt.Font, firstFmt.Size, firstFmt.Style & ~FontStyle.Underline);

                if (pi > 0 && bodyLike) y += firstFmt.Size * 0.2f;

                float indent = level * LayoutEngine.LevelIndent;
                float bulletX = indent;
                string bulletText = null;
                if (bullet != BulletStyle.None && !p.IsEmpty)
                {
                    if (bullet == BulletStyle.Number)
                    {
                        if (lastNumberLevel < level) numberCounters[level] = 0;
                        numberCounters[level]++;
                        lastNumberLevel = level;
                        bulletText = numberCounters[level] + ".";
                    }
                    else
                    {
                        bulletText = LayoutEngine.BulletCharFor(design, level).ToString();
                        lastNumberLevel = -1;
                    }
                    float hang = Math.Max(firstFmt.Size * 0.85f, 18f);
                    if (bullet == BulletStyle.Number) hang = Math.Max(hang, MeasureWidth(bulletText + " ", firstFont));
                    indent += hang;
                }
                else if (bullet == BulletStyle.None) lastNumberLevel = -1;

                float avail = Math.Max(4f, width - indent);

                // Text in Stücke (Wort + folgende Leerzeichen) zerlegen
                var pieces = new List<Piece>();
                foreach (var r in p.Runs)
                {
                    if (string.IsNullOrEmpty(r.Text)) continue;
                    var fmt = LayoutEngine.Resolve(design, s, p, r);
                    var text = r.Text.Replace("\t", "    ").Replace("\r", "").Replace("\v", " ");
                    int i = 0;
                    while (i < text.Length)
                    {
                        int start = i;
                        while (i < text.Length && text[i] != ' ' && text[i] != '-') i++;
                        if (i < text.Length && text[i] == '-') i++;
                        while (i < text.Length && text[i] == ' ') i++;
                        if (i == start) i++;
                        pieces.Add(new Piece { Text = text.Substring(start, i - start), Format = fmt });
                    }
                }

                var lines = new List<LaidLine>();
                var line = new LaidLine { X = indent };
                float x = 0;
                Action<LaidLine> finish = l => lines.Add(l);

                foreach (var pc in pieces)
                {
                    var font = fonts.Get(pc.Format.Font, pc.Format.Size, pc.Format.Style);
                    var trimmed = pc.Text.TrimEnd(' ');
                    float wFull = MeasureWidth(pc.Text, font);
                    float wTrim = trimmed.Length == pc.Text.Length ? wFull : MeasureWidth(trimmed, font);

                    if (s.WordWrap && x > 0 && x + wTrim > avail)
                    {
                        finish(line);
                        line = new LaidLine { X = indent };
                        x = 0;
                    }
                    if (s.WordWrap && wTrim > avail && trimmed.Length > 1)
                    {
                        // überlanges Wort zeichenweise umbrechen
                        int k = 0;
                        var rest = pc.Text;
                        while (rest.Length > 0)
                        {
                            int n = 1;
                            while (n < rest.Length && MeasureWidth(rest.Substring(0, n + 1), font) + x <= avail) n++;
                            var part = rest.Substring(0, n);
                            float pw = MeasureWidth(part, font);
                            AddToken(line, part, font, pc.Format.Color, x, pw);
                            x += pw;
                            rest = rest.Substring(n);
                            if (rest.Length > 0)
                            {
                                finish(line);
                                line = new LaidLine { X = indent };
                                x = 0;
                            }
                            if (++k > 2000) break;
                        }
                        continue;
                    }
                    AddToken(line, pc.Text, font, pc.Format.Color, x, wFull);
                    x += wFull;
                }
                finish(line);

                // Zeilenmaße
                for (int li = 0; li < lines.Count; li++)
                {
                    var l = lines[li];
                    float asc = 0, h = 0;
                    if (l.Tokens.Count == 0)
                    {
                        asc = Ascent(firstFont);
                        h = LineHeight(firstFont);
                    }
                    foreach (var t in l.Tokens)
                    {
                        asc = Math.Max(asc, t.Ascent);
                        h = Math.Max(h, LineHeight(t.Font));
                    }
                    l.Ascent = asc;
                    l.Height = h;
                    var last = l.Tokens.LastOrDefault();
                    l.Width = last == null ? 0 : last.X + MeasureWidth(last.Text.TrimEnd(' '), last.Font);

                    float free = avail - l.Width;
                    if (s.WordWrap || p.Align != TextAlign.Left)
                    {
                        var align = p.Align;
                        if (align == TextAlign.Justify && li == lines.Count - 1) align = TextAlign.Left;
                        if (!s.WordWrap && align == TextAlign.Justify) align = TextAlign.Left;
                        if (align == TextAlign.Center) l.X += free / 2;
                        else if (align == TextAlign.Right) l.X += free;
                        else if (align == TextAlign.Justify && free > 0 && l.Tokens.Count > 1)
                        {
                            float extra = free / (l.Tokens.Count - 1);
                            for (int ti = 1; ti < l.Tokens.Count; ti++) l.Tokens[ti].X += extra * ti;
                            l.Width = avail;
                        }
                    }
                    l.Y = y;
                    y += h;
                }

                if (bulletText != null && lines.Count > 0)
                {
                    var bl = lines[0];
                    bl.Bullet = bulletText;
                    var bc = design.BulletColor.IsEmpty ? firstFmt.Color : design.BulletColor;
                    var firstRun = p.Runs.FirstOrDefault(r => r.Text.Length > 0);
                    if (firstRun != null && !firstRun.Color.IsEmpty) bc = firstRun.Color;
                    bl.BulletColor = bc;
                    bool symbol = bullet == BulletStyle.Bullet && bulletText[0] >= '─';
                    bl.BulletFont = fonts.Get(symbol ? "Arial" : firstFmt.Font, firstFmt.Size * (symbol ? 0.75f : 1f), bullet == BulletStyle.Number ? firstFmt.Style & ~FontStyle.Underline : FontStyle.Regular);
                    // Aufzählungszeichen folgt der Ausrichtung nur bei linksbündigem Text
                    bl.BulletX = p.Align == TextAlign.Left || p.Align == TextAlign.Justify ? bulletX : Math.Max(0, bl.X - (indent - bulletX));
                }
                result.Lines.AddRange(lines);
            }
            result.Height = y;
            return result;
        }

        private static void AddToken(LaidLine line, string text, Font font, Color color, float x, float w)
        {
            line.Tokens.Add(new LaidToken { Text = text, Font = font, Color = color, X = x, Width = w, Ascent = Ascent(font) });
        }
    }
}
