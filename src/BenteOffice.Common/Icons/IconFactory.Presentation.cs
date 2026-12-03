using System.Drawing;
using System.Drawing.Drawing2D;

namespace BenteOffice.Common.Icons
{
    /// <summary>Symbole für Bente Präsentation (Folien, Formen, Bildschirmpräsentation).</summary>
    public static partial class IconFactory
    {
        private static readonly Color OrangeLt = Color.FromArgb(255, 175, 80);
        private static readonly Color OrangeDk = Color.FromArgb(210, 80, 10);
        private static readonly Color OrangeEdge = Color.FromArgb(130, 45, 0);

        /// <summary>Folie im Querformat mit farbiger Titelleiste und Textzeilen.</summary>
        private static void SlideCard(Graphics g, float x, float y, float w, float h, bool lines = true)
        {
            using (var r = RoundRect(x, y, w, h, 0.7f))
                Shape(g, r, Color.White, Color.FromArgb(222, 230, 245), Color.FromArgb(90, 100, 125), 45f);
            using (var b = new LinearGradientBrush(new RectangleF(x, y, w, 3), OrangeLt, OrangeDk, 90f))
                g.FillRectangle(b, x + 1.2f, y + 1.2f, w - 2.4f, h > 7 ? 2.2f : 1.6f);
            if (!lines || h < 7) return;
            using (var p = new Pen(Color.FromArgb(130, 150, 195), 0.8f))
                for (float ly = y + 5f; ly < y + h - 1.2f; ly += 2f)
                    g.DrawLine(p, x + 2.2f, ly, x + w - 2.2f - (ly > y + h - 3.5f ? 3 : 0), ly);
        }

        private static void PlusBadge(Graphics g, float cx, float cy)
        {
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(cx - 3.6f, cy - 3.6f, 7.2f, 7.2f);
                Shape(g, path, Color.FromArgb(120, 215, 110), Color.FromArgb(30, 130, 40), Color.FromArgb(20, 90, 25));
            }
            using (var p = new Pen(Color.White, 1.4f)) { g.DrawLine(p, cx - 2, cy, cx + 2, cy); g.DrawLine(p, cx, cy - 2, cx, cy + 2); }
        }

        private static void StackShapes(Graphics g, bool front)
        {
            // hinteres und vorderes Rechteck; das markierte (vordere bzw. hintere) ist orange
            Color aL = front ? Color.FromArgb(200, 210, 230) : OrangeLt, aD = front ? Color.FromArgb(120, 135, 170) : OrangeDk;
            Color bL = front ? OrangeLt : Color.FromArgb(200, 210, 230), bD = front ? OrangeDk : Color.FromArgb(120, 135, 170);
            if (front)
            {
                using (var r = RoundRect(1.5f, 1.5f, 9, 8, 0.5f)) Shape(g, r, aL, aD, Edge);
                using (var r = RoundRect(5.5f, 6.5f, 9, 8, 0.5f)) Shape(g, r, bL, bD, OrangeEdge);
            }
            else
            {
                using (var r = RoundRect(5.5f, 6.5f, 9, 8, 0.5f)) Shape(g, r, bL, bD, Edge);
                using (var r = RoundRect(1.5f, 1.5f, 9, 8, 0.5f)) Shape(g, r, aL, aD, OrangeEdge);
            }
        }

