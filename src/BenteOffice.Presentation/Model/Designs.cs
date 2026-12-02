using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;

namespace BenteOffice.Presentation.Model
{
    /// <summary>Art der Zierelemente eines Designs.</summary>
    public enum AccentStyle
    {
        None,
        Waves,
        Sunrise,
        LeftBand,
        TitleBar,
        RuledPaper,
        StarDots,
        Bubbles,
        TopBar,
        ChalkFrame,
        Horizon
    }

    /// <summary>
    /// Entwurfsvorlage (Foliendesign): Hintergrund, Schriften, Farben und Zierelemente.
    /// Alle Designs sind eigene Entwürfe.
    /// </summary>
    public sealed class DesignTemplate
    {
        public string Key;
        public string Name;
        public Color BackTop = Color.White;
        public Color BackBottom = Color.White;
        public string TitleFont = "Arial";
        public Color TitleColor = Color.Black;
        public bool TitleBold;
        public TextAlign TitleAlign = TextAlign.Center;
        public string BodyFont = "Arial";
        public Color BodyColor = Color.Black;
        public Color BulletColor = Color.Empty;
        public char BulletChar = '•';
        public Color Accent1 = Color.FromArgb(51, 102, 204);
        public Color Accent2 = Color.FromArgb(255, 153, 0);
        public Color ShapeFill = Color.FromArgb(153, 204, 255);
        public Color ShapeLine = Color.FromArgb(36, 64, 128);
        public Color ShapeText = Color.Black;
        public AccentStyle Accent = AccentStyle.None;

        public bool IsDark
        {
            get
            {
                var c = BackTop;
                return (c.R * 299 + c.G * 587 + c.B * 114) / 1000 < 110;
            }
        }

        /// <summary>Hintergrund ohne Verlauf und Zierelemente (für den Export als Volltonfarbe).</summary>
        public bool IsPlain { get { return Accent == AccentStyle.None && BackTop.ToArgb() == BackBottom.ToArgb(); } }

        /// <summary>Bereich, in dem die Platzhalter liegen (z. B. rechts neben einem Farbband).</summary>
        public RectangleF LayoutArea(SizeF size)
        {
            switch (Accent)
            {
                case AccentStyle.LeftBand: return new RectangleF(size.Width * 0.09f, 0, size.Width * 0.91f, size.Height);
                case AccentStyle.ChalkFrame: return new RectangleF(size.Width * 0.03f, size.Height * 0.03f, size.Width * 0.94f, size.Height * 0.94f);
                default: return new RectangleF(0, 0, size.Width, size.Height);
            }
        }

        /// <summary>Durchschnittliche Hintergrundfarbe (z. B. für den Hintergrund des Textbearbeitungsfelds).</summary>
        public Color AverageBack(Color overrideBack)
        {
            if (!overrideBack.IsEmpty) return overrideBack;
            return Color.FromArgb((BackTop.R + BackBottom.R) / 2, (BackTop.G + BackBottom.G) / 2, (BackTop.B + BackBottom.B) / 2);
        }

        /// <summary>Zeichnet Hintergrund und Zierelemente in Folienkoordinaten (Punkt).</summary>
        public void DrawBackground(Graphics g, SizeF size, bool titleSlide, Color overrideBack)
        {
            var r = new RectangleF(0, 0, size.Width, size.Height);
            if (!overrideBack.IsEmpty)
            {
                using (var b = new SolidBrush(overrideBack)) g.FillRectangle(b, r);
            }
            else if (BackTop.ToArgb() == BackBottom.ToArgb())
            {
                using (var b = new SolidBrush(BackTop)) g.FillRectangle(b, r);
            }
            else
            {
                var gr = r; gr.Inflate(0, 1);
                using (var b = new LinearGradientBrush(gr, BackTop, BackBottom, 90f)) g.FillRectangle(b, r);
            }
            DrawAccents(g, size, titleSlide);
        }

        private static Color A(int a, Color c) { return Color.FromArgb(a, c); }

