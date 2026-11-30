using System.Drawing;
using System.Windows.Forms;

namespace BenteOffice.Common.Theming
{
    /// <summary>Farbtabelle für ToolStrips auf Basis eines <see cref="OfficeTheme"/>.</summary>
    public class OfficeColorTable : ProfessionalColorTable
    {
        private readonly OfficeTheme _t;

        public OfficeColorTable(OfficeTheme theme)
        {
            _t = theme;
            UseSystemColors = false;
        }

        public OfficeTheme Theme { get { return _t; } }

        public override Color ButtonSelectedHighlight { get { return _t.HoverBegin; } }
        public override Color ButtonSelectedHighlightBorder { get { return _t.HoverBorder; } }
        public override Color ButtonPressedHighlight { get { return _t.PressedBegin; } }
        public override Color ButtonPressedHighlightBorder { get { return _t.HoverBorder; } }
        public override Color ButtonCheckedHighlight { get { return _t.CheckedBegin; } }
        public override Color ButtonCheckedHighlightBorder { get { return _t.HoverBorder; } }
        public override Color ButtonPressedBorder { get { return _t.HoverBorder; } }
        public override Color ButtonSelectedBorder { get { return _t.HoverBorder; } }

        public override Color ButtonCheckedGradientBegin { get { return _t.CheckedBegin; } }
        public override Color ButtonCheckedGradientMiddle { get { return Blend(_t.CheckedBegin, _t.CheckedEnd); } }
        public override Color ButtonCheckedGradientEnd { get { return _t.CheckedEnd; } }
        public override Color ButtonSelectedGradientBegin { get { return _t.HoverBegin; } }
        public override Color ButtonSelectedGradientMiddle { get { return Blend(_t.HoverBegin, _t.HoverEnd); } }
        public override Color ButtonSelectedGradientEnd { get { return _t.HoverEnd; } }
        public override Color ButtonPressedGradientBegin { get { return _t.PressedBegin; } }
        public override Color ButtonPressedGradientMiddle { get { return Blend(_t.PressedBegin, _t.PressedEnd); } }
        public override Color ButtonPressedGradientEnd { get { return _t.PressedEnd; } }

        public override Color CheckBackground { get { return _t.CheckedEnd; } }
        public override Color CheckSelectedBackground { get { return _t.PressedBegin; } }
        public override Color CheckPressedBackground { get { return _t.PressedBegin; } }

        public override Color GripDark { get { return _t.GripDark; } }
        public override Color GripLight { get { return _t.GripLight; } }

        public override Color ImageMarginGradientBegin { get { return _t.ToolBegin; } }
        public override Color ImageMarginGradientMiddle { get { return _t.ToolMiddle; } }
        public override Color ImageMarginGradientEnd { get { return _t.ToolEnd; } }
        public override Color ImageMarginRevealedGradientBegin { get { return _t.ToolBegin; } }
        public override Color ImageMarginRevealedGradientMiddle { get { return _t.ToolMiddle; } }
        public override Color ImageMarginRevealedGradientEnd { get { return _t.ToolEnd; } }

        public override Color MenuStripGradientBegin { get { return _t.MenuBarBegin; } }
        public override Color MenuStripGradientEnd { get { return _t.MenuBarEnd; } }
        public override Color MenuItemSelected { get { return _t.MenuHover; } }
        public override Color MenuItemBorder { get { return _t.HoverBorder; } }
        public override Color MenuBorder { get { return _t.MenuBorder; } }
        public override Color MenuItemSelectedGradientBegin { get { return _t.HoverBegin; } }
        public override Color MenuItemSelectedGradientEnd { get { return _t.HoverEnd; } }
        public override Color MenuItemPressedGradientBegin { get { return _t.ToolBegin; } }
        public override Color MenuItemPressedGradientMiddle { get { return _t.ToolMiddle; } }
        public override Color MenuItemPressedGradientEnd { get { return _t.ToolEnd; } }