        private static bool DrawPresentation(Graphics g, string name)
        {
            switch (name)
            {
                case "app_present":
                    SlideCard(g, 4.5f, 1, 11, 9.5f);
                    using (var sq = new GraphicsPath())
                    {
                        sq.AddRectangle(new RectangleF(0.5f, 5.5f, 9.5f, 9.5f));
                        Shape(g, sq, OrangeLt, OrangeDk, OrangeEdge);
                    }
                    using (var b = new SolidBrush(Color.White))
                    {
                        g.FillRectangle(b, 2f, 10.5f, 1.8f, 3);
                        g.FillRectangle(b, 4.4f, 9f, 1.8f, 4.5f);
                        g.FillRectangle(b, 6.8f, 7.2f, 1.8f, 6.3f);
                        g.FillRectangle(b, 1.6f, 13.4f, 7.4f, 0.8f);
                    }
                    return true;

                case "slide":
                    SlideCard(g, 1, 2.5f, 14, 11);
                    return true;

                case "newslide":
                    SlideCard(g, 1, 1.5f, 13, 10.5f);
                    PlusBadge(g, 12, 12);
                    return true;

                case "duplicateslide":
                case "duplicate":
                    SlideCard(g, 0.5f, 1, 11, 8.5f);
                    SlideCard(g, 4.5f, 6, 11, 8.5f);
                    return true;

                case "deleteslide":
                    SlideCard(g, 0.5f, 1.5f, 13, 10.5f);
                    using (var p = new GraphicsPath()) { p.AddLine(9, 9, 15, 15); Stroke3D(g, p, 1.8f, Color.FromArgb(240, 80, 70), Color.FromArgb(140, 10, 10)); }
                    using (var p = new GraphicsPath()) { p.AddLine(15, 9, 9, 15); Stroke3D(g, p, 1.8f, Color.FromArgb(240, 80, 70), Color.FromArgb(140, 10, 10)); }
                    return true;

                case "slideshow":
                    // Projektionsleinwand auf Stativ
                    using (var p = new GraphicsPath()) { p.AddLine(8, 11, 8, 15); Stroke3D(g, p, 0.9f, Color.FromArgb(200, 200, 210), Color.FromArgb(60, 60, 70)); }
                    using (var p = new GraphicsPath()) { p.AddLine(8, 12, 4, 15.2f); Stroke3D(g, p, 0.8f, Color.FromArgb(200, 200, 210), Color.FromArgb(60, 60, 70)); }
                    using (var p = new GraphicsPath()) { p.AddLine(8, 12, 12, 15.2f); Stroke3D(g, p, 0.8f, Color.FromArgb(200, 200, 210), Color.FromArgb(60, 60, 70)); }
                    using (var bar = RoundRect(0.8f, 1, 14.4f, 1.8f, 0.6f)) Shape(g, bar, Color.FromArgb(200, 205, 215), Color.FromArgb(110, 115, 130), Edge);
                    using (var scr = new GraphicsPath())
                    {
                        scr.AddRectangle(new RectangleF(1.8f, 2.6f, 12.4f, 8.6f));
                        Shape(g, scr, Color.White, Color.FromArgb(215, 225, 245), Color.FromArgb(90, 100, 125));
                    }
                    using (var tri = Poly(6, 4.3f, 11, 6.9f, 6, 9.5f)) Shape(g, tri, OrangeLt, OrangeDk, OrangeEdge);
                    return true;

                case "play":
                    using (var tri = Poly(3.5f, 2, 13.5f, 8, 3.5f, 14)) Shape(g, tri, Color.FromArgb(120, 215, 110), Color.FromArgb(30, 130, 40), Color.FromArgb(20, 90, 25));
                    return true;

                case "next":
                    StraightArrow3D(g, 1.5f, 8, 14.5f, BlueLt, BlueDk);
                    return true;

                case "previous":
                    StraightArrow3D(g, 14.5f, 8, 1.5f, BlueLt, BlueDk);
                    return true;

                case "slidesorter":
                    SlideCard(g, 0.5f, 1.5f, 7, 5.5f, false);
                    SlideCard(g, 8.5f, 1.5f, 7, 5.5f, false);
                    SlideCard(g, 0.5f, 9, 7, 5.5f, false);
                    SlideCard(g, 8.5f, 9, 7, 5.5f, false);
                    return true;

                case "normalview":
                    using (var frame = new GraphicsPath())
                    {
                        frame.AddRectangle(new RectangleF(0.5f, 1.5f, 15, 13));
                        Shape(g, frame, Color.FromArgb(235, 240, 250), Color.FromArgb(185, 200, 230), Color.FromArgb(70, 85, 120));
                    }
                    using (var p = new Pen(Color.FromArgb(70, 85, 120), 0.8f)) g.DrawLine(p, 4.5f, 1.5f, 4.5f, 14.5f);
                    for (int i = 0; i < 3; i++)
                        using (var b = new SolidBrush(Color.FromArgb(150, 170, 210))) g.FillRectangle(b, 1.5f, 3 + i * 3.6f, 2, 2.4f);
                    SlideCard(g, 6, 3, 8.5f, 7, false);
                    using (var p = new Pen(Color.FromArgb(130, 150, 195), 0.8f)) { g.DrawLine(p, 6, 12, 14.5f, 12); g.DrawLine(p, 6, 13.5f, 12, 13.5f); }
                    return true;

                case "notes":
                    OfficePage(g, 3, 1, 10, 14);
                    SlideCard(g, 4.3f, 2.5f, 7.4f, 5.5f, false);
                    using (var p = new Pen(Color.FromArgb(120, 150, 205), 0.8f))
                        for (float y = 9.5f; y < 14; y += 1.8f) g.DrawLine(p, 4.5f, y, 11.5f, y);
                    return true;

                case "textbox":
                    using (var box = new GraphicsPath())
                    {
                        box.AddRectangle(new RectangleF(1, 2, 14, 12));
                        Shape(g, box, Color.White, Color.FromArgb(225, 232, 245), Color.FromArgb(90, 100, 125));
                    }
                    SansText(g, "A", Color.FromArgb(20, 50, 140), 9, 5, 7.5f);
                    using (var p = new Pen(Color.FromArgb(120, 150, 205), 0.8f)) { g.DrawLine(p, 9, 5, 13.5f, 5); g.DrawLine(p, 9, 8, 13.5f, 8); g.DrawLine(p, 3, 11.5f, 13.5f, 11.5f); }
                    return true;

                case "pointer":
                    using (var arrow = Poly(4, 1, 4, 13.5f, 6.9f, 10.8f, 9.2f, 15, 11, 14, 8.8f, 9.9f, 12.6f, 9.9f))
                        Shape(g, arrow, Color.White, Color.FromArgb(210, 215, 225), Color.FromArgb(20, 20, 30));
                    return true;

                case "shape_rect":
                    using (var r = new GraphicsPath()) { r.AddRectangle(new RectangleF(1.5f, 3.5f, 13, 9)); Shape(g, r, Color.FromArgb(175, 205, 250), Color.FromArgb(60, 110, 200), Color.FromArgb(25, 50, 110)); }
                    return true;

                case "shape_roundrect":
                    using (var r = RoundRect(1.5f, 3.5f, 13, 9, 2.6f)) Shape(g, r, Color.FromArgb(175, 205, 250), Color.FromArgb(60, 110, 200), Color.FromArgb(25, 50, 110));
                    return true;

                case "shape_ellipse":
                    using (var e = new GraphicsPath()) { e.AddEllipse(1.5f, 3, 13, 10); Shape(g, e, Color.FromArgb(175, 205, 250), Color.FromArgb(60, 110, 200), Color.FromArgb(25, 50, 110)); }
                    return true;

                case "shape_triangle":
                    using (var t = Poly(8, 2, 15, 14, 1, 14)) Shape(g, t, Color.FromArgb(175, 205, 250), Color.FromArgb(60, 110, 200), Color.FromArgb(25, 50, 110));
                    return true;

                case "shape_blockarrow":
                    using (var a = Poly(1, 5.5f, 8.5f, 5.5f, 8.5f, 2, 15, 8, 8.5f, 14, 8.5f, 10.5f, 1, 10.5f)) Shape(g, a, Color.FromArgb(175, 205, 250), Color.FromArgb(60, 110, 200), Color.FromArgb(25, 50, 110));
                    return true;

                case "shape_line":
                    using (var p = new GraphicsPath()) { p.AddLine(2, 14, 14, 2); Stroke3D(g, p, 1.3f, Color.FromArgb(70, 90, 140), Color.FromArgb(20, 25, 40)); }
                    return true;

                case "shape_arrow":
                    using (var p = new GraphicsPath()) { p.AddLine(2, 14, 11.5f, 4.5f); Stroke3D(g, p, 1.3f, Color.FromArgb(70, 90, 140), Color.FromArgb(20, 25, 40)); }
                    using (var head = Poly(14.5f, 1.5f, 13, 8, 8, 3)) Shape(g, head, Color.FromArgb(70, 90, 140), Color.FromArgb(20, 25, 40), Color.FromArgb(20, 25, 40));
                    return true;

                case "autoshapes":
                    using (var e = new GraphicsPath()) { e.AddEllipse(6, 1, 9, 9); Shape(g, e, Color.FromArgb(255, 230, 130), Color.FromArgb(230, 160, 20), Color.FromArgb(140, 90, 10)); }
                    using (var r = new GraphicsPath()) { r.AddRectangle(new RectangleF(1, 5.5f, 8, 6)); Shape(g, r, Color.FromArgb(175, 205, 250), Color.FromArgb(60, 110, 200), Color.FromArgb(25, 50, 110)); }
                    using (var t = Poly(9.5f, 9, 14, 15, 5, 15)) Shape(g, t, Color.FromArgb(150, 225, 140), Color.FromArgb(40, 140, 50), Color.FromArgb(20, 90, 25));
                    return true;

                case "linecolor":
                    using (var p = new GraphicsPath()) { p.AddLine(4, 11, 13, 2); Stroke3D(g, p, 1.6f, Color.FromArgb(255, 215, 90), Color.FromArgb(120, 80, 10)); }
                    using (var tip = Poly(2.6f, 12.4f, 3.2f, 9.6f, 5.4f, 11.8f)) Shape(g, tip, Color.FromArgb(80, 80, 90), Color.FromArgb(30, 30, 35), Color.FromArgb(20, 20, 25));
                    return true;

                case "linewidth":
                    using (var b = new SolidBrush(Color.FromArgb(30, 30, 40)))
                    {
                        g.FillRectangle(b, 1.5f, 2.5f, 13, 0.8f);
                        g.FillRectangle(b, 1.5f, 5.5f, 13, 1.4f);
                        g.FillRectangle(b, 1.5f, 9, 13, 2.2f);
                        g.FillRectangle(b, 1.5f, 12.5f, 13, 3);
                    }
                    return true;

                case "design":
                    using (var brush = Poly(1, 15, 2.2f, 10.8f, 9.4f, 3.6f, 12.4f, 6.6f, 5.2f, 13.8f))
                        Shape(g, brush, Color.FromArgb(255, 215, 90), Color.FromArgb(220, 150, 20), Color.FromArgb(120, 80, 10));
                    using (var tip = Poly(9.4f, 3.6f, 12.4f, 6.6f, 15, 4, 12, 1)) Shape(g, tip, Color.FromArgb(240, 120, 200), Color.FromArgb(170, 30, 120), Color.FromArgb(110, 10, 70));
                    using (var b = new SolidBrush(Color.FromArgb(60, 140, 230))) g.FillEllipse(b, 1, 1, 4.5f, 4.5f);
                    using (var b = new SolidBrush(OrangeDk)) g.FillEllipse(b, 10.5f, 10.5f, 4.5f, 4.5f);
                    return true;

                case "layout":
                    using (var r = new GraphicsPath()) { r.AddRectangle(new RectangleF(1, 2.5f, 14, 11)); Shape(g, r, Color.White, Color.FromArgb(222, 230, 245), Color.FromArgb(90, 100, 125)); }
                    using (var p = new Pen(Color.FromArgb(120, 130, 150), 0.7f) { DashStyle = DashStyle.Dash })
                    {
                        g.DrawRectangle(p, 2.5f, 4, 11, 2.5f);
                        g.DrawRectangle(p, 2.5f, 7.5f, 5, 4.5f);
                        g.DrawRectangle(p, 8.5f, 7.5f, 5, 4.5f);
                    }
                    return true;

                case "transition":
                    SlideCard(g, 0.5f, 1, 10, 8, false);
                    using (var b = new SolidBrush(Color.FromArgb(140, 255, 160, 60))) g.FillRectangle(b, 5.5f, 6, 10, 8);
                    using (var r = new GraphicsPath()) { r.AddRectangle(new RectangleF(5.5f, 6, 10, 8)); using (var p = new Pen(OrangeEdge, 0.9f)) g.DrawPath(p, r); }
                    Sparkle(g, 12.5f, 3.5f, 3.2f);
                    return true;

                case "background":
                    using (var r = new GraphicsPath())
                    {
                        r.AddRectangle(new RectangleF(1, 2.5f, 14, 11));
                        Shape(g, r, Color.FromArgb(150, 200, 255), Color.FromArgb(20, 70, 170), Color.FromArgb(15, 40, 100));
                    }
                    using (var p = new Pen(Color.FromArgb(160, 255, 255, 255), 1f)) g.DrawBezier(p, 1, 11, 5, 8, 9, 13, 15, 9.5f);
                    return true;

                case "bringfront":
                    StackShapes(g, true);
                    return true;
                case "sendback":
                    StackShapes(g, false);
                    return true;
                case "bringforward":
                    StackShapes(g, true);
                    StraightArrow3D(g, 14.5f, 3.5f, 11, BlueLt, BlueDk);
                    return true;
                case "sendbackward":
                    StackShapes(g, false);
                    StraightArrow3D(g, 11.5f, 3.5f, 15, BlueLt, BlueDk);
                    return true;

                case "fontgrow":
                case "fontshrink":
                    SansText(g, "A", Color.FromArgb(20, 30, 60), name == "fontgrow" ? 12 : 8.5f, 6, name == "fontgrow" ? 8.5f : 10);
                    using (var tri = name == "fontgrow" ? Poly(11, 6, 15.5f, 6, 13.25f, 2) : Poly(11, 2.5f, 15.5f, 2.5f, 13.25f, 6.5f))
                        Shape(g, tri, BlueLt, BlueDk, BlueDk);
                    return true;

                case "slidenumber":
                    SlideCard(g, 0.5f, 2, 15, 12, false);
                    SansText(g, "#", Color.FromArgb(20, 50, 140), 8, 11.5f, 10.5f);
                    return true;

                case "exportimages":
                    SlideCard(g, 0.5f, 1, 11, 8.5f, false);
                    using (var pic = new GraphicsPath())
                    {
                        pic.AddRectangle(new RectangleF(5, 6, 10.5f, 8.5f));
                        Shape(g, pic, Color.FromArgb(190, 230, 255), Color.FromArgb(90, 160, 230), Color.FromArgb(40, 70, 120));
                    }
                    using (var hill = Poly(5.5f, 14, 9, 9.5f, 12, 12.5f, 13.5f, 11, 15, 14)) Shape(g, hill, Color.FromArgb(130, 210, 110), Color.FromArgb(40, 130, 40), Color.FromArgb(30, 90, 30));
                    using (var b = new SolidBrush(Color.FromArgb(255, 210, 60))) g.FillEllipse(b, 12, 7, 2.2f, 2.2f);
                    return true;

                case "shapeformat":
                    using (var r = new GraphicsPath()) { r.AddRectangle(new RectangleF(1, 4, 10, 9)); Shape(g, r, Color.FromArgb(175, 205, 250), Color.FromArgb(60, 110, 200), Color.FromArgb(25, 50, 110)); }
                    using (var bucket = Poly(8, 6, 11.5f, 2.5f, 15.5f, 6.5f, 12, 10)) Shape(g, bucket, Color.White, Color.FromArgb(200, 205, 215), Color.FromArgb(60, 60, 70));
                    using (var b = new SolidBrush(OrangeDk)) g.FillEllipse(b, 13.2f, 9.5f, 2.4f, 3.4f);
                    return true;
            }
            return false;
        }
    }
}
