using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using BenteOffice.Common.Theming;

namespace BenteOffice.Common.Controls
{
    /// <summary>Überschrift eines Bereichs im Stil von Office 2003 (z. B. "Posteingang").</summary>
    public class PaneHeader : Control, IThemeable
    {
        private string _subText;
        private Image _icon;

        public PaneHeader()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            Dock = DockStyle.Top;
            Height = 28;
            Font = new Font("Arial", 13f, FontStyle.Bold, GraphicsUnit.Pixel);
            HeaderFontSize = 16f;
        }

        [DefaultValue(16f)]
        public float HeaderFontSize
        {
            get { return Font.Size; }
            set { Font = new Font("Arial", value, FontStyle.Bold, GraphicsUnit.Pixel); Invalidate(); }
        }

        /// <summary>Zusatztext rechts (z. B. Datum oder Anzahl).</summary>
        public string SubText { get { return _subText; } set { _subText = value; Invalidate(); } }

        public Image Icon { get { return _icon; } set { _icon = value; Invalidate(); } }

        public void ApplyTheme(OfficeTheme theme) { Invalidate(); }

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var t = ThemeManager.Current;
            var r = ClientRectangle;
            if (r.Width <= 0 || r.Height <= 0) return;
            using (var br = new LinearGradientBrush(r, t.HeaderBegin, t.HeaderEnd, 90f))
                e.Graphics.FillRectangle(br, r);
            int x = 6;
            if (_icon != null)
            {
                e.Graphics.DrawImage(_icon, x, (Height - _icon.Height) / 2, _icon.Width, _icon.Height);
                x += _icon.Width + 4;
            }
            var textRect = new Rectangle(x, 0, Width - x - 4, Height);
            TextRenderer.DrawText(e.Graphics, Text, Font, textRect, t.HeaderText, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if (!string.IsNullOrEmpty(_subText))
            {
                using (var f = new Font("Arial", Math.Max(11f, Font.Size - 4), FontStyle.Bold, GraphicsUnit.Pixel))
                    TextRenderer.DrawText(e.Graphics, _subText, f, textRect, t.HeaderText, TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.NoPrefix);
            }
        }
    }

    /// <summary>Panel mit Farbverlauf des aktuellen Schemas.</summary>
    public class GradientPanel : Panel, IThemeable
    {
        public enum GradientStyle { Toolbar, Panel, Header }

        public GradientPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            Style = GradientStyle.Panel;
        }

        [DefaultValue(GradientStyle.Panel)]
        public GradientStyle Style { get; set; }

        public bool DrawBorder { get; set; }

        public void ApplyTheme(OfficeTheme theme)
        {
            BackColor = theme.PanelBack;
            ForeColor = Style == GradientStyle.Header ? theme.HeaderText : (theme.IsDark ? Color.White : Color.Black);
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var t = ThemeManager.Current;
            var r = ClientRectangle;
            if (r.Width <= 0 || r.Height <= 0) return;
            Color a, b;
            switch (Style)
            {
                case GradientStyle.Toolbar: a = t.ToolBegin; b = t.ToolEnd; break;
                case GradientStyle.Header: a = t.HeaderBegin; b = t.HeaderEnd; break;
                default: a = t.ToolBegin; b = t.PanelBack; break;
            }
            using (var br = new LinearGradientBrush(r, a, b, 90f))
                e.Graphics.FillRectangle(br, r);
            if (DrawBorder)
                using (var p = new Pen(t.Border))
                    e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }
    }

    /// <summary>SplitContainer, dessen Teiler die Schemafarbe annimmt.</summary>
    public class ThemedSplitContainer : SplitContainer, IThemeable
    {
        public ThemedSplitContainer()
        {
            SplitterWidth = 5;
        }

        public void ApplyTheme(OfficeTheme theme)
        {
            BackColor = theme.PanelBack;
            Panel1.BackColor = SystemColors.Window;
            Panel2.BackColor = SystemColors.Window;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var t = ThemeManager.Current;
            var r = SplitterRectangle;
            if (r.Width <= 0 || r.Height <= 0) return;
            using (var br = new LinearGradientBrush(r, t.ToolBegin, t.PanelBack, Orientation == Orientation.Vertical ? 0f : 90f))
                e.Graphics.FillRectangle(br, r);
            // Griffpunkte
            using (var dark = new SolidBrush(t.GripDark))
            using (var light = new SolidBrush(t.GripLight))
            {
                for (int i = -2; i <= 2; i++)
                {
                    int cx = Orientation == Orientation.Vertical ? r.X + r.Width / 2 - 1 : r.X + r.Width / 2 + i * 4;
                    int cy = Orientation == Orientation.Vertical ? r.Y + r.Height / 2 + i * 4 : r.Y + r.Height / 2 - 1;
                    e.Graphics.FillRectangle(light, cx + 1, cy + 1, 2, 2);
                    e.Graphics.FillRectangle(dark, cx, cy, 2, 2);
                }
            }
        }
    }

    /// <summary>Rahmen-Panel: zeichnet einen 1-Pixel-Rahmen in Schemafarbe um den Inhalt.</summary>
    public class BorderPanel : Panel, IThemeable
    {
        public BorderPanel()
        {
            Padding = new Padding(1);
            SetStyle(ControlStyles.ResizeRedraw, true);
        }

        public void ApplyTheme(OfficeTheme theme) { Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var p = new Pen(ThemeManager.Current.Border))
                e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }
    }
}