        private void DrawAccents(Graphics g, SizeF s, bool titleSlide)
        {
            float W = s.Width, H = s.Height;
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                switch (Accent)
                {
                    case AccentStyle.Waves:
                        for (int i = 0; i < 4; i++)
                        {
                            using (var path = new GraphicsPath())
                            {
                                float y0 = H * (0.86f + i * 0.03f);
                                path.AddBezier(-10, y0, W * 0.3f, y0 - H * 0.09f, W * 0.6f, y0 + H * 0.08f, W + 10, y0 - H * 0.04f);
                                using (var p = new Pen(A(110 - i * 20, Accent1), 2.2f - i * 0.4f)) g.DrawPath(p, path);
                            }
                        }
                        using (var path = new GraphicsPath())
                        {
                            float y0 = H * 0.93f;
                            path.AddBezier(-10, y0, W * 0.3f, y0 - H * 0.07f, W * 0.65f, y0 + H * 0.06f, W + 10, y0 - H * 0.03f);
                            path.AddLine(W + 10, y0 - H * 0.03f, W + 10, H + 5);
                            path.AddLine(W + 10, H + 5, -10, H + 5);
                            path.CloseFigure();
                            using (var b = new SolidBrush(A(70, Accent1))) g.FillPath(b, path);
                        }
                        break;

                    case AccentStyle.Sunrise:
                        {
                            float d = titleSlide ? H * 0.8f : H * 0.5f;
                            var sun = new RectangleF(W - d * 0.62f, -d * 0.38f, d, d);
                            using (var path = new GraphicsPath())
                            {
                                path.AddEllipse(sun);
                                using (var b = new PathGradientBrush(path) { CenterColor = A(200, Accent2), SurroundColors = new[] { A(0, Accent2) } })
                                    g.FillPath(b, path);
                            }
                            var band = new RectangleF(0, H * 0.94f, W, H * 0.06f);
                            using (var b = new LinearGradientBrush(new RectangleF(0, band.Y, W + 1, band.Height), Accent1, Accent2, 0f)) g.FillRectangle(b, band);
                            using (var p = new Pen(A(160, Accent1), 1.2f)) g.DrawLine(p, 0, H * 0.93f, W, H * 0.93f);
                        }
                        break;

                    case AccentStyle.LeftBand:
                        {
                            float bw = W * 0.065f;
                            using (var b = new LinearGradientBrush(new RectangleF(0, 0, bw + 1, H), Accent1, ControlPaintDark(Accent1), 0f)) g.FillRectangle(b, 0, 0, bw, H);
                            using (var b = new SolidBrush(Accent2)) g.FillRectangle(b, bw + 3, 0, 2.5f, H);
                            var area = LayoutArea(s);
                            if (!titleSlide)
                            {
                                var tr = LayoutEngine.TitleRect(area, false);
                                using (var p = new Pen(A(180, Accent1), 1.5f)) g.DrawLine(p, tr.Left, tr.Bottom + 4, tr.Right, tr.Bottom + 4);
                            }
                            else
                            {
                                var tr = LayoutEngine.TitleRect(area, true);
                                using (var p = new Pen(Accent2, 2.5f)) g.DrawLine(p, tr.Left + tr.Width * 0.15f, tr.Bottom + 6, tr.Right - tr.Width * 0.15f, tr.Bottom + 6);
                            }
                        }
                        break;

                    case AccentStyle.TitleBar:
                        {
                            var tr = LayoutEngine.TitleRect(LayoutArea(s), titleSlide);
                            var bar = titleSlide ? new RectangleF(0, tr.Bottom + 8, W, 5) : new RectangleF(0, tr.Bottom + 6, W, 4);
                            using (var b = new LinearGradientBrush(new RectangleF(0, bar.Y, W + 1, bar.Height), Accent2, A(0, Accent2), 0f)) g.FillRectangle(b, bar);
                            using (var b = new SolidBrush(A(255, Accent2))) g.FillRectangle(b, W * 0.05f, bar.Y, W * 0.12f, bar.Height);
                            using (var b = new SolidBrush(A(40, Color.White)))
                            {
                                g.FillEllipse(b, W * 0.82f, H * 0.78f, H * 0.35f, H * 0.35f);
                                g.FillEllipse(b, W * 0.9f, H * 0.7f, H * 0.16f, H * 0.16f);
                            }
                        }
                        break;

                    case AccentStyle.RuledPaper:
                        {
                            using (var p = new Pen(A(140, Accent1), 1f))
                            {
                                g.DrawRectangle(p, 10, 10, W - 20, H - 20);
                                g.DrawRectangle(p, 14, 14, W - 28, H - 28);
                            }
                            var tr = LayoutEngine.TitleRect(LayoutArea(s), titleSlide);
                            using (var p = new Pen(Accent1, 1.6f)) g.DrawLine(p, tr.Left + 10, tr.Bottom + 3, tr.Right - 10, tr.Bottom + 3);
                            using (var p = new Pen(A(150, Accent2), 0.8f)) g.DrawLine(p, tr.Left + 10, tr.Bottom + 7, tr.Right - 10, tr.Bottom + 7);
                        }
                        break;

                    case AccentStyle.StarDots:
                        {
                            var rnd = new Random(7);
                            for (int i = 0; i < 60; i++)
                            {
                                float x = (float)rnd.NextDouble() * W, y = (float)rnd.NextDouble() * H * 0.22f;
                                float d = 0.8f + (float)rnd.NextDouble() * 1.8f;
                                using (var b = new SolidBrush(A(90 + rnd.Next(120), Color.White))) g.FillEllipse(b, x, y, d, d);
                            }
                            using (var b = new LinearGradientBrush(new RectangleF(0, 0, W + 1, 6), A(0, Accent2), Accent2, 0f)) g.FillRectangle(b, 0, H * 0.965f, W, 3);
                            var tr = LayoutEngine.TitleRect(LayoutArea(s), titleSlide);
                            using (var b = new LinearGradientBrush(new RectangleF(tr.Left, 0, tr.Width + 1, 2), Accent2, A(0, Accent2), 0f)) g.FillRectangle(b, tr.Left, tr.Bottom + 4, tr.Width, 1.5f);
                        }
                        break;

                    case AccentStyle.Bubbles:
                        {
                            var circles = new[] { new RectangleF(W * 0.78f, H * 0.68f, H * 0.42f, H * 0.42f), new RectangleF(W * 0.7f, H * 0.86f, H * 0.18f, H * 0.18f), new RectangleF(W * 0.92f, H * 0.58f, H * 0.12f, H * 0.12f), new RectangleF(-H * 0.12f, -H * 0.12f, H * 0.3f, H * 0.3f) };
                            int i = 0;
                            foreach (var c in circles)
                            {
                                using (var b = new SolidBrush(A(i % 2 == 0 ? 60 : 90, i % 2 == 0 ? Accent1 : Accent2))) g.FillEllipse(b, c);
                                i++;
                            }
                        }
                        break;

                    case AccentStyle.TopBar:
                        {
                            var tr = LayoutEngine.TitleRect(LayoutArea(s), titleSlide);
                            var bar = titleSlide ? RectangleF.FromLTRB(0, tr.Top - 10, W, tr.Bottom + 10) : RectangleF.FromLTRB(0, 0, W, tr.Bottom + 8);
                            using (var b = new LinearGradientBrush(new RectangleF(0, bar.Y - 1, W, bar.Height + 2), Lighten(Accent1, 0.25f), Accent1, 90f)) g.FillRectangle(b, bar);
                            using (var b = new SolidBrush(Accent2)) g.FillRectangle(b, 0, bar.Bottom, W, 3.5f);
                            using (var b = new SolidBrush(A(50, Accent1))) g.FillRectangle(b, 0, H - 14, W, 14);
                        }
                        break;

                    case AccentStyle.ChalkFrame:
                        {
                            float f = Math.Min(W, H) * 0.028f;
                            using (var b = new LinearGradientBrush(new RectangleF(0, 0, W, H), Color.FromArgb(150, 100, 55), Color.FromArgb(105, 65, 30), 45f))
                            using (var path = new GraphicsPath())
                            {
                                path.AddRectangle(new RectangleF(0, 0, W, H));
                                path.AddRectangle(new RectangleF(f, f, W - 2 * f, H - 2 * f));
                                path.FillMode = FillMode.Alternate;
                                g.FillPath(b, path);
                            }
                            using (var p = new Pen(Color.FromArgb(70, 40, 15), 1f)) g.DrawRectangle(p, f, f, W - 2 * f, H - 2 * f);
                            using (var b = new SolidBrush(A(200, Color.White))) g.FillRectangle(b, W * 0.7f, H - f - 4, 26, 4);
                            using (var b = new SolidBrush(A(200, Color.FromArgb(255, 230, 120)))) g.FillRectangle(b, W * 0.7f + 32, H - f - 4, 18, 4);
                        }
                        break;

                    case AccentStyle.Horizon:
                        using (var path = new GraphicsPath())
                        {
                            path.AddBezier(-5, H * 0.88f, W * 0.25f, H * 0.8f, W * 0.55f, H * 0.95f, W + 5, H * 0.84f);
                            path.AddLine(W + 5, H * 0.84f, W + 5, H + 5);
                            path.AddLine(W + 5, H + 5, -5, H + 5);
                            path.CloseFigure();
                            using (var b = new LinearGradientBrush(new RectangleF(0, H * 0.78f, W, H * 0.23f), Accent2, ControlPaintDark(Accent2), 90f)) g.FillPath(b, path);
                        }
                        using (var path = new GraphicsPath())
                        {
                            path.AddBezier(-5, H * 0.93f, W * 0.35f, H * 0.86f, W * 0.7f, H * 0.99f, W + 5, H * 0.9f);
                            path.AddLine(W + 5, H * 0.9f, W + 5, H + 5);
                            path.AddLine(W + 5, H + 5, -5, H + 5);
                            path.CloseFigure();
                            using (var b = new SolidBrush(A(170, ControlPaintDark(Accent2)))) g.FillPath(b, path);
                        }
                        break;
                }
            }
            finally { g.SmoothingMode = old; }
        }

