using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Threading;
using System.Windows.Forms;

namespace BenteOffice.Common.Controls
{
    /// <summary>
    /// Startbildschirm im Stil von Office 2010 mit animiertem blauem Datenstrom.
    /// Läuft in einem eigenen Thread, damit die Animation flüssig bleibt, während das Hauptfenster lädt.
    /// </summary>
    /// <example>
    /// SplashScreen.Start("Bente Mail", "app_mail");
    /// ... Hauptfenster erzeugen ...
    /// SplashScreen.CloseWhenIdle();   // schließt nach dem ersten Leerlauf, frühestens nach MinimumDuration
    /// Application.Run(form);
    /// </example>
    public static class SplashScreen
    {
        private static SplashForm _form;
        private static Thread _thread;
        private static readonly ManualResetEvent Ready = new ManualResetEvent(false);
        private static readonly Stopwatch Clock = new Stopwatch();
        private static bool _closeRequested;

        /// <summary>Mindestanzeigedauer in Millisekunden.</summary>
        public static int MinimumDuration = 2200;

        public static void Start(string productName, string iconName)
        {
            if (_thread != null) return;
            Clock.Start();
            _thread = new Thread(() =>
            {
                _form = new SplashForm(productName, iconName);
                _form.HandleCreated += (s, e) => Ready.Set();
                Application.Run(_form);
            });
            _thread.IsBackground = true;
            _thread.SetApartmentState(ApartmentState.STA);
            _thread.Name = "Startbildschirm";
            _thread.Start();
            Ready.WaitOne(3000);
        }

        /// <summary>Statuszeile ändern (z. B. "Verbindung wird hergestellt ...").</summary>
        public static void SetStatus(string text)
        {
            var f = _form;
            if (f == null || !f.IsHandleCreated) return;
            try { f.BeginInvoke((Action)(() => f.Status = text)); } catch { }
        }

        /// <summary>Schließt den Startbildschirm sofort (z. B. vor einem Dialog).</summary>
        public static void Close()
        {
            if (_closeRequested) return;
            _closeRequested = true;
            var f = _form;
            if (f == null) return;
            try
            {
                if (f.IsHandleCreated) f.Invoke((Action)(() => f.FadeOutAndClose()));
            }
            catch { }
            if (_thread != null) _thread.Join(1500);
        }

        /// <summary>
        /// Schließt den Startbildschirm, sobald die Anwendung zum ersten Mal im Leerlauf ist
        /// (Hauptfenster aufgebaut), frühestens nach <see cref="MinimumDuration"/>.
        /// </summary>
        public static void CloseWhenIdle()
        {
            if (_thread == null) return;
            EventHandler idle = null;
            idle = (s, e) =>
            {
                Application.Idle -= idle;
                var remaining = MinimumDuration - (int)Clock.ElapsedMilliseconds;
                if (remaining <= 50) { CloseAndActivate(); return; }
                var t = new System.Windows.Forms.Timer { Interval = remaining };
                t.Tick += (s2, e2) => { t.Stop(); t.Dispose(); CloseAndActivate(); };
                t.Start();
            };
            Application.Idle += idle;
        }

        private static void CloseAndActivate()
        {
            Close();
            foreach (Form f in Application.OpenForms)
            {
                if (!f.Visible) continue;
                try { f.Activate(); } catch { }
                break;
            }
        }
    }

    internal class SplashForm : Form
    {
        private struct Particle
        {
            public float X, Speed, Lane, Phase, Length, Size, Alpha;
        }

        private readonly string _product;
        private readonly string _iconName;
        private readonly List<Particle> _particles = new List<Particle>();
        private readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer { Interval = 30 };
        private readonly Random _rnd = new Random();
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private Bitmap _background;
        private string _status = "Wird gestartet";
        private bool _closing;
        private const int W = 520, H = 300;

