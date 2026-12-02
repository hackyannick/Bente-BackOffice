using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using BenteOffice.Presentation.Model;

namespace BenteOffice.Presentation.Rendering
{
    /// <summary>
    /// Zeichnet einzelne Bilder eines Folienübergangs aus zwei vorab gerenderten Folienbildern.
    /// </summary>
    public sealed class TransitionRenderer : IDisposable
    {
        private readonly Bitmap _from, _to;
        private readonly TransitionKind _kind;
        private Bitmap _dissolve;
        private int[] _order;
        private int _revealed;
        private const int Cell = 12;

        public TransitionRenderer(Bitmap from, Bitmap to, TransitionKind kind)
        {
            _from = from;
            _to = to;
            _kind = kind;
        }

        public static int DurationMs(TransitionSpeed speed)
        {
            switch (speed)
            {
                case TransitionSpeed.Fast: return 450;
                case TransitionSpeed.Slow: return 1300;
                default: return 800;
            }
        }

        /// <summary>Zeichnet den Zustand bei Fortschritt t (0..1) in das Rechteck <paramref name="r"/>.</summary>
        public void Draw(Graphics g, Rectangle r, float t)
        {
            t = Math.Max(0, Math.Min(1, t));
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            int w = r.Width, h = r.Height;
            switch (_kind)
            {
                case TransitionKind.None:
                    g.DrawImage(t < 1 ? _from : _to, r);
                    break;

                case TransitionKind.Fade:
                    g.DrawImage(_from, r);
                    using (var ia = new ImageAttributes())
                    {
                        var cm = new ColorMatrix { Matrix33 = t };
                        ia.SetColorMatrix(cm);
                        g.DrawImage(_to, r, 0, 0, _to.Width, _to.Height, GraphicsUnit.Pixel, ia);
                    }
                    break;

                case TransitionKind.WipeLeft:
                    {
                        g.DrawImage(_from, r);
                        int x = (int)Math.Round(w * (1 - t));
                        DrawPart(g, _to, r, new Rectangle(x, 0, w - x, h));
                    }
                    break;

                case TransitionKind.WipeDown:
                    {
                        g.DrawImage(_from, r);
                        int y = (int)Math.Round(h * t);
                        DrawPart(g, _to, r, new Rectangle(0, 0, w, y));
                    }
                    break;

                case TransitionKind.PushLeft:
                    {
                        int dx = (int)Math.Round(w * Ease(t));
                        g.DrawImage(_from, new Rectangle(r.X - dx, r.Y, w, h));
                        g.DrawImage(_to, new Rectangle(r.X + w - dx, r.Y, w, h));
                    }
                    break;

                case TransitionKind.PushUp:
                    {
                        int dy = (int)Math.Round(h * Ease(t));
                        g.DrawImage(_from, new Rectangle(r.X, r.Y - dy, w, h));
                        g.DrawImage(_to, new Rectangle(r.X, r.Y + h - dy, w, h));
                    }
                    break;

                case TransitionKind.CoverLeft:
                    {
                        g.DrawImage(_from, r);
                        int dx = (int)Math.Round(w * (1 - Ease(t)));
                        g.DrawImage(_to, new Rectangle(r.X + dx, r.Y, w, h));
                    }
                    break;

                case TransitionKind.Circle:
                    {
                        g.DrawImage(_from, r);
                        float rad = (float)(Math.Sqrt(w * w + h * h) / 2 * t);
                        var state = g.Save();
                        using (var path = new GraphicsPath())
                        {
                            path.AddEllipse(r.X + w / 2f - rad, r.Y + h / 2f - rad, rad * 2, rad * 2);
                            g.SetClip(path, CombineMode.Intersect);
                            g.DrawImage(_to, r);
                        }
                        g.Restore(state);
                    }
                    break;

                case TransitionKind.Blinds:
                    {
                        g.DrawImage(_from, r);
                        int bands = 8;
                        float bh = h / (float)bands;
                        for (int i = 0; i < bands; i++)
                        {
                            int y0 = (int)(i * bh);
                            int y1 = (int)(i * bh + bh * t + 0.999f);
                            DrawPart(g, _to, r, new Rectangle(0, y0, w, Math.Max(0, Math.Min(h, y1) - y0)));
                        }
                    }
                    break;

                case TransitionKind.Checkerboard:
                    {
                        g.DrawImage(_from, r);
                        int cols = 10, rows = 8;
                        float cw = w / (float)cols, ch = h / (float)rows;
                        for (int row = 0; row < rows; row++)
                        {
                            for (int col = 0; col < cols; col++)
                            {
                                // versetzte Felder starten eine halbe Zelle später
                                float local = Math.Max(0, Math.Min(1, t * 2 - ((row + col) % 2 == 1 ? 1 : 0)));
                                if (local <= 0) continue;
                                int x0 = (int)(col * cw), y0 = (int)(row * ch);
                                int wpart = (int)Math.Ceiling(cw * local);
                                DrawPart(g, _to, r, new Rectangle(x0, y0, Math.Min(wpart, w - x0), (int)Math.Ceiling(ch)));
                            }
                        }
                    }
                    break;

                case TransitionKind.Dissolve:
                    DrawDissolve(g, r, t);
                    break;

                default:
                    g.DrawImage(_to, r);
                    break;
            }
        }

