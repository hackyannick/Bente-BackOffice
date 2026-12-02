using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace BenteOffice.Common.Icons
{
    /// <summary>
    /// Zeichnet alle Programmsymbole zur Laufzeit (keine Bilddateien nötig).
    /// Die Symbole werden in einem 16×16-Raster entworfen und beliebig skaliert.
    /// </summary>
    public static partial class IconFactory
    {
        private static readonly Dictionary<string, Bitmap> Cache = new Dictionary<string, Bitmap>();

        public static Bitmap Get(string name, int size = 16)
        {
            var key = name + "@" + size;
            Bitmap bmp;
            lock (Cache)
            {
                if (Cache.TryGetValue(key, out bmp)) return bmp;
                bmp = new Bitmap(size, size);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    g.ScaleTransform(size / 16f, size / 16f);
                    try { if (!DrawOffice(g, name) && !DrawPresentation(g, name)) Draw(g, name); } catch { }
                }
                Cache[key] = bmp;
                return bmp;
            }
        }

        public static Icon GetIcon(string name, int size = 32)
        {
            return Icon.FromHandle(Get(name, size).GetHicon());
        }

        // ---------------- Farben ----------------
        private static readonly Color Outline = Color.FromArgb(90, 90, 90);
        private static readonly Color Paper = Color.White;
        private static readonly Color FolderLight = Color.FromArgb(255, 226, 125);
        private static readonly Color FolderDark = Color.FromArgb(214, 160, 40);
        private static readonly Color BlueDark = Color.FromArgb(30, 70, 160);
        private static readonly Color BlueLight = Color.FromArgb(100, 150, 230);
        private static readonly Color Green = Color.FromArgb(40, 150, 60);
        private static readonly Color Red = Color.FromArgb(210, 40, 40);

        private static Pen P(Color c, float w = 1f) { return new Pen(c, w) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round }; }
        private static Brush B(Color c) { return new SolidBrush(c); }

        private static void Page(Graphics g, float x, float y, float w, float h, Color? fill = null)
        {
            var fold = 4f;
            var pts = new[] { new PointF(x, y), new PointF(x + w - fold, y), new PointF(x + w, y + fold), new PointF(x + w, y + h), new PointF(x, y + h) };
            using (var b = B(fill ?? Paper)) g.FillPolygon(b, pts);
            using (var p = P(Outline)) g.DrawPolygon(p, pts);
            using (var b = B(Color.FromArgb(220, 220, 220))) g.FillPolygon(b, new[] { new PointF(x + w - fold, y), new PointF(x + w - fold, y + fold), new PointF(x + w, y + fold) });
            using (var p = P(Outline)) g.DrawLines(p, new[] { new PointF(x + w - fold, y), new PointF(x + w - fold, y + fold), new PointF(x + w, y + fold) });
        }

        private static void Lines(Graphics g, float x, float y, float w, int count, float gap, Color c)
        {
            using (var p = P(c))
                for (int i = 0; i < count; i++)
                    g.DrawLine(p, x, y + i * gap, x + w - (i % 3 == 2 ? 2 : 0), y + i * gap);
        }

        private static void Folder(Graphics g, bool open, float dx = 0, float dy = 0)
        {
            using (var b = B(FolderDark))
                g.FillPolygon(b, new[] { new PointF(1 + dx, 3 + dy), new PointF(6 + dx, 3 + dy), new PointF(7 + dx, 4.5f + dy), new PointF(14 + dx, 4.5f + dy), new PointF(14 + dx, 13 + dy), new PointF(1 + dx, 13 + dy) });
            if (open)
            {
                var front = new[] { new PointF(3 + dx, 7 + dy), new PointF(15.5f + dx, 7 + dy), new PointF(13.5f + dx, 13 + dy), new PointF(1 + dx, 13 + dy) };
                using (var b = new LinearGradientBrush(new RectangleF(0, 6, 16, 8), Color.FromArgb(255, 240, 180), FolderLight, 90f)) g.FillPolygon(b, front);
                using (var p = P(Color.FromArgb(150, 110, 20))) g.DrawPolygon(p, front);
            }
            else
            {
                var r = new RectangleF(1 + dx, 5.5f + dy, 13, 7.5f);
                using (var b = new LinearGradientBrush(r, Color.FromArgb(255, 240, 180), FolderLight, 90f)) g.FillRectangle(b, r);
                using (var p = P(Color.FromArgb(150, 110, 20))) g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height);
            }
        }

        private static void Envelope(Graphics g, RectangleF r, Color fill, bool open = false)
        {
            using (var b = B(fill)) g.FillRectangle(b, r);
            using (var p = P(Color.FromArgb(120, 100, 40)))
            {
                g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height);
                if (!open)
                    g.DrawLines(p, new[] { new PointF(r.X, r.Y), new PointF(r.X + r.Width / 2, r.Y + r.Height * 0.6f), new PointF(r.Right, r.Y) });
                else
                {
                    g.DrawLines(p, new[] { new PointF(r.X, r.Y), new PointF(r.X + r.Width / 2, r.Y - r.Height * 0.5f), new PointF(r.Right, r.Y) });
                    g.DrawLines(p, new[] { new PointF(r.X, r.Bottom), new PointF(r.X + r.Width / 2, r.Y + r.Height * 0.45f), new PointF(r.Right, r.Bottom) });
                }
            }
        }

        private static void Letter(Graphics g, string s, Color c, FontStyle style, float size = 11f, float x = 8, float y = 8.5f)
        {
            using (var f = new Font("Times New Roman", size, style, GraphicsUnit.Pixel))
            using (var b = B(c))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(s, f, b, new PointF(x, y), sf);
        }

        private static void SansText(Graphics g, string s, Color c, float size, float x, float y, FontStyle style = FontStyle.Bold)
        {
            using (var f = new Font("Arial", size, style, GraphicsUnit.Pixel))
            using (var b = B(c))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(s, f, b, new PointF(x, y), sf);
        }

        private static void ArrowCurve(Graphics g, bool left, Color c)
        {
            using (var p = P(c, 2f))
            {
                if (left)
                {
                    g.DrawArc(p, 4, 4, 10, 9, 270, 200);
                    g.DrawLine(p, 9, 4, 5.5f, 4);
                }
                else
                {
                    g.DrawArc(p, 2, 4, 10, 9, 70, 200);
                    g.DrawLine(p, 7, 4, 10.5f, 4);
                }
            }
            using (var b = B(c))
            {
                if (left) g.FillPolygon(b, new[] { new PointF(2, 4), new PointF(6.5f, 0.5f), new PointF(6.5f, 7.5f) });
                else g.FillPolygon(b, new[] { new PointF(14, 4), new PointF(9.5f, 0.5f), new PointF(9.5f, 7.5f) });
            }
        }

        private static void StraightArrow(Graphics g, float x1, float y, float x2, Color c, float w = 2.2f)
        {
            using (var p = P(c, w)) g.DrawLine(p, x1, y, x2 + (x2 > x1 ? -2 : 2), y);
            var dir = x2 > x1 ? 1 : -1;
            using (var b = B(c))
                g.FillPolygon(b, new[] { new PointF(x2, y), new PointF(x2 - dir * 4, y - 3.5f), new PointF(x2 - dir * 4, y + 3.5f) });
        }

        private static void Person(Graphics g, float dx, float dy, Color shirt, float scale = 1f)
        {
            var st = g.Save();
            g.TranslateTransform(dx, dy);
            g.ScaleTransform(scale, scale);
            using (var b = B(shirt)) g.FillPie(b, 2, 9, 12, 12, 180, 180);
            using (var p = P(Color.FromArgb(60, 60, 60))) g.DrawArc(p, 2, 9, 12, 12, 180, 180);
            using (var b = B(Color.FromArgb(250, 210, 170))) g.FillEllipse(b, 4.5f, 2, 7, 7);
            using (var p = P(Color.FromArgb(150, 100, 60))) g.DrawEllipse(p, 4.5f, 2, 7, 7);
            using (var b = B(Color.FromArgb(120, 80, 40))) g.FillPie(b, 4.5f, 1.5f, 7, 5, 180, 180);
            g.Restore(st);
        }

        private static void CalendarPage(Graphics g, Color head)
        {
            using (var b = B(Paper)) g.FillRectangle(b, 1.5f, 2.5f, 13, 12);
            using (var b = B(head)) g.FillRectangle(b, 1.5f, 2.5f, 13, 3.5f);
            using (var p = P(Outline)) g.DrawRectangle(p, 1.5f, 2.5f, 13, 12);
            using (var p = P(Color.FromArgb(170, 170, 170), 0.8f))
            {
                for (float x = 4.75f; x < 14; x += 3.25f) g.DrawLine(p, x, 6, x, 14.5f);
                for (float y = 8.8f; y < 14.5f; y += 2.8f) g.DrawLine(p, 1.5f, y, 14.5f, y);
            }
            using (var p = P(Color.FromArgb(60, 60, 60), 1.2f))
            {
                g.DrawLine(p, 5, 1, 5, 4); g.DrawLine(p, 11, 1, 11, 4);
            }
        }

        private static void Overlay(Graphics g, string kind)
        {
            // kleines Zusatzsymbol unten rechts
            switch (kind)
            {
                case "star":
                    using (var b = B(Color.FromArgb(255, 200, 0)))
                    using (var p = P(Color.FromArgb(180, 120, 0), 0.8f))
                    {
                        var pts = Star(12, 4, 4, 1.8f);
                        g.FillPolygon(b, pts); g.DrawPolygon(p, pts);
                    }
                    break;
                case "plus":
                    using (var b = B(Green)) g.FillEllipse(b, 9, 9, 7, 7);
                    using (var p = P(Color.White, 1.5f)) { g.DrawLine(p, 12.5f, 10.5f, 12.5f, 14.5f); g.DrawLine(p, 10.5f, 12.5f, 14.5f, 12.5f); }
                    break;
                case "minus":
                    using (var b = B(Red)) g.FillEllipse(b, 9, 9, 7, 7);
                    using (var p = P(Color.White, 1.5f)) g.DrawLine(p, 10.5f, 12.5f, 14.5f, 12.5f);
                    break;
            }
        }

        private static PointF[] Star(float cx, float cy, float r1, float r2)
        {
            var pts = new PointF[10];
            for (int i = 0; i < 10; i++)
            {
                var a = Math.PI / 5 * i - Math.PI / 2;
                var r = i % 2 == 0 ? r1 : r2;
                pts[i] = new PointF(cx + (float)(Math.Cos(a) * r), cy + (float)(Math.Sin(a) * r));
            }
            return pts;
        }

        private static void Align(Graphics g, string mode)
        {
            using (var p = P(Color.FromArgb(40, 40, 40), 1.2f))
            {
                float[] widths = { 12, 8, 12, 6, 10 };
                for (int i = 0; i < 5; i++)
                {
                    float w = mode == "justify" ? 12 : widths[i];
                    float x = mode == "left" || mode == "justify" ? 2 : mode == "right" ? 14 - w : 8 - w / 2;
                    float y = 3 + i * 2.5f;
                    g.DrawLine(p, x, y, x + w, y);
                }
            }
        }

        private static void Draw(Graphics g, string name)
        {
            switch (name)
            {
                // ---------- Allgemein ----------
                case "new":
                    Page(g, 3, 1, 10, 14);
                    break;
                case "open":
                    Folder(g, true);
                    break;
                case "folder":
                    Folder(g, false);
                    break;
                case "save":
                    using (var b = B(BlueDark)) g.FillRectangle(b, 1.5f, 1.5f, 13, 13);
                    using (var b = B(Paper)) g.FillRectangle(b, 3.5f, 1.5f, 9, 6);
                    using (var b = B(Color.FromArgb(190, 190, 200))) g.FillRectangle(b, 4.5f, 10, 7, 4.5f);
                    using (var b = B(BlueDark)) g.FillRectangle(b, 9.5f, 10.8f, 1.5f, 3);
                    using (var p = P(Color.FromArgb(20, 40, 100))) g.DrawRectangle(p, 1.5f, 1.5f, 13, 13);
                    Lines(g, 5, 3.5f, 6, 2, 2, Color.FromArgb(150, 150, 150));
                    break;
                case "saveas":
                    Draw(g, "save");
                    using (var p = P(Color.FromArgb(200, 120, 0), 2f)) g.DrawLine(p, 9, 15, 15, 9);
                    break;
                case "print":
                    using (var b = B(Paper)) g.FillRectangle(b, 4, 1.5f, 8, 6);
                    using (var p = P(Outline)) g.DrawRectangle(p, 4, 1.5f, 8, 6);
                    using (var b = new LinearGradientBrush(new RectangleF(1, 6, 14, 7), Color.FromArgb(220, 220, 225), Color.FromArgb(150, 150, 160), 90f)) g.FillRectangle(b, 1.5f, 6.5f, 13, 6);
                    using (var p = P(Color.FromArgb(70, 70, 80))) g.DrawRectangle(p, 1.5f, 6.5f, 13, 6);
                    using (var b = B(Paper)) g.FillRectangle(b, 4, 10.5f, 8, 4);
                    using (var p = P(Outline)) g.DrawRectangle(p, 4, 10.5f, 8, 4);
                    using (var b = B(Green)) g.FillRectangle(b, 11.5f, 8, 1.5f, 1.5f);
                    break;
                case "printpreview":
                    Page(g, 1, 1, 10, 13);
                    using (var p = P(Color.FromArgb(60, 60, 60), 1.6f)) { g.DrawEllipse(p, 6, 6, 6, 6); g.DrawLine(p, 11, 11, 15, 15); }
                    using (var b = B(Color.FromArgb(120, 190, 255, 255))) g.FillEllipse(b, 6.5f, 6.5f, 5, 5);
                    break;
                case "cut":
                    using (var p = P(Color.FromArgb(80, 80, 90), 1.4f))
                    {
                        g.DrawLine(p, 5, 1, 10, 10); g.DrawLine(p, 11, 1, 6, 10);
                        g.DrawEllipse(p, 2, 10, 4.5f, 4.5f); g.DrawEllipse(p, 9.5f, 10, 4.5f, 4.5f);
                    }
                    break;
                case "copy":
                    Page(g, 1, 1, 8, 10);
                    Page(g, 6, 5, 8, 10);
                    Lines(g, 7.5f, 9, 5, 3, 2, BlueLight);
                    break;
                case "paste":
                    using (var b = B(Color.FromArgb(190, 140, 70))) g.FillRectangle(b, 1.5f, 2.5f, 10, 12);
                    using (var p = P(Color.FromArgb(110, 70, 20))) g.DrawRectangle(p, 1.5f, 2.5f, 10, 12);
                    using (var b = B(Color.FromArgb(160, 160, 170))) g.FillRectangle(b, 4, 1, 5, 3);
                    Page(g, 7, 6, 8, 9);
                    break;
                case "undo":
                    ArrowCurve(g, true, BlueDark);
                    break;
                case "redo":
                    ArrowCurve(g, false, BlueDark);
                    break;
                case "find":
                    using (var p = P(Color.FromArgb(50, 50, 50), 2f)) { g.DrawEllipse(p, 2, 2, 8, 8); g.DrawLine(p, 9.5f, 9.5f, 14, 14); }
                    using (var b = B(Color.FromArgb(150, 200, 230, 255))) g.FillEllipse(b, 3, 3, 6, 6);
                    break;
                case "replace":
                    Draw(g, "find");
                    using (var b = B(Color.FromArgb(200, 120, 0))) g.FillRectangle(b, 11, 2, 4, 4);
                    break;
                case "help":
                    using (var b = new LinearGradientBrush(new RectangleF(1, 1, 14, 14), BlueLight, BlueDark, 90f)) g.FillEllipse(b, 1, 1, 14, 14);
                    SansText(g, "?", Color.White, 11, 8, 8.5f);
                    break;
                case "close":
                case "delete":
                    using (var p = P(Red, 2.6f)) { g.DrawLine(p, 3.5f, 3.5f, 12.5f, 12.5f); g.DrawLine(p, 12.5f, 3.5f, 3.5f, 12.5f); }
                    break;
                case "refresh":
                    using (var p = P(Green, 2f)) g.DrawArc(p, 2.5f, 2.5f, 11, 11, 20, 290);
                    using (var b = B(Green)) g.FillPolygon(b, new[] { new PointF(15, 3), new PointF(14.5f, 9), new PointF(9.5f, 6) });
                    break;
                case "options":
                    using (var b = B(Color.FromArgb(130, 130, 145)))
                    {
                        for (int i = 0; i < 8; i++)
                        {
                            var st = g.Save();
                            g.TranslateTransform(8, 8); g.RotateTransform(i * 45); g.FillRectangle(b, -1.5f, -7.5f, 3, 4); g.Restore(st);
                        }
                        g.FillEllipse(b, 2.5f, 2.5f, 11, 11);
                    }
                    using (var b = B(Paper)) g.FillEllipse(b, 5.5f, 5.5f, 5, 5);
                    break;
                case "theme":
                    using (var b = B(Color.FromArgb(225, 190, 130))) g.FillEllipse(b, 1, 2, 14, 12);
                    using (var p = P(Color.FromArgb(140, 100, 40))) g.DrawEllipse(p, 1, 2, 14, 12);
                    using (var b = B(Color.FromArgb(255, 255, 255))) g.FillEllipse(b, 9, 9, 3, 3);
                    using (var b = B(Red)) g.FillEllipse(b, 3, 5, 3, 3);
                    using (var b = B(BlueDark)) g.FillEllipse(b, 7, 3.5f, 3, 3);
                    using (var b = B(Green)) g.FillEllipse(b, 11, 5.5f, 3, 3);
                    using (var b = B(Color.FromArgb(120, 50, 160))) g.FillEllipse(b, 4, 9, 3, 3);
                    break;
                case "properties":
                    Page(g, 2, 1, 11, 14);
                    Lines(g, 4, 5, 6, 4, 2.2f, Color.FromArgb(120, 120, 120));
                    using (var b = B(BlueDark)) g.FillRectangle(b, 4, 3, 3, 1.4f);
                    break;
                case "zoom":
                    using (var p = P(Color.FromArgb(50, 50, 50), 2f)) { g.DrawEllipse(p, 2, 2, 8, 8); g.DrawLine(p, 9.5f, 9.5f, 14, 14); }
                    using (var p = P(BlueDark, 1.5f)) { g.DrawLine(p, 4, 6, 8, 6); g.DrawLine(p, 6, 4, 6, 8); }
                    break;
                case "exit":
                    using (var b = B(Color.FromArgb(170, 120, 60))) g.FillRectangle(b, 3, 1.5f, 8, 13);
                    using (var p = P(Color.FromArgb(100, 60, 20))) g.DrawRectangle(p, 3, 1.5f, 8, 13);
                    StraightArrow(g, 7, 8, 15, Green, 2f);
                    break;
                case "pagesetup":
                    Page(g, 2, 1, 11, 14);
                    using (var p = new Pen(BlueLight) { DashStyle = DashStyle.Dot }) g.DrawRectangle(p, 4, 4, 6, 8);
                    break;
                case "today":
                    CalendarPage(g, Red);
                    using (var b = B(Color.FromArgb(255, 200, 60))) g.FillRectangle(b, 5, 9, 3, 2.6f);
                    break;

                // ---------- Text ----------
                case "bold":
                    Letter(g, "F", Color.Black, FontStyle.Bold, 13f);
                    break;
                case "italic":
                    Letter(g, "K", Color.Black, FontStyle.Italic, 13f);
                    break;
                case "underline":
                    Letter(g, "U", Color.Black, FontStyle.Regular, 12f, 8, 7.5f);
                    using (var p = P(Color.Black, 1.2f)) g.DrawLine(p, 3, 14, 13, 14);
                    break;
                case "strike":
                    Letter(g, "abc", Color.Black, FontStyle.Regular, 9f);
                    using (var p = P(Red, 1.2f)) g.DrawLine(p, 1, 9, 15, 9);
                    break;
                case "superscript":
                    Letter(g, "x", Color.Black, FontStyle.Regular, 11f, 6, 10);
                    SansText(g, "2", BlueDark, 7, 12, 4);
                    break;
                case "subscript":
                    Letter(g, "x", Color.Black, FontStyle.Regular, 11f, 6, 7);
                    SansText(g, "2", BlueDark, 7, 12, 12);
                    break;
                case "alignleft": Align(g, "left"); break;
                case "aligncenter": Align(g, "center"); break;
                case "alignright": Align(g, "right"); break;
                case "justify": Align(g, "justify"); break;
                case "bullets":
                    for (int i = 0; i < 3; i++)
                    {
                        using (var b = B(BlueDark)) g.FillEllipse(b, 1.5f, 2.5f + i * 4.5f, 3, 3);
                        using (var p = P(Color.FromArgb(40, 40, 40), 1.2f)) g.DrawLine(p, 6, 4 + i * 4.5f, 14.5f, 4 + i * 4.5f);
                    }
                    break;
                case "numbering":
                    for (int i = 0; i < 3; i++)
                    {
                        SansText(g, (i + 1).ToString(), BlueDark, 5.5f, 3, 4 + i * 4.5f);
                        using (var p = P(Color.FromArgb(40, 40, 40), 1.2f)) g.DrawLine(p, 6, 4 + i * 4.5f, 14.5f, 4 + i * 4.5f);
                    }
                    break;
                case "indent":
                case "outdent":
                    using (var p = P(Color.FromArgb(40, 40, 40), 1.2f))
                    {
                        g.DrawLine(p, 2, 2, 14, 2); g.DrawLine(p, 8, 6, 14, 6); g.DrawLine(p, 8, 10, 14, 10); g.DrawLine(p, 2, 14, 14, 14);
                    }
                    if (name == "indent") StraightArrow(g, 1, 8, 6.5f, BlueDark, 1.6f);
                    else StraightArrow(g, 6.5f, 8, 1, BlueDark, 1.6f);
                    break;
                case "fontcolor":
                    Letter(g, "A", Color.Black, FontStyle.Bold, 12f, 8, 6.5f);
                    using (var b = B(Red)) g.FillRectangle(b, 1, 12, 14, 3.5f);
                    break;
                case "highlight":
                    using (var b = B(Color.FromArgb(255, 255, 0))) g.FillRectangle(b, 1, 12, 14, 3.5f);
                    using (var b = B(Color.FromArgb(80, 80, 80))) g.FillPolygon(b, new[] { new PointF(5, 10), new PointF(11, 2), new PointF(14, 4.5f), new PointF(8, 12) });
                    using (var b = B(Color.FromArgb(255, 230, 0))) g.FillPolygon(b, new[] { new PointF(5, 10), new PointF(8, 12), new PointF(4, 12.5f) });
                    break;
                case "image":
                    using (var b = B(Color.FromArgb(200, 230, 255))) g.FillRectangle(b, 1.5f, 2.5f, 13, 11);
                    using (var b = B(Green)) g.FillPolygon(b, new[] { new PointF(1.5f, 13.5f), new PointF(6, 7), new PointF(9, 10.5f), new PointF(11, 8.5f), new PointF(14.5f, 13.5f) });
                    using (var b = B(Color.FromArgb(255, 200, 0))) g.FillEllipse(b, 10, 4, 3, 3);
                    using (var p = P(Outline)) g.DrawRectangle(p, 1.5f, 2.5f, 13, 11);
                    break;
                case "table":
                    using (var b = B(Paper)) g.FillRectangle(b, 1.5f, 2.5f, 13, 11);
                    using (var b = B(BlueLight)) g.FillRectangle(b, 1.5f, 2.5f, 13, 3);
                    using (var p = P(Color.FromArgb(70, 90, 140)))
                    {
                        g.DrawRectangle(p, 1.5f, 2.5f, 13, 11);
                        g.DrawLine(p, 1.5f, 5.5f, 14.5f, 5.5f); g.DrawLine(p, 1.5f, 9.5f, 14.5f, 9.5f);
                        g.DrawLine(p, 6, 2.5f, 6, 13.5f); g.DrawLine(p, 10.5f, 2.5f, 10.5f, 13.5f);
                    }
                    break;
                case "link":
                    using (var p = P(BlueDark, 1.8f))
                    {
                        var st = g.Save(); g.TranslateTransform(8, 8); g.RotateTransform(-45);
                        g.DrawArc(p, -7, -2.5f, 7, 5, 90, 180); g.DrawLine(p, -3.5f, -2.5f, -1, -2.5f); g.DrawLine(p, -3.5f, 2.5f, -1, 2.5f);
                        g.DrawArc(p, 0, -2.5f, 7, 5, 270, 180); g.DrawLine(p, 1, -2.5f, 3.5f, -2.5f); g.DrawLine(p, 1, 2.5f, 3.5f, 2.5f);
                        g.DrawLine(p, -2.5f, 0, 2.5f, 0);
                        g.Restore(st);
                    }
                    break;
                case "date":
                    CalendarPage(g, BlueDark);
                    break;
                case "spell":
                    SansText(g, "ABC", BlueDark, 6.5f, 8, 4.5f);
                    using (var p = P(Green, 2f)) g.DrawLines(p, new[] { new PointF(4, 11), new PointF(7, 14), new PointF(13, 8) });
                    break;
                case "font":
                    Letter(g, "A", BlueDark, FontStyle.Bold, 13f, 6, 8);
                    Letter(g, "a", Red, FontStyle.Regular, 10f, 12, 10);
                    break;
                case "pagebreak":
                    Page(g, 3, 0.5f, 10, 6);
                    Page(g, 3, 9.5f, 10, 6);
                    using (var p = new Pen(BlueDark) { DashStyle = DashStyle.Dash }) g.DrawLine(p, 0, 8, 16, 8);
                    break;
                case "doc":
                case "app_text":
                    Page(g, 2, 0.5f, 12, 15);
                    using (var b = new LinearGradientBrush(new RectangleF(0, 3, 10, 10), Color.FromArgb(60, 110, 210), Color.FromArgb(20, 50, 140), 45f))
                        g.FillRectangle(b, 0.5f, 4, 9, 9);
                    using (var p = P(Color.FromArgb(10, 30, 90))) g.DrawRectangle(p, 0.5f, 4, 9, 9);
                    SansText(g, "T", Color.White, 8.5f, 5, 8.7f);
                    Lines(g, 10.5f, 5, 2, 5, 2, Color.FromArgb(90, 120, 190));
                    break;

                // ---------- Tabelle ----------
                case "sum":
                    SansText(g, "Σ", Color.FromArgb(30, 30, 30), 14, 8, 8, FontStyle.Bold);
                    break;
                case "function":
                    using (var f = new Font("Times New Roman", 11, FontStyle.Italic | FontStyle.Bold, GraphicsUnit.Pixel))
                    using (var b = B(Color.FromArgb(30, 30, 30))) g.DrawString("fx", f, b, 0, 1);
                    break;
                case "sortasc":
                case "sortdesc":
                    SansText(g, name == "sortasc" ? "A" : "Z", BlueDark, 6.5f, 4, 4);
                    SansText(g, name == "sortasc" ? "Z" : "A", Red, 6.5f, 4, 12);
                    using (var p = P(Color.FromArgb(40, 40, 40), 1.4f)) g.DrawLine(p, 12, 2, 12, 13);
                    using (var b = B(Color.FromArgb(40, 40, 40))) g.FillPolygon(b, new[] { new PointF(12, 15), new PointF(9, 11), new PointF(15, 11) });
                    break;
                case "chart":
                    using (var b = B(BlueLight)) g.FillRectangle(b, 2, 8, 3, 6);
                    using (var b = B(Red)) g.FillRectangle(b, 6.5f, 3, 3, 11);
                    using (var b = B(Color.FromArgb(240, 190, 30))) g.FillRectangle(b, 11, 6, 3, 8);
                    using (var p = P(Color.FromArgb(40, 40, 40))) { g.DrawLine(p, 1, 1, 1, 14.5f); g.DrawLine(p, 1, 14.5f, 15, 14.5f); }
                    break;
                case "currency":
                    SansText(g, "€", Green, 12, 8, 8);
                    break;
                case "percent":
                    SansText(g, "%", Color.FromArgb(40, 40, 40), 12, 8, 8);
                    break;
                case "thousands":
                    SansText(g, "000", Color.FromArgb(40, 40, 40), 6.5f, 8, 8);
                    break;
                case "decinc":
                    SansText(g, ",00", Color.FromArgb(40, 40, 40), 6f, 9, 4.5f);
                    SansText(g, ",000", BlueDark, 6f, 9, 11.5f);
                    break;
                case "decdec":
                    SansText(g, ",000", Color.FromArgb(40, 40, 40), 6f, 9, 4.5f);
                    SansText(g, ",00", BlueDark, 6f, 9, 11.5f);
                    break;
                case "merge":
                    using (var p = P(Color.FromArgb(90, 90, 90))) { g.DrawRectangle(p, 1.5f, 2.5f, 13, 11); }
                    StraightArrow(g, 2.5f, 8, 7.5f, BlueDark, 1.5f);
                    StraightArrow(g, 13.5f, 8, 8.5f, BlueDark, 1.5f);
                    break;
                case "borders":
                    using (var p = new Pen(Color.FromArgb(150, 150, 150)) { DashStyle = DashStyle.Dot })
                    { g.DrawLine(p, 8, 2, 8, 14); g.DrawLine(p, 2, 8, 14, 8); }
                    using (var p = P(Color.Black, 1.5f)) g.DrawRectangle(p, 2, 2, 12, 12);
                    break;
                case "fillcolor":
                    using (var b = B(Color.FromArgb(255, 255, 0))) g.FillRectangle(b, 1, 12, 14, 3.5f);
                    using (var b = B(Paper)) g.FillPolygon(b, new[] { new PointF(3, 6), new PointF(7, 2), new PointF(12, 7), new PointF(8, 11) });
                    using (var p = P(Color.FromArgb(60, 60, 60))) g.DrawPolygon(p, new[] { new PointF(3, 6), new PointF(7, 2), new PointF(12, 7), new PointF(8, 11) });
                    using (var b = B(BlueLight)) g.FillEllipse(b, 12, 7, 3, 4);
                    break;
                case "insertrow":
                case "insertcol":
                case "deleterow":
                case "deletecol":
                    using (var b = B(Paper)) g.FillRectangle(b, 1.5f, 1.5f, 12, 12);
                    using (var p = P(Color.FromArgb(120, 120, 120)))
                    {
                        g.DrawRectangle(p, 1.5f, 1.5f, 12, 12);
                        g.DrawLine(p, 1.5f, 5.5f, 13.5f, 5.5f); g.DrawLine(p, 1.5f, 9.5f, 13.5f, 9.5f);
                        g.DrawLine(p, 5.5f, 1.5f, 5.5f, 13.5f); g.DrawLine(p, 9.5f, 1.5f, 9.5f, 13.5f);
                    }
                    using (var b = B(Color.FromArgb(150, 255, 200, 80)))
                    {
                        if (name.EndsWith("row")) g.FillRectangle(b, 1.5f, 5.5f, 12, 4);
                        else g.FillRectangle(b, 5.5f, 1.5f, 4, 12);
                    }
                    Overlay(g, name.StartsWith("insert") ? "plus" : "minus");
                    break;
                case "filter":
                    using (var b = B(BlueLight)) g.FillPolygon(b, new[] { new PointF(1.5f, 2), new PointF(14.5f, 2), new PointF(9.5f, 8), new PointF(9.5f, 14), new PointF(6.5f, 12), new PointF(6.5f, 8) });
                    using (var p = P(BlueDark)) g.DrawPolygon(p, new[] { new PointF(1.5f, 2), new PointF(14.5f, 2), new PointF(9.5f, 8), new PointF(9.5f, 14), new PointF(6.5f, 12), new PointF(6.5f, 8) });
                    break;
                case "sheet":
                case "app_calc":
                    using (var b = B(Paper)) g.FillRectangle(b, 2.5f, 0.5f, 13, 15);
                    using (var p = P(Color.FromArgb(120, 150, 120)))
                    {
                        g.DrawRectangle(p, 2.5f, 0.5f, 13, 15);
                        for (float y = 4; y < 15; y += 3.5f) g.DrawLine(p, 2.5f, y, 15.5f, y);
                        g.DrawLine(p, 9, 0.5f, 9, 15.5f);
                    }
                    using (var b = new LinearGradientBrush(new RectangleF(0, 3, 10, 10), Color.FromArgb(70, 170, 90), Color.FromArgb(20, 100, 40), 45f))
                        g.FillRectangle(b, 0.5f, 4, 9, 9);
                    using (var p = P(Color.FromArgb(10, 70, 25))) g.DrawRectangle(p, 0.5f, 4, 9, 9);
                    SansText(g, "R", Color.White, 8.5f, 5, 8.7f);
                    break;

                // ---------- Mail ----------
                case "mail":
                    Envelope(g, new RectangleF(1.5f, 3.5f, 13, 9), Color.FromArgb(255, 245, 200));
                    break;
                case "mailread":
                    Envelope(g, new RectangleF(1.5f, 6.5f, 13, 8), Color.FromArgb(255, 250, 230), true);
                    break;
                case "newmail":
                    Envelope(g, new RectangleF(0.5f, 5.5f, 12, 8.5f), Color.FromArgb(255, 245, 200));
                    Overlay(g, "star");
                    break;
                case "reply":
                    Envelope(g, new RectangleF(4.5f, 6.5f, 11, 8), Color.FromArgb(255, 245, 200));
                    ArrowCurve(g, true, Color.FromArgb(160, 50, 160));
                    break;
                case "replyall":
                    Envelope(g, new RectangleF(4.5f, 6.5f, 11, 8), Color.FromArgb(255, 245, 200));
                    var st2 = g.Save(); g.TranslateTransform(-1.5f, 0); ArrowCurve(g, true, Color.FromArgb(200, 120, 200)); g.Restore(st2);
                    ArrowCurve(g, true, Color.FromArgb(160, 50, 160));
                    break;
                case "forward":
                    Envelope(g, new RectangleF(0.5f, 6.5f, 11, 8), Color.FromArgb(255, 245, 200));
                    StraightArrow(g, 5, 4, 15.5f, BlueDark, 2.2f);
                    break;
                case "send":
                    Envelope(g, new RectangleF(0.5f, 5, 10, 7), Color.FromArgb(255, 245, 200));
                    StraightArrow(g, 7, 12.5f, 15.5f, Green, 2.2f);
                    break;
                case "sendreceive":
                    StraightArrow(g, 1, 5, 14, Green, 2.4f);
                    StraightArrow(g, 15, 11, 2, BlueDark, 2.4f);
                    break;
                case "attachment":
                    using (var p = P(Color.FromArgb(80, 80, 90), 1.4f))
                    {
                        g.DrawLines(p, new[] { new PointF(10, 5), new PointF(10, 12) });
                        g.DrawArc(p, 5, 9.5f, 5, 5, 0, 180);
                        g.DrawLines(p, new[] { new PointF(5, 12), new PointF(5, 3.5f) });
                        g.DrawArc(p, 5, 1, 5.5f, 5, 180, 180);
                        g.DrawLines(p, new[] { new PointF(7.5f, 5), new PointF(7.5f, 11.5f) });
                    }
                    break;
                case "flag":
                    using (var p = P(Color.FromArgb(60, 60, 60), 1.4f)) g.DrawLine(p, 3, 1.5f, 3, 15);
                    using (var b = B(Red)) g.FillPolygon(b, new[] { new PointF(3.5f, 2), new PointF(14, 4), new PointF(10, 6.5f), new PointF(14, 9), new PointF(3.5f, 9) });
                    break;
                case "flagdone":
                    using (var p = P(Green, 2.2f)) g.DrawLines(p, new[] { new PointF(3, 8.5f), new PointF(6.5f, 12), new PointF(13, 4) });
                    break;
                case "inbox":
                    using (var b = new LinearGradientBrush(new RectangleF(1, 7, 14, 8), Color.FromArgb(240, 240, 250), Color.FromArgb(170, 180, 200), 90f))
                        g.FillPolygon(b, new[] { new PointF(1.5f, 8), new PointF(5, 8), new PointF(6, 10), new PointF(10, 10), new PointF(11, 8), new PointF(14.5f, 8), new PointF(14.5f, 14.5f), new PointF(1.5f, 14.5f) });
                    using (var p = P(Color.FromArgb(70, 80, 100))) g.DrawPolygon(p, new[] { new PointF(1.5f, 8), new PointF(5, 8), new PointF(6, 10), new PointF(10, 10), new PointF(11, 8), new PointF(14.5f, 8), new PointF(14.5f, 14.5f), new PointF(1.5f, 14.5f) });
                    Envelope(g, new RectangleF(4, 1.5f, 8, 5.5f), Color.FromArgb(255, 245, 200));
                    break;
                case "outbox":
                    Draw(g, "inbox");
                    using (var b = B(Green)) g.FillPolygon(b, new[] { new PointF(13, 0.5f), new PointF(16, 4), new PointF(10, 4) });
                    break;
                case "sent":
                    Envelope(g, new RectangleF(0.5f, 4.5f, 10, 7), Color.FromArgb(255, 245, 200));
                    StraightArrow(g, 9, 11.5f, 15.5f, BlueDark, 2f);
                    break;
                case "drafts":
                    Page(g, 2, 1, 10, 14);
                    Lines(g, 4, 5, 6, 4, 2.2f, Color.FromArgb(130, 130, 130));
                    using (var b = B(Color.FromArgb(240, 180, 40))) g.FillPolygon(b, new[] { new PointF(7, 14), new PointF(14, 6), new PointF(15.5f, 7.5f), new PointF(8.5f, 15.5f), new PointF(6.5f, 16) });
                    using (var p = P(Color.FromArgb(120, 80, 10), 0.8f)) g.DrawPolygon(p, new[] { new PointF(7, 14), new PointF(14, 6), new PointF(15.5f, 7.5f), new PointF(8.5f, 15.5f), new PointF(6.5f, 16) });
                    break;
                case "trash":
                    using (var b = new LinearGradientBrush(new RectangleF(3, 4, 10, 11), Color.FromArgb(220, 225, 235), Color.FromArgb(140, 150, 170), 0f))
                        g.FillPolygon(b, new[] { new PointF(3, 4.5f), new PointF(13, 4.5f), new PointF(12, 15), new PointF(4, 15) });
                    using (var p = P(Color.FromArgb(70, 80, 100)))
                    {
                        g.DrawPolygon(p, new[] { new PointF(3, 4.5f), new PointF(13, 4.5f), new PointF(12, 15), new PointF(4, 15) });
                        g.DrawLine(p, 6.5f, 6.5f, 6.8f, 13); g.DrawLine(p, 9.5f, 6.5f, 9.2f, 13);
                    }
                    using (var b = B(Color.FromArgb(110, 120, 140))) g.FillRectangle(b, 2, 2.5f, 12, 2);
                    using (var b = B(Color.FromArgb(110, 120, 140))) g.FillRectangle(b, 6, 1, 4, 2);
                    break;
                case "junk":
                    Envelope(g, new RectangleF(1.5f, 3.5f, 13, 9), Color.FromArgb(230, 230, 230));
                    using (var p = P(Red, 2f)) { g.DrawEllipse(p, 8, 8, 7, 7); g.DrawLine(p, 9.5f, 13.5f, 13.5f, 9.5f); }
                    break;
                case "search":
                    Folder(g, false);
                    using (var p = P(Color.FromArgb(40, 40, 40), 1.6f)) { g.DrawEllipse(p, 7, 6, 5.5f, 5.5f); g.DrawLine(p, 11.5f, 10.5f, 15, 14); }
                    break;
                case "mailbox":
                    using (var b = B(Color.FromArgb(240, 240, 240))) g.FillRectangle(b, 3, 7, 10, 8);
                    using (var p = P(Color.FromArgb(90, 90, 90))) g.DrawRectangle(p, 3, 7, 10, 8);
                    using (var b = B(Red)) g.FillPolygon(b, new[] { new PointF(1, 7.5f), new PointF(8, 1), new PointF(15, 7.5f) });
                    using (var b = B(BlueDark)) g.FillRectangle(b, 6.5f, 10, 3, 5);
                    break;
                case "calendar":
                    CalendarPage(g, Color.FromArgb(220, 70, 50));
                    break;
                case "dayview":
                    CalendarPage(g, BlueDark);
                    using (var b = B(Color.FromArgb(255, 200, 60))) g.FillRectangle(b, 5, 6.2f, 3, 8.2f);
                    break;
                case "workweek":
                case "weekview":
                    CalendarPage(g, BlueDark);
                    using (var b = B(Color.FromArgb(255, 200, 60))) g.FillRectangle(b, 1.8f, 9, 12.5f, 2.5f);
                    break;
                case "monthview":
                    CalendarPage(g, BlueDark);
                    using (var b = B(Color.FromArgb(255, 200, 60))) { g.FillRectangle(b, 2, 6.3f, 2.6f, 2.3f); g.FillRectangle(b, 8.4f, 11.7f, 2.6f, 2.5f); }
                    break;
                case "appointment":
                    CalendarPage(g, Color.FromArgb(220, 70, 50));
                    using (var b = B(Paper)) g.FillEllipse(b, 7, 7, 8.5f, 8.5f);
                    using (var p = P(BlueDark, 1.2f)) { g.DrawEllipse(p, 7, 7, 8.5f, 8.5f); g.DrawLine(p, 11.2f, 11.2f, 11.2f, 8.5f); g.DrawLine(p, 11.2f, 11.2f, 13.5f, 11.2f); }
                    break;
                case "meeting":
                    CalendarPage(g, Color.FromArgb(220, 70, 50));
                    Person(g, 6, 5, Color.FromArgb(60, 120, 200), 0.65f);
                    break;
                case "contact":
                    using (var b = B(Color.FromArgb(250, 245, 225))) g.FillRectangle(b, 0.5f, 2.5f, 15, 11);
                    using (var p = P(Color.FromArgb(140, 120, 80))) g.DrawRectangle(p, 0.5f, 2.5f, 15, 11);
                    Person(g, 0, 2.5f, Color.FromArgb(60, 120, 200), 0.65f);
                    Lines(g, 10, 6, 4, 3, 2.2f, Color.FromArgb(120, 120, 120));
                    break;
                case "contacts":
                case "addressbook":
                    using (var b = new LinearGradientBrush(new RectangleF(2, 1, 12, 14), Color.FromArgb(230, 110, 60), Color.FromArgb(170, 60, 30), 0f)) g.FillRectangle(b, 2.5f, 1.5f, 11, 13);
                    using (var p = P(Color.FromArgb(110, 40, 20))) g.DrawRectangle(p, 2.5f, 1.5f, 11, 13);
                    using (var b = B(Paper)) g.FillRectangle(b, 12.5f, 2.5f, 2.5f, 11);
                    Person(g, 3.5f, 3, Color.FromArgb(255, 240, 200), 0.6f);
                    break;
                case "user":
                    Person(g, 0, 0, Color.FromArgb(60, 120, 200));
                    break;
                case "users":
                    Person(g, 3, 0, Color.FromArgb(120, 160, 220), 0.8f);
                    Person(g, -1, 3, Color.FromArgb(60, 120, 200), 0.8f);
                    break;
                case "task":
                case "tasks":
                    using (var b = B(Color.FromArgb(190, 140, 70))) g.FillRectangle(b, 2.5f, 2, 11, 13);
                    using (var b = B(Paper)) g.FillRectangle(b, 4, 4, 8, 10);
                    using (var p = P(Color.FromArgb(110, 70, 20))) g.DrawRectangle(p, 2.5f, 2, 11, 13);
                    using (var b = B(Color.FromArgb(160, 160, 170))) g.FillRectangle(b, 5.5f, 1, 5, 2.5f);
                    using (var p = P(Green, 1.8f)) g.DrawLines(p, new[] { new PointF(5, 9), new PointF(7.5f, 11.5f), new PointF(11.5f, 6) });
                    break;
                case "note":
                    using (var b = B(Color.FromArgb(255, 250, 150))) g.FillRectangle(b, 1.5f, 1.5f, 13, 13);
                    using (var p = P(Color.FromArgb(180, 160, 60))) g.DrawRectangle(p, 1.5f, 1.5f, 13, 13);
                    Lines(g, 3.5f, 5, 9, 4, 2.4f, Color.FromArgb(180, 160, 60));
                    break;
                case "priorityhigh":
                    SansText(g, "!", Red, 14, 8, 8);
                    break;
                case "prioritylow":
                    using (var p = P(BlueDark, 2f)) g.DrawLine(p, 8, 2, 8, 11);
                    using (var b = B(BlueDark)) g.FillPolygon(b, new[] { new PointF(8, 15), new PointF(4, 10), new PointF(12, 10) });
                    break;
                case "move":
                    Folder(g, false);
                    StraightArrow(g, 2, 9, 12, BlueDark, 1.8f);
                    break;
                case "outofoffice":
                    using (var b = B(Color.FromArgb(255, 220, 90))) g.FillEllipse(b, 1, 1, 14, 14);
                    using (var p = P(Color.FromArgb(180, 120, 0))) g.DrawEllipse(p, 1, 1, 14, 14);
                    using (var p = P(Color.FromArgb(80, 50, 0), 1.3f)) { g.DrawLine(p, 8, 8, 8, 3.5f); g.DrawLine(p, 8, 8, 11.5f, 10); }
                    break;
                case "markread":
                    Draw(g, "mailread");
                    break;
                case "markunread":
                    Draw(g, "mail");
                    break;
                case "app_mail":
                    using (var b = new LinearGradientBrush(new RectangleF(0, 0, 16, 16), Color.FromArgb(255, 210, 90), Color.FromArgb(225, 140, 20), 45f)) g.FillEllipse(b, 0.5f, 0.5f, 15, 15);
                    using (var p = P(Color.FromArgb(160, 90, 0))) g.DrawEllipse(p, 0.5f, 0.5f, 15, 15);
                    Envelope(g, new RectangleF(3, 4.5f, 10, 7), Color.White);
                    break;
                case "app_office":
                    // Aktentasche (eigenes Symbol, bewusst ohne Ähnlichkeit zu fremden Logos)
                    using (var p = P(Color.FromArgb(90, 50, 20), 1.6f)) g.DrawRectangle(p, 5.5f, 1.8f, 5, 3);
                    using (var b = new LinearGradientBrush(new RectangleF(0, 4, 16, 11), Color.FromArgb(205, 140, 70), Color.FromArgb(130, 75, 25), 90f))
                        g.FillRectangle(b, 1, 4.5f, 14, 10);
                    using (var p = P(Color.FromArgb(80, 40, 10))) g.DrawRectangle(p, 1, 4.5f, 14, 10);
                    using (var b = B(Color.FromArgb(40, 90, 190))) g.FillRectangle(b, 1.5f, 8, 13, 1.6f);
                    using (var b = B(Color.FromArgb(255, 200, 50))) g.FillRectangle(b, 6.5f, 7, 3, 3.5f);
                    using (var p = P(Color.FromArgb(120, 80, 0), 0.8f)) g.DrawRectangle(p, 6.5f, 7, 3, 3.5f);
                    break;
                default:
                    using (var p = P(Color.Gray)) g.DrawRectangle(p, 2, 2, 12, 12);
                    break;
            }
        }
    }
}