        public SplashForm(string product, string iconName)
        {
            _product = product;
            _iconName = iconName;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(W, H);
            ShowInTaskbar = false;
            TopMost = true;
            Opacity = 0;
            Text = product;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            for (int i = 0; i < 90; i++) _particles.Add(NewParticle(true));
            _timer.Tick += OnTick;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ClassStyle |= 0x00020000; // CS_DROPSHADOW
                return cp;
            }
        }

        public string Status
        {
            get { return _status; }
            set { _status = value; Invalidate(new Rectangle(0, H - 40, W, 40)); }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _timer.Start();
        }

        public void FadeOutAndClose()
        {
            _closing = true;
        }

        private Particle NewParticle(bool anywhere)
        {
            return new Particle
            {
                X = anywhere ? (float)_rnd.NextDouble() * (W + 300) - 150 : -40 - (float)_rnd.NextDouble() * 200,
                Speed = 6f + (float)_rnd.NextDouble() * 16f,
                Lane = (float)(_rnd.NextDouble() * 2 - 1),
                Phase = (float)(_rnd.NextDouble() * Math.PI * 2),
                Length = 30f + (float)_rnd.NextDouble() * 120f,
                Size = 1.2f + (float)_rnd.NextDouble() * 2.6f,
                Alpha = 0.35f + (float)_rnd.NextDouble() * 0.65f
            };
        }

        /// <summary>Bahn des Datenstroms: eine geschwungene Welle quer durch das Bild.</summary>
        private float StreamY(float x, Particle p)
        {
            double spread = 24 + Math.Sin(x / 90.0 + p.Phase) * 7;
            return (float)(CenterY(x, _clock.Elapsed.TotalSeconds) + p.Lane * spread);
        }

        private static double CenterY(double x, double t)
        {
            return H * 0.64 + Math.Sin(x / 140.0 + t * 0.8) * 20 + Math.Sin(x / 57.0 - t * 1.3) * 5;
        }

        private void OnTick(object sender, EventArgs e)
        {
            if (_closing)
            {
                Opacity = Math.Max(0, Opacity - 0.12);
                if (Opacity <= 0.01) { _timer.Stop(); Close(); return; }
            }
            else if (Opacity < 1) Opacity = Math.Min(1, Opacity + 0.1);

            for (int i = 0; i < _particles.Count; i++)
            {
                var p = _particles[i];
                p.X += p.Speed;
                if (p.X - p.Length > W + 10) p = NewParticle(false);
                _particles[i] = p;
            }
            Invalidate();
        }