        public override Color RaftingContainerGradientBegin { get { return _t.MenuBarBegin; } }
        public override Color RaftingContainerGradientEnd { get { return _t.MenuBarEnd; } }

        public override Color SeparatorDark { get { return _t.SeparatorDark; } }
        public override Color SeparatorLight { get { return _t.SeparatorLight; } }

        public override Color StatusStripGradientBegin { get { return _t.MenuBarBegin; } }
        public override Color StatusStripGradientEnd { get { return _t.MenuBarEnd; } }

        public override Color ToolStripBorder { get { return _t.ToolBorder; } }
        public override Color ToolStripDropDownBackground { get { return _t.DropDownBack; } }
        public override Color ToolStripGradientBegin { get { return _t.ToolBegin; } }
        public override Color ToolStripGradientMiddle { get { return _t.ToolMiddle; } }
        public override Color ToolStripGradientEnd { get { return _t.ToolEnd; } }
        public override Color ToolStripContentPanelGradientBegin { get { return _t.MenuBarBegin; } }
        public override Color ToolStripContentPanelGradientEnd { get { return _t.MenuBarEnd; } }
        public override Color ToolStripPanelGradientBegin { get { return _t.MenuBarBegin; } }
        public override Color ToolStripPanelGradientEnd { get { return _t.MenuBarEnd; } }

        public override Color OverflowButtonGradientBegin { get { return _t.ToolMiddle; } }
        public override Color OverflowButtonGradientMiddle { get { return _t.ToolEnd; } }
        public override Color OverflowButtonGradientEnd { get { return _t.GripDark; } }

        internal static Color Blend(Color a, Color b)
        {
            return Color.FromArgb((a.R + b.R) / 2, (a.G + b.G) / 2, (a.B + b.B) / 2);
        }
    }

    /// <summary>Renderer im Office-2003-Stil mit Unterstützung für dunkle Farbschemata.</summary>
    public class OfficeRenderer : ToolStripProfessionalRenderer
    {
        private readonly OfficeTheme _theme;

        public OfficeRenderer(OfficeTheme theme) : base(new OfficeColorTable(theme))
        {
            _theme = theme;
            RoundedEdges = true;
        }

        public OfficeTheme Theme { get { return _theme; } }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            if (e.Item.Enabled)
            {
                bool highlighted = e.Item.Selected || e.Item.Pressed;
                var btn = e.Item as ToolStripButton;
                if (btn != null && btn.Checked) highlighted = true;

                if (highlighted && !(e.Item.IsOnDropDown == false && e.Item is ToolStripMenuItem && e.Item.Pressed))
                    e.TextColor = Color.Black;
                else if (e.Item.IsOnDropDown)
                    e.TextColor = _theme.IsDark ? Color.White : Color.Black;
                else if (e.ToolStrip is StatusStrip)
                    e.TextColor = _theme.ToolText;
                else
                    e.TextColor = _theme.ToolText;
            }
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            if (e.Item != null && e.Item.Enabled)
                e.ArrowColor = (_theme.IsDark && !e.Item.Selected) ? Color.White : Color.Black;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            if (e.ToolStrip is StatusStrip)
            {
                var r = e.AffectedBounds;
                if (r.Width <= 0 || r.Height <= 0) return;
                using (var br = new System.Drawing.Drawing2D.LinearGradientBrush(r, _theme.ToolBegin, _theme.ToolEnd, 90f))
                    e.Graphics.FillRectangle(br, r);
                return;
            }
            base.OnRenderToolStripBackground(e);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            if (e.ToolStrip is StatusStrip)
            {
                using (var p = new Pen(_theme.ToolBorder))
                    e.Graphics.DrawLine(p, 0, 0, e.ToolStrip.Width, 0);
                return;
            }
            base.OnRenderToolStripBorder(e);
        }
    }
}
