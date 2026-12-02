using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace BenteOffice.Common.Icons
{
    /// <summary>
    /// Detailliertere Symbole im Stil der Office-2003-Symbolleisten: Farbverläufe, Glanzlichter
    /// und dunkle Konturen. Eigene Zeichnungen – keine Grafiken oder Logos von Microsoft.
    /// </summary>
    public static partial class IconFactory
    {
        // ---------------- Hilfsfunktionen ----------------

        private static Color Lt(Color c, float f) { return Color.FromArgb(c.A, (int)(c.R + (255 - c.R) * f), (int)(c.G + (255 - c.G) * f), (int)(c.B + (255 - c.B) * f)); }
        private static Color Dk(Color c, float f) { return Color.FromArgb(c.A, (int)(c.R * (1 - f)), (int)(c.G * (1 - f)), (int)(c.B * (1 - f))); }

        private static GraphicsPath RoundRect(float x, float y, float w, float h, float r)
        {
            var p = new GraphicsPath();
            float d = r * 2;
            p.AddArc(x, y, d, d, 180, 90);
            p.AddArc(x + w - d, y, d, d, 270, 90);
            p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            p.AddArc(x, y + h - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        private static GraphicsPath Poly(params float[] xy)
        {
            var p = new GraphicsPath();
            var pts = new PointF[xy.Length / 2];
            for (int i = 0; i < pts.Length; i++) pts[i] = new PointF(xy[i * 2], xy[i * 2 + 1]);
            p.AddPolygon(pts);
            return p;
        }

        /// <summary>Füllt eine Form mit Verlauf (oben hell, unten dunkel) und zeichnet die Kontur.</summary>
        private static void Shape(Graphics g, GraphicsPath path, Color light, Color dark, Color outline, float angle = 90f)
        {
            var b = path.GetBounds();
            if (b.Width <= 0 || b.Height <= 0) return;
            b.Inflate(0.5f, 0.5f);
            using (var br = new LinearGradientBrush(b, light, dark, angle)) g.FillPath(br, path);
            using (var p = new Pen(outline, 0.9f) { LineJoin = LineJoin.Round }) g.DrawPath(p, path);
        }

        /// <summary>Plastischer Strich: dunkle Kontur, darüber heller Kern.</summary>
        private static void Stroke3D(Graphics g, GraphicsPath path, float width, Color core, Color edge)
        {
            using (var p = new Pen(edge, width + 1.3f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round }) g.DrawPath(p, path);
            using (var p = new Pen(core, width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round }) g.DrawPath(p, path);
        }

        private static void Shine(Graphics g, RectangleF r)
        {
            using (var br = new LinearGradientBrush(new RectangleF(r.X, r.Y, r.Width, r.Height + 0.1f), Color.FromArgb(170, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                g.FillRectangle(br, r);
        }

        private static void OfficePage(Graphics g, float x, float y, float w, float h, bool lines = false)
        {
            float f = 4f;
            using (var path = Poly(x, y, x + w - f, y, x + w, y + f, x + w, y + h, x, y + h))
                Shape(g, path, Color.White, Color.FromArgb(214, 226, 245), Color.FromArgb(96, 112, 140), 45f);
            using (var corner = Poly(x + w - f, y, x + w - f, y + f, x + w, y + f))
                Shape(g, corner, Color.FromArgb(250, 250, 255), Color.FromArgb(170, 185, 210), Color.FromArgb(96, 112, 140));
            if (lines)
                using (var p = new Pen(Color.FromArgb(120, 150, 205), 0.8f))
                    for (float ly = y + 4.5f; ly < y + h - 1.5f; ly += 2f) g.DrawLine(p, x + 2, ly, x + w - 2 - (ly > y + h - 4 ? 3 : 0), ly);
        }

        private static void OfficeEnvelope(Graphics g, RectangleF r)
        {
            using (var path = RoundRect(r.X, r.Y, r.Width, r.Height, 0.8f))
                Shape(g, path, Color.FromArgb(255, 252, 228), Color.FromArgb(236, 214, 140), Color.FromArgb(150, 115, 40));
            using (var p = new Pen(Color.FromArgb(170, 135, 55), 0.9f) { LineJoin = LineJoin.Round })
            {
                g.DrawLines(p, new[] { new PointF(r.X + 0.5f, r.Y + 0.6f), new PointF(r.X + r.Width / 2, r.Y + r.Height * 0.58f), new PointF(r.Right - 0.5f, r.Y + 0.6f) });
                g.DrawLine(p, r.X + 0.6f, r.Bottom - 0.6f, r.X + r.Width * 0.38f, r.Y + r.Height * 0.45f);
                g.DrawLine(p, r.Right - 0.6f, r.Bottom - 0.6f, r.Right - r.Width * 0.38f, r.Y + r.Height * 0.45f);
            }
        }

        private static void CurvedArrow(Graphics g, bool left, Color light, Color dark, float dx = 0)
        {
            var st = g.Save();
            g.TranslateTransform(dx, 0);
            if (!left) { g.TranslateTransform(16, 0); g.ScaleTransform(-1, 1); }
            using (var path = new GraphicsPath())
            {
                path.AddArc(4.5f, 3.5f, 10f, 9.5f, 270, 200);
                Stroke3D(g, path, 2.4f, light, dark);
            }
            using (var head = Poly(1.2f, 4.2f, 6.6f, 0.4f, 6.6f, 8f))
                Shape(g, head, light, dark, dark);
            g.Restore(st);
        }

        private static void StraightArrow3D(Graphics g, float x1, float y, float x2, Color light, Color dark)
        {
            int dir = x2 > x1 ? 1 : -1;
            using (var path = Poly(x1, y - 1.4f, x2 - dir * 4.5f, y - 1.4f, x2 - dir * 4.5f, y - 4, x2, y, x2 - dir * 4.5f, y + 4, x2 - dir * 4.5f, y + 1.4f, x1, y + 1.4f))
                Shape(g, path, light, dark, Dk(dark, 0.3f));
        }

        private static void Sparkle(Graphics g, float cx, float cy, float r)
        {
            using (var path = new GraphicsPath())
            {
                path.AddPolygon(Star(cx, cy, r, r * 0.42f));
                Shape(g, path, Color.FromArgb(255, 250, 170), Color.FromArgb(250, 190, 20), Color.FromArgb(180, 120, 0));
            }
        }

        private static readonly Color BlueLt = Color.FromArgb(110, 165, 245);
        private static readonly Color BlueDk = Color.FromArgb(20, 60, 165);
        private static readonly Color Edge = Color.FromArgb(40, 50, 75);

        // ---------------- Symbole ----------------

        private static bool DrawOffice(Graphics g, string name)
        {
            switch (name)
            {
                case "new":
                    OfficePage(g, 3, 1, 10.5f, 14);
                    return true;

                case "open":
                    using (var back = Poly(1, 3, 5.5f, 3, 6.8f, 4.6f, 13.5f, 4.6f, 13.5f, 13.5f, 1, 13.5f))
                        Shape(g, back, Color.FromArgb(240, 200, 90), Color.FromArgb(200, 140, 30), Color.FromArgb(150, 100, 20));
                    OfficePage(g, 4, 2, 8, 9);
                    using (var front = Poly(3.2f, 7, 15.6f, 7, 13.6f, 13.5f, 1, 13.5f))
                        Shape(g, front, Color.FromArgb(255, 240, 170), Color.FromArgb(240, 190, 60), Color.FromArgb(160, 110, 20));
                    return true;

                case "folder":
                    using (var back = Poly(1, 3, 5.5f, 3, 6.8f, 4.6f, 14.5f, 4.6f, 14.5f, 13.5f, 1, 13.5f))
                        Shape(g, back, Color.FromArgb(240, 200, 90), Color.FromArgb(200, 140, 30), Color.FromArgb(150, 100, 20));
                    using (var front = RoundRect(1, 6, 13.5f, 7.5f, 0.6f))
                        Shape(g, front, Color.FromArgb(255, 238, 160), Color.FromArgb(242, 190, 60), Color.FromArgb(160, 110, 20));
                    Shine(g, new RectangleF(1.6f, 6.4f, 12.4f, 2.2f));
                    return true;

                case "save":
                    using (var body = RoundRect(1.5f, 1.5f, 13, 13, 1.3f))
                        Shape(g, body, Color.FromArgb(105, 145, 230), Color.FromArgb(25, 55, 150), Color.FromArgb(18, 36, 100));
                    using (var label = RoundRect(3.5f, 2, 9, 6, 0.5f))
                        Shape(g, label, Color.White, Color.FromArgb(225, 230, 240), Color.FromArgb(120, 130, 160));
                    using (var p = new Pen(Color.FromArgb(150, 170, 215), 0.8f)) { g.DrawLine(p, 5, 4, 11, 4); g.DrawLine(p, 5, 6, 11, 6); }
                    using (var shutter = RoundRect(4.5f, 9.5f, 7, 5, 0.4f))
                        Shape(g, shutter, Color.FromArgb(235, 238, 245), Color.FromArgb(160, 168, 185), Color.FromArgb(80, 88, 110));
                    using (var b = new SolidBrush(Color.FromArgb(30, 45, 90))) g.FillRectangle(b, 9.2f, 10.5f, 1.5f, 3);
                    return true;

                case "print":
                    OfficePage(g, 4, 1, 8, 6, true);
                    using (var body = RoundRect(1, 6, 14, 6.5f, 1.2f))
                        Shape(g, body, Color.FromArgb(240, 242, 248), Color.FromArgb(150, 155, 172), Color.FromArgb(70, 75, 95));
                    using (var b = new SolidBrush(Color.FromArgb(60, 64, 80))) g.FillRectangle(b, 3, 9.6f, 10, 1);
                    using (var b = new SolidBrush(Color.FromArgb(60, 190, 70))) g.FillEllipse(b, 11.6f, 7.2f, 1.6f, 1.6f);
                    OfficePage(g, 3.5f, 10.5f, 9, 4.5f);
                    return true;

                case "printpreview":
                    OfficePage(g, 1, 1, 10, 13, true);
                    using (var p = new GraphicsPath()) { p.AddLine(10.5f, 10.5f, 14.6f, 14.6f); Stroke3D(g, p, 2f, Color.FromArgb(90, 90, 100), Color.FromArgb(30, 30, 35)); }
                    using (var glass = new GraphicsPath())
                    {
                        glass.AddEllipse(5.2f, 5.2f, 6.6f, 6.6f);
                        using (var br = new LinearGradientBrush(new RectangleF(5, 5, 7, 7), Color.FromArgb(220, 240, 255), Color.FromArgb(120, 180, 240), 45f)) g.FillPath(br, glass);
                        using (var pen = new Pen(Color.FromArgb(50, 60, 80), 1.2f)) g.DrawPath(pen, glass);
                    }
                    return true;

                case "cut":
                    using (var p = new GraphicsPath()) { p.AddLine(5.2f, 1, 9.6f, 10); Stroke3D(g, p, 1.3f, Color.FromArgb(225, 230, 240), Color.FromArgb(80, 85, 100)); }
                    using (var p = new GraphicsPath()) { p.AddLine(10.8f, 1, 6.4f, 10); Stroke3D(g, p, 1.3f, Color.FromArgb(240, 242, 250), Color.FromArgb(80, 85, 100)); }
                    using (var pen = new Pen(Color.FromArgb(200, 40, 30), 1.8f)) { g.DrawEllipse(pen, 1.8f, 10, 4.6f, 4.6f); g.DrawEllipse(pen, 9.6f, 10, 4.6f, 4.6f); }
                    using (var pen = new Pen(Color.FromArgb(250, 120, 90), 0.7f)) { g.DrawArc(pen, 2.4f, 10.6f, 3.4f, 3.4f, 180, 90); g.DrawArc(pen, 10.2f, 10.6f, 3.4f, 3.4f, 180, 90); }
                    return true;

                case "copy":
                    OfficePage(g, 1, 1, 8.5f, 10.5f, true);
                    OfficePage(g, 6, 4.5f, 8.5f, 10.5f, true);
                    return true;

                case "paste":
                    using (var board = RoundRect(1.5f, 2.5f, 10, 12.5f, 1))
                        Shape(g, board, Color.FromArgb(225, 175, 105), Color.FromArgb(155, 100, 40), Color.FromArgb(100, 60, 20));
                    using (var clip = RoundRect(4, 1, 5, 3.2f, 0.8f))
                        Shape(g, clip, Color.FromArgb(240, 240, 248), Color.FromArgb(150, 155, 170), Color.FromArgb(70, 75, 90));
                    OfficePage(g, 6.5f, 5.5f, 8.5f, 10, true);
                    return true;

                case "undo":
                    CurvedArrow(g, true, BlueLt, BlueDk);
                    return true;
                case "redo":
                    CurvedArrow(g, false, BlueLt, BlueDk);
                    return true;

                case "find":
                    // Fernglas
                    using (var l = RoundRect(1, 5, 6, 9.5f, 2.6f)) Shape(g, l, Color.FromArgb(110, 120, 150), Color.FromArgb(25, 30, 50), Color.FromArgb(10, 10, 20));
                    using (var r = RoundRect(9, 5, 6, 9.5f, 2.6f)) Shape(g, r, Color.FromArgb(110, 120, 150), Color.FromArgb(25, 30, 50), Color.FromArgb(10, 10, 20));
                    using (var bridge = RoundRect(6, 6.5f, 4, 3.5f, 0.8f)) Shape(g, bridge, Color.FromArgb(120, 125, 150), Color.FromArgb(40, 45, 65), Color.FromArgb(10, 10, 20));
                    using (var t1 = RoundRect(2, 1.5f, 4, 4.5f, 1)) Shape(g, t1, Color.FromArgb(150, 160, 185), Color.FromArgb(50, 55, 80), Color.FromArgb(10, 10, 20));
                    using (var t2 = RoundRect(10, 1.5f, 4, 4.5f, 1)) Shape(g, t2, Color.FromArgb(150, 160, 185), Color.FromArgb(50, 55, 80), Color.FromArgb(10, 10, 20));
                    using (var lens = new LinearGradientBrush(new RectangleF(1, 10, 14, 4), Color.FromArgb(170, 220, 255), Color.FromArgb(40, 110, 220), 90f))
                    {
                        g.FillEllipse(lens, 1.8f, 10.3f, 4.4f, 3.6f);
                        g.FillEllipse(lens, 9.8f, 10.3f, 4.4f, 3.6f);
                    }
                    return true;

                case "delete":
                case "close":
                    using (var p = new GraphicsPath()) { p.AddLine(3.5f, 3.5f, 12.5f, 12.5f); Stroke3D(g, p, 2.6f, Color.FromArgb(240, 80, 70), Color.FromArgb(140, 10, 10)); }
                    using (var p = new GraphicsPath()) { p.AddLine(12.5f, 3.5f, 3.5f, 12.5f); Stroke3D(g, p, 2.6f, Color.FromArgb(240, 80, 70), Color.FromArgb(140, 10, 10)); }
                    using (var pen = new Pen(Color.FromArgb(140, 255, 200, 190), 0.8f)) { g.DrawLine(pen, 4.2f, 3.6f, 7.4f, 6.8f); g.DrawLine(pen, 11.6f, 3.6f, 9.6f, 5.6f); }
                    return true;

                case "help":
                    using (var circle = new GraphicsPath())
                    {
                        circle.AddEllipse(1, 1, 14, 14);
                        using (var pb = new PathGradientBrush(circle) { CenterPoint = new PointF(6, 5), CenterColor = Color.FromArgb(150, 200, 255), SurroundColors = new[] { Color.FromArgb(20, 70, 175) } })
                            g.FillPath(pb, circle);
                        using (var pen = new Pen(Color.FromArgb(15, 45, 120), 0.9f)) g.DrawPath(pen, circle);
                    }
                    SansText(g, "?", Color.White, 11, 8, 8.5f);
                    return true;

                case "refresh":
                    using (var p = new GraphicsPath()) { p.AddArc(2.5f, 2.5f, 11, 11, 30, 280); Stroke3D(g, p, 2f, Color.FromArgb(110, 210, 110), Color.FromArgb(20, 110, 30)); }
                    using (var head = Poly(15.2f, 2.4f, 14.6f, 9.2f, 9, 6))
                        Shape(g, head, Color.FromArgb(110, 210, 110), Color.FromArgb(30, 130, 40), Color.FromArgb(20, 100, 30));
                    return true;

                // ---------- Mail ----------
                case "mail":
                    OfficeEnvelope(g, new RectangleF(1, 3.5f, 14, 9.5f));
                    return true;
                case "mailread":
                    using (var flap = Poly(1, 7, 8, 2, 15, 7))
                        Shape(g, flap, Color.FromArgb(255, 250, 220), Color.FromArgb(230, 205, 130), Color.FromArgb(150, 115, 40));
                    OfficePage(g, 3.5f, 3.5f, 9, 7, true);
                    OfficeEnvelope(g, new RectangleF(1, 7, 14, 7.5f));
                    return true;
                case "newmail":
                    OfficeEnvelope(g, new RectangleF(0.5f, 5, 12.5f, 9));
                    Sparkle(g, 12, 4, 4f);
                    return true;
                case "reply":
                    OfficeEnvelope(g, new RectangleF(4, 6, 11.5f, 8.5f));
                    CurvedArrow(g, true, Color.FromArgb(225, 120, 225), Color.FromArgb(120, 20, 130));
                    return true;
                case "replyall":
                    OfficeEnvelope(g, new RectangleF(4, 6, 11.5f, 8.5f));
                    CurvedArrow(g, true, Color.FromArgb(240, 170, 240), Color.FromArgb(150, 60, 160), -1.6f);
                    CurvedArrow(g, true, Color.FromArgb(225, 120, 225), Color.FromArgb(120, 20, 130), 1f);
                    return true;
                case "forward":
                    OfficeEnvelope(g, new RectangleF(0.5f, 6, 11.5f, 8.5f));
                    StraightArrow3D(g, 5, 4.2f, 15.5f, BlueLt, BlueDk);
                    return true;
                case "send":
                    OfficeEnvelope(g, new RectangleF(0.5f, 3.5f, 11, 8));
                    StraightArrow3D(g, 6.5f, 12, 15.5f, Color.FromArgb(120, 220, 120), Color.FromArgb(20, 120, 30));
                    return true;
                case "sendreceive":
                    StraightArrow3D(g, 0.8f, 4.8f, 14.5f, Color.FromArgb(120, 220, 120), Color.FromArgb(20, 120, 30));
                    StraightArrow3D(g, 15.2f, 11.2f, 1.5f, BlueLt, BlueDk);
                    return true;
                case "attachment":
                    using (var p = new GraphicsPath())
                    {
                        p.AddLine(10.5f, 4.5f, 10.5f, 11.8f);
                        p.AddArc(5, 9.5f, 5.5f, 5.5f, 0, 180);
                        p.AddLine(5, 12.2f, 5, 3.6f);
                        p.AddArc(5, 0.8f, 3.8f, 3.8f, 180, 180);
                        p.AddLine(8.8f, 2.7f, 8.8f, 11);
                        Stroke3D(g, p, 0.9f, Color.FromArgb(225, 228, 238), Color.FromArgb(70, 75, 95));
                    }
                    return true;
                case "flag":
                    using (var pole = new GraphicsPath()) { pole.AddLine(3, 1.5f, 3, 15); Stroke3D(g, pole, 1f, Color.FromArgb(170, 170, 180), Color.FromArgb(50, 50, 60)); }
                    using (var cloth = Poly(3.6f, 1.8f, 14.5f, 3.6f, 10.6f, 6.4f, 14.5f, 9.4f, 3.6f, 9.4f))
                        Shape(g, cloth, Color.FromArgb(250, 100, 90), Color.FromArgb(185, 20, 20), Color.FromArgb(120, 10, 10));
                    return true;
                case "inbox":
                    using (var tray = Poly(1, 8, 4.8f, 8, 6, 10.2f, 10, 10.2f, 11.2f, 8, 15, 8, 15, 14.8f, 1, 14.8f))
                        Shape(g, tray, Color.FromArgb(235, 240, 250), Color.FromArgb(150, 165, 195), Color.FromArgb(60, 72, 100));
                    OfficeEnvelope(g, new RectangleF(3.5f, 1.2f, 9, 6));
                    return true;
                case "sent":
                    OfficeEnvelope(g, new RectangleF(0.5f, 3, 11, 8));
                    StraightArrow3D(g, 7, 12, 15.5f, BlueLt, BlueDk);
                    return true;
                case "drafts":
                    OfficePage(g, 2, 1, 10, 14, true);
                    using (var pencil = Poly(6.5f, 14.5f, 13.6f, 6, 15.6f, 7.8f, 8.6f, 16, 6, 16))
                        Shape(g, pencil, Color.FromArgb(255, 215, 90), Color.FromArgb(220, 150, 20), Color.FromArgb(120, 80, 10));
                    return true;
                case "trash":
                    using (var bin = Poly(3, 4.5f, 13, 4.5f, 12, 15, 4, 15))
                        Shape(g, bin, Color.FromArgb(225, 232, 245), Color.FromArgb(130, 145, 175), Color.FromArgb(55, 65, 95), 0f);
                    using (var p = new Pen(Color.FromArgb(90, 100, 130), 0.8f)) { g.DrawLine(p, 6.3f, 6.5f, 6.6f, 13.2f); g.DrawLine(p, 9.7f, 6.5f, 9.4f, 13.2f); }
                    using (var lid = RoundRect(2, 2.4f, 12, 2.2f, 0.6f))
                        Shape(g, lid, Color.FromArgb(200, 210, 230), Color.FromArgb(110, 125, 155), Color.FromArgb(55, 65, 95));
                    using (var handle = RoundRect(6, 1, 4, 1.8f, 0.5f))
                        Shape(g, handle, Color.FromArgb(200, 210, 230), Color.FromArgb(110, 125, 155), Color.FromArgb(55, 65, 95));
                    return true;
                case "calendar":
                case "date":
                    using (var page = RoundRect(1.5f, 2.5f, 13, 12.5f, 1))
                        Shape(g, page, Color.White, Color.FromArgb(220, 228, 240), Color.FromArgb(90, 100, 125));
                    using (var head = RoundRect(1.5f, 2.5f, 13, 4, 1))
                        Shape(g, head, Color.FromArgb(240, 110, 90), Color.FromArgb(180, 40, 30), Color.FromArgb(120, 25, 20));
                    using (var p = new Pen(Color.FromArgb(170, 180, 200), 0.7f))
                    {
                        for (float x = 4.75f; x < 14; x += 3.25f) g.DrawLine(p, x, 6.5f, x, 14.5f);
                        for (float y = 9.2f; y < 14.5f; y += 2.7f) g.DrawLine(p, 1.6f, y, 14.4f, y);
                    }
                    using (var b = new SolidBrush(Color.FromArgb(255, 205, 70))) g.FillRectangle(b, 8.1f, 9.4f, 3, 2.5f);
                    using (var p = new GraphicsPath()) { p.AddLine(5, 1, 5, 4); Stroke3D(g, p, 0.9f, Color.FromArgb(220, 220, 230), Color.FromArgb(60, 60, 70)); }
                    using (var p = new GraphicsPath()) { p.AddLine(11, 1, 11, 4); Stroke3D(g, p, 0.9f, Color.FromArgb(220, 220, 230), Color.FromArgb(60, 60, 70)); }
                    return true;
                case "task":
                case "tasks":
                    using (var board = RoundRect(2.5f, 2, 11, 13.5f, 1))
                        Shape(g, board, Color.FromArgb(225, 175, 105), Color.FromArgb(155, 100, 40), Color.FromArgb(100, 60, 20));
                    OfficePage(g, 4, 4, 8, 10);
                    using (var clip = RoundRect(5.5f, 1, 5, 2.8f, 0.7f))
                        Shape(g, clip, Color.FromArgb(240, 240, 248), Color.FromArgb(150, 155, 170), Color.FromArgb(70, 75, 90));
                    using (var p = new GraphicsPath()) { p.AddLines(new[] { new PointF(5.3f, 9), new PointF(7.6f, 11.5f), new PointF(11.6f, 5.8f) }); Stroke3D(g, p, 1.5f, Color.FromArgb(90, 200, 90), Color.FromArgb(20, 100, 25)); }
                    return true;
                case "contacts":
                case "addressbook":
                    using (var book = RoundRect(2.5f, 1.5f, 11, 13, 0.8f))
                        Shape(g, book, Color.FromArgb(240, 130, 80), Color.FromArgb(165, 55, 25), Color.FromArgb(100, 30, 10), 0f);
                    using (var pages = RoundRect(12.5f, 2.5f, 2.5f, 11, 0.4f))
                        Shape(g, pages, Color.White, Color.FromArgb(215, 215, 225), Color.FromArgb(120, 120, 135));
                    Person(g, 3.4f, 2.6f, Color.FromArgb(255, 240, 200), 0.62f);
                    return true;
                case "browser":
                    using (var globe = new GraphicsPath())
                    {
                        globe.AddEllipse(1, 1, 14, 14);
                        using (var pb = new PathGradientBrush(globe) { CenterPoint = new PointF(5.5f, 5), CenterColor = Color.FromArgb(170, 220, 255), SurroundColors = new[] { Color.FromArgb(25, 90, 190) } })
                            g.FillPath(pb, globe);
                        using (var land = new SolidBrush(Color.FromArgb(200, 70, 170, 70)))
                        {
                            g.FillPolygon(land, new[] { new PointF(3, 5), new PointF(6.5f, 3.5f), new PointF(8, 6), new PointF(6, 8.5f), new PointF(3.5f, 8) });
                            g.FillPolygon(land, new[] { new PointF(8.5f, 9), new PointF(12.5f, 8), new PointF(13, 11.5f), new PointF(10, 13.5f) });
                        }
                        using (var pen = new Pen(Color.FromArgb(150, 255, 255, 255), 0.7f))
                        {
                            g.DrawEllipse(pen, 4.5f, 1.2f, 7, 13.6f);
                            g.DrawLine(pen, 1.5f, 8, 14.5f, 8);
                            g.DrawLine(pen, 2.5f, 4.5f, 13.5f, 4.5f);
                            g.DrawLine(pen, 2.5f, 11.5f, 13.5f, 11.5f);
                        }
                        using (var pen = new Pen(Color.FromArgb(15, 50, 120), 0.9f)) g.DrawPath(pen, globe);
                    }
                    return true;
                case "back":
                case "forwardnav":
                    using (var circle = new GraphicsPath())
                    {
                        circle.AddEllipse(1, 1, 14, 14);
                        using (var pb = new PathGradientBrush(circle) { CenterPoint = new PointF(6, 5), CenterColor = Color.FromArgb(150, 230, 140), SurroundColors = new[] { Color.FromArgb(30, 130, 40) } })
                            g.FillPath(pb, circle);
                        using (var pen = new Pen(Color.FromArgb(20, 90, 25), 0.9f)) g.DrawPath(pen, circle);
                    }
                    {
                        bool backDir = name == "back";
                        var pts = backDir
                            ? new[] { new PointF(3.5f, 8), new PointF(8, 3.8f), new PointF(8, 6.3f), new PointF(12.5f, 6.3f), new PointF(12.5f, 9.7f), new PointF(8, 9.7f), new PointF(8, 12.2f) }
                            : new[] { new PointF(12.5f, 8), new PointF(8, 3.8f), new PointF(8, 6.3f), new PointF(3.5f, 6.3f), new PointF(3.5f, 9.7f), new PointF(8, 9.7f), new PointF(8, 12.2f) };
                        g.FillPolygon(Brushes.White, pts);
                    }
                    return true;
                case "home":
                    using (var roof = Poly(0.8f, 8, 8, 1.2f, 15.2f, 8))
                        Shape(g, roof, Color.FromArgb(240, 110, 90), Color.FromArgb(170, 40, 30), Color.FromArgb(110, 25, 15));
                    using (var wall = RoundRect(3, 7.5f, 10, 7.5f, 0.4f))
                        Shape(g, wall, Color.FromArgb(255, 250, 235), Color.FromArgb(220, 205, 170), Color.FromArgb(120, 100, 60));
                    using (var door = RoundRect(6.8f, 10, 2.6f, 5, 0.3f))
                        Shape(g, door, Color.FromArgb(150, 110, 70), Color.FromArgb(100, 65, 30), Color.FromArgb(70, 45, 20));
                    using (var b = new SolidBrush(Color.FromArgb(120, 180, 240))) g.FillRectangle(b, 10.2f, 9.5f, 2, 2);
                    return true;
                default:
                    return false;
            }
        }
    }
}