        private static Color ControlPaintDark(Color c)
        {
            return Color.FromArgb(c.A, (int)(c.R * 0.6), (int)(c.G * 0.6), (int)(c.B * 0.6));
        }

        private static Color Lighten(Color c, float f)
        {
            return Color.FromArgb(c.A, (int)(c.R + (255 - c.R) * f), (int)(c.G + (255 - c.G) * f), (int)(c.B + (255 - c.B) * f));
        }
    }

    /// <summary>Die mitgelieferten Foliendesigns.</summary>
    public static class DesignCatalog
    {
        public const string DefaultKey = "standard";

        private static readonly List<DesignTemplate> Designs = new List<DesignTemplate>
        {
            new DesignTemplate
            {
                Key = "standard", Name = "Standarddesign",
                BackTop = Color.White, BackBottom = Color.White,
                TitleFont = "Arial", TitleColor = Color.Black, BodyFont = "Arial", BodyColor = Color.Black,
                Accent1 = Color.FromArgb(51, 102, 204), Accent2 = Color.FromArgb(255, 153, 0),
                ShapeFill = Color.FromArgb(187, 224, 227), ShapeLine = Color.FromArgb(40, 60, 90)
            },
            new DesignTemplate
            {
                Key = "ozean", Name = "Ozean",
                BackTop = Color.FromArgb(0, 40, 120), BackBottom = Color.FromArgb(0, 105, 180),
                TitleFont = "Tahoma", TitleColor = Color.White, TitleBold = true,
                BodyFont = "Tahoma", BodyColor = Color.FromArgb(225, 238, 255), BulletColor = Color.FromArgb(255, 204, 0),
                Accent1 = Color.FromArgb(120, 210, 255), Accent2 = Color.FromArgb(255, 204, 0),
                ShapeFill = Color.FromArgb(0, 150, 210), ShapeLine = Color.FromArgb(180, 230, 255), ShapeText = Color.White,
                Accent = AccentStyle.Waves
            },
            new DesignTemplate
            {
                Key = "sonnenaufgang", Name = "Sonnenaufgang",
                BackTop = Color.FromArgb(255, 250, 238), BackBottom = Color.FromArgb(255, 222, 176),
                TitleFont = "Georgia", TitleColor = Color.FromArgb(150, 45, 0), TitleAlign = TextAlign.Left,
                BodyFont = "Verdana", BodyColor = Color.FromArgb(70, 40, 20), BulletColor = Color.FromArgb(230, 100, 0),
                Accent1 = Color.FromArgb(200, 60, 20), Accent2 = Color.FromArgb(255, 170, 40),
                ShapeFill = Color.FromArgb(255, 190, 110), ShapeLine = Color.FromArgb(160, 60, 10),
                Accent = AccentStyle.Sunrise, BulletChar = '►'
            },
            new DesignTemplate
            {
                Key = "wald", Name = "Wald",
                BackTop = Color.White, BackBottom = Color.FromArgb(228, 242, 224),
                TitleFont = "Trebuchet MS", TitleColor = Color.FromArgb(30, 90, 40), TitleBold = true, TitleAlign = TextAlign.Left,
                BodyFont = "Trebuchet MS", BodyColor = Color.FromArgb(40, 50, 40), BulletColor = Color.FromArgb(60, 140, 60),
                Accent1 = Color.FromArgb(46, 125, 50), Accent2 = Color.FromArgb(175, 205, 60),
                ShapeFill = Color.FromArgb(170, 215, 150), ShapeLine = Color.FromArgb(30, 90, 40),
                Accent = AccentStyle.LeftBand, BulletChar = '■'
            },
            new DesignTemplate
            {
                Key = "schiefer", Name = "Schiefer",
                BackTop = Color.FromArgb(70, 74, 82), BackBottom = Color.FromArgb(34, 36, 42),
                TitleFont = "Verdana", TitleColor = Color.White,
                BodyFont = "Verdana", BodyColor = Color.FromArgb(225, 225, 228), BulletColor = Color.FromArgb(255, 140, 30),
                Accent1 = Color.FromArgb(120, 125, 135), Accent2 = Color.FromArgb(255, 140, 30),
                ShapeFill = Color.FromArgb(255, 140, 30), ShapeLine = Color.FromArgb(255, 210, 160), ShapeText = Color.White,
                Accent = AccentStyle.TitleBar
            },
            new DesignTemplate
            {
                Key = "papier", Name = "Briefpapier",
                BackTop = Color.FromArgb(253, 250, 240), BackBottom = Color.FromArgb(245, 238, 218),
                TitleFont = "Georgia", TitleColor = Color.FromArgb(100, 50, 10), TitleBold = false,
                BodyFont = "Georgia", BodyColor = Color.FromArgb(60, 45, 30), BulletColor = Color.FromArgb(150, 80, 30),
                Accent1 = Color.FromArgb(140, 85, 40), Accent2 = Color.FromArgb(190, 150, 90),
                ShapeFill = Color.FromArgb(235, 215, 175), ShapeLine = Color.FromArgb(120, 70, 30),
                Accent = AccentStyle.RuledPaper, BulletChar = '–'
            },
            new DesignTemplate
            {
                Key = "mitternacht", Name = "Mitternacht",
                BackTop = Color.FromArgb(8, 14, 45), BackBottom = Color.FromArgb(30, 48, 105),
                TitleFont = "Georgia", TitleColor = Color.FromArgb(255, 215, 110),
                BodyFont = "Arial", BodyColor = Color.White, BulletColor = Color.FromArgb(255, 215, 110),
                Accent1 = Color.FromArgb(90, 120, 200), Accent2 = Color.FromArgb(255, 205, 90),
                ShapeFill = Color.FromArgb(60, 90, 170), ShapeLine = Color.FromArgb(255, 215, 110), ShapeText = Color.White,
                Accent = AccentStyle.StarDots
            },
            new DesignTemplate
            {
                Key = "lavendel", Name = "Lavendel",
                BackTop = Color.FromArgb(250, 246, 255), BackBottom = Color.FromArgb(226, 212, 246),
                TitleFont = "Trebuchet MS", TitleColor = Color.FromArgb(90, 40, 140),
                BodyFont = "Trebuchet MS", BodyColor = Color.FromArgb(55, 40, 75), BulletColor = Color.FromArgb(150, 90, 200),
                Accent1 = Color.FromArgb(150, 90, 200), Accent2 = Color.FromArgb(230, 120, 180),
                ShapeFill = Color.FromArgb(205, 180, 240), ShapeLine = Color.FromArgb(90, 40, 140),
                Accent = AccentStyle.Bubbles
            },
            new DesignTemplate
            {
                Key = "klassisch", Name = "Klassisch Blau",
                BackTop = Color.White, BackBottom = Color.White,
                TitleFont = "Arial", TitleColor = Color.White, TitleBold = true,
                BodyFont = "Arial", BodyColor = Color.FromArgb(20, 30, 60), BulletColor = Color.FromArgb(0, 51, 153),
                Accent1 = Color.FromArgb(0, 51, 153), Accent2 = Color.FromArgb(255, 204, 0),
                ShapeFill = Color.FromArgb(153, 180, 230), ShapeLine = Color.FromArgb(0, 51, 153),
                Accent = AccentStyle.TopBar, BulletChar = '■'
            },
            new DesignTemplate
            {
                Key = "kreide", Name = "Kreidetafel",
                BackTop = Color.FromArgb(46, 82, 58), BackBottom = Color.FromArgb(30, 60, 42),
                TitleFont = "Trebuchet MS", TitleColor = Color.FromArgb(255, 245, 200),
                BodyFont = "Trebuchet MS", BodyColor = Color.FromArgb(240, 240, 235), BulletColor = Color.FromArgb(255, 230, 120),
                Accent1 = Color.FromArgb(150, 100, 55), Accent2 = Color.FromArgb(255, 230, 120),
                ShapeFill = Color.FromArgb(90, 130, 100), ShapeLine = Color.FromArgb(240, 240, 235), ShapeText = Color.White,
                Accent = AccentStyle.ChalkFrame, BulletChar = '–'
            },
            new DesignTemplate
            {
                Key = "horizont", Name = "Horizont",
                BackTop = Color.FromArgb(170, 205, 245), BackBottom = Color.FromArgb(250, 252, 255),
                TitleFont = "Verdana", TitleColor = Color.FromArgb(20, 60, 120), TitleBold = true,
                BodyFont = "Verdana", BodyColor = Color.FromArgb(30, 40, 60), BulletColor = Color.FromArgb(60, 140, 60),
                Accent1 = Color.FromArgb(30, 90, 170), Accent2 = Color.FromArgb(110, 170, 80),
                ShapeFill = Color.FromArgb(170, 210, 150), ShapeLine = Color.FromArgb(30, 90, 170),
                Accent = AccentStyle.Horizon
            }
        };

        public static IList<DesignTemplate> All { get { return Designs.AsReadOnly(); } }

        public static DesignTemplate Get(string key)
        {
            return Designs.FirstOrDefault(d => string.Equals(d.Key, key, StringComparison.OrdinalIgnoreCase)) ?? Designs[0];
        }

        public static bool Exists(string key)
        {
            return Designs.Any(d => string.Equals(d.Key, key, StringComparison.OrdinalIgnoreCase));
        }
    }
}