        private Bitmap Background()
        {
            if (_background != null) return _background;
            var bmp = new Bitmap(W, H);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var br = new LinearGradientBrush(new Rectangle(0, 0, W, H), Color.FromArgb(10, 42, 110), Color.FromArgb(3, 16, 52), 60f))
                    g.FillRectangle(br, 0, 0, W, H);
                // weiches Licht von rechts oben
                using (var path = new GraphicsPath())
                {
                    path.AddEllipse(W * 0.35f, -H * 0.6f, W * 1.1f, H * 1.4f);
                    using (var pb = new PathGradientBrush(path) { CenterColor = Color.FromArgb(110, 60, 140, 230), SurroundColors = new[] { Color.FromArgb(0, 60, 140, 230) } })
                        g.FillPath(pb, path);
                }
                // feines Raster ("Datenleitungen")
                using (var p = new Pen(Color.FromArgb(14, 150, 200, 255)))
                {
                    for (int x = 0; x < W; x += 16) g.DrawLine(p, x, 0, x, H);
                    for (int y = 0; y < H; y += 16) g.DrawLine(p, 0, y, W, y);
                }
                using (var p = new Pen(Color.FromArgb(90, 120, 170, 240))) g.DrawRectangle(p, 0, 0, W - 1, H - 1);
            }
            _background = bmp;
            return bmp;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.DrawImageUnscaled(Background(), 0, 0);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            double t = _clock.Elapsed.TotalSeconds;

            // leuchtendes Band des Datenstroms
            for (int band = 0; band < 3; band++)
            {
                var pts = new PointF[W / 8 + 2];
                for (int i = 0; i < pts.Length; i++)
                {
                    float x = i * 8;
                    double y = CenterY(x, t) + (band - 1) * 14;
                    pts[i] = new PointF(x, (float)y);
                }
                using (var p = new Pen(Color.FromArgb(band == 1 ? 70 : 30, 80, 170, 255), band == 1 ? 14f : 6f)) g.DrawCurve(p, pts, 0.5f);
            }

            // Teilchen mit Leuchtspur
            foreach (var p in _particles)
            {
                float x2 = p.X, x1 = p.X - p.Length;
                if (x2 < -5 || x1 > W + 5) continue;
                var head = new PointF(x2, StreamY(x2, p));
                var tail = new PointF(x1, StreamY(x1, p));
                var mid = new PointF((x1 + x2) / 2, StreamY((x1 + x2) / 2, p));
                int a = (int)(255 * p.Alpha);
                using (var br = new LinearGradientBrush(new PointF(x1 - 1, 0), new PointF(x2 + 1, 0), Color.FromArgb(0, 40, 140, 255), Color.FromArgb(a, 150, 220, 255)))
                using (var pen = new Pen(br, p.Size) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawCurve(pen, new[] { tail, mid, head });
                float glow = p.Size * 2.4f;
                using (var gb = new SolidBrush(Color.FromArgb(a / 6, 120, 200, 255))) g.FillEllipse(gb, head.X - glow, head.Y - glow, glow * 2, glow * 2);
                using (var hb = new SolidBrush(Color.FromArgb(a, 235, 248, 255))) g.FillEllipse(hb, head.X - p.Size, head.Y - p.Size, p.Size * 2, p.Size * 2);
            }

            // Binärziffern, die mitschwimmen
            using (var f = new Font("Consolas", 8f))
            {
                for (int i = 0; i < 14; i++)
                {
                    float x = (float)((i * 97 + t * (40 + i * 7)) % (W + 60)) - 30;
                    float y = (float)(CenterY(x, t) + ((i % 5) - 2) * 11);
                    using (var b = new SolidBrush(Color.FromArgb(70, 160, 210, 255)))
                        g.DrawString(((i * 7 + (int)(t * 3)) % 3 == 0) ? "1" : "0", f, b, x, y - 6);
                }
            }

            // Logo und Produktname
            g.DrawImage(Icons.IconFactory.Get(_iconName, 48), 36, 50, 48, 48);
            using (var small = new Font("Segoe UI", 10f))
            using (var big = new Font("Segoe UI Light", 30f))
            using (var white = new SolidBrush(Color.White))
            using (var soft = new SolidBrush(Color.FromArgb(185, 210, 245)))
            {
                g.DrawString("Bente Office", small, soft, 96, 46);
                g.DrawString(_product, big, white, 92, 60);
                g.DrawString("Office-Paket im Stil von 2003", small, soft, 98, 112);

                int dots = (int)(t * 3) % 4;
                g.DrawString(_status + new string('.', dots), small, white, 36, H - 38);
                var copy = "© " + DateTime.Now.Year + " Bente";
                var size = g.MeasureString(copy, small);
                g.DrawString(copy, small, soft, W - size.Width - 16, H - 38);

                // Schließen-Kreuz wie bei Office 2010 (bricht den Start ab)
                using (var p = new Pen(Color.FromArgb(_closeHover ? 255 : 160, 255, 255, 255), 1.5f))
                {
                    g.DrawLine(p, W - 22, 12, W - 12, 22);
                    g.DrawLine(p, W - 12, 12, W - 22, 22);
                }
            }
        }

        private bool _closeHover;
        private static readonly Rectangle CloseRect = new Rectangle(W - 28, 6, 22, 22);

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool h = CloseRect.Contains(e.Location);
            if (h != _closeHover) { _closeHover = h; Cursor = h ? Cursors.Hand : Cursors.Default; }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (CloseRect.Contains(e.Location)) Environment.Exit(0);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Dispose();
                if (_background != null) _background.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