        private static float Ease(float t)
        {
            return (float)(0.5 - 0.5 * Math.Cos(Math.PI * t));
        }

        /// <summary>Zeichnet einen Ausschnitt (in Zielkoordinaten relativ zu r) des Bildes.</summary>
        private static void DrawPart(Graphics g, Bitmap src, Rectangle r, Rectangle part)
        {
            if (part.Width <= 0 || part.Height <= 0) return;
            float sx = src.Width / (float)r.Width, sy = src.Height / (float)r.Height;
            var srcRect = new RectangleF(part.X * sx, part.Y * sy, part.Width * sx, part.Height * sy);
            g.DrawImage(src, new RectangleF(r.X + part.X, r.Y + part.Y, part.Width, part.Height), srcRect, GraphicsUnit.Pixel);
        }

        private void DrawDissolve(Graphics g, Rectangle r, float t)
        {
            int cols = (r.Width + Cell - 1) / Cell, rows = (r.Height + Cell - 1) / Cell;
            if (_dissolve == null || _dissolve.Width != r.Width || _dissolve.Height != r.Height)
            {
                if (_dissolve != null) _dissolve.Dispose();
                _dissolve = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppPArgb);
                using (var dg = Graphics.FromImage(_dissolve)) dg.DrawImage(_from, 0, 0, r.Width, r.Height);
                _order = new int[cols * rows];
                for (int i = 0; i < _order.Length; i++) _order[i] = i;
                var rnd = new Random(12345);
                for (int i = _order.Length - 1; i > 0; i--)
                {
                    int j = rnd.Next(i + 1);
                    int tmp = _order[i]; _order[i] = _order[j]; _order[j] = tmp;
                }
                _revealed = 0;
            }
            int target = (int)(_order.Length * t);
            if (target > _revealed)
            {
                using (var dg = Graphics.FromImage(_dissolve))
                {
                    dg.InterpolationMode = InterpolationMode.NearestNeighbor;
                    dg.PixelOffsetMode = PixelOffsetMode.Half;
                    var whole = new Rectangle(0, 0, r.Width, r.Height);
                    for (int i = _revealed; i < target; i++)
                    {
                        int cell = _order[i];
                        DrawPart(dg, _to, whole, new Rectangle((cell % cols) * Cell, (cell / cols) * Cell, Cell, Cell));
                    }
                }
                _revealed = target;
            }
            if (t >= 1) g.DrawImage(_to, r);
            else g.DrawImageUnscaled(_dissolve, r.X, r.Y);
        }

        public void Dispose()
        {
            if (_dissolve != null) _dissolve.Dispose();
            _dissolve = null;
        }
    }
}
