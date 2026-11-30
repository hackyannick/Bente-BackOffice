using System;
using System.Drawing;

namespace BenteOffice.Calc.Model
{
    public enum HAlign { General, Left, Center, Right }
    public enum VAlign { Bottom, Center, Top }

    [Flags]
    public enum Borders { None = 0, Left = 1, Top = 2, Right = 4, Bottom = 8, All = 15 }

    /// <summary>Unveränderliches Zellformat. Änderungen erzeugen eine Kopie (With...).</summary>
    public sealed class CellStyle : IEquatable<CellStyle>
    {
        public static readonly CellStyle Default = new CellStyle();
        public const string DefaultFont = "Arial";
        public const float DefaultSize = 10f;

        public string FontName { get; private set; }
        public float FontSize { get; private set; }
        public bool Bold { get; private set; }
        public bool Italic { get; private set; }
        public bool Underline { get; private set; }
        public Color ForeColor { get; private set; }   // Empty = automatisch (schwarz)
        public Color BackColor { get; private set; }   // Empty = keine Füllung
        public HAlign HAlign { get; private set; }
        public VAlign VAlign { get; private set; }
        public bool Wrap { get; private set; }
        /// <summary>Zahlenformat in Excel-Schreibweise ("General", "0.00", "#,##0 €", "0%", "dd.mm.yyyy").</summary>
        public string NumberFormat { get; private set; }
        public Borders Borders { get; private set; }

        public CellStyle()
        {
            FontName = DefaultFont;
            FontSize = DefaultSize;
            NumberFormat = "General";
            ForeColor = Color.Empty;
            BackColor = Color.Empty;
        }

        private CellStyle Copy() { return (CellStyle)MemberwiseClone(); }

        public CellStyle WithFont(string name) { var c = Copy(); c.FontName = name; return c; }
        public CellStyle WithSize(float size) { var c = Copy(); c.FontSize = size; return c; }
        public CellStyle WithBold(bool v) { var c = Copy(); c.Bold = v; return c; }
        public CellStyle WithItalic(bool v) { var c = Copy(); c.Italic = v; return c; }
        public CellStyle WithUnderline(bool v) { var c = Copy(); c.Underline = v; return c; }
        public CellStyle WithForeColor(Color v) { var c = Copy(); c.ForeColor = v; return c; }
        public CellStyle WithBackColor(Color v) { var c = Copy(); c.BackColor = v; return c; }
        public CellStyle WithHAlign(HAlign v) { var c = Copy(); c.HAlign = v; return c; }
        public CellStyle WithVAlign(VAlign v) { var c = Copy(); c.VAlign = v; return c; }
        public CellStyle WithWrap(bool v) { var c = Copy(); c.Wrap = v; return c; }
        public CellStyle WithNumberFormat(string v) { var c = Copy(); c.NumberFormat = string.IsNullOrEmpty(v) ? "General" : v; return c; }
        public CellStyle WithBorders(Borders v) { var c = Copy(); c.Borders = v; return c; }

        public bool IsDefault { get { return Equals(Default); } }

        public FontStyle FontStyle
        {
            get
            {
                var fs = System.Drawing.FontStyle.Regular;
                if (Bold) fs |= System.Drawing.FontStyle.Bold;
                if (Italic) fs |= System.Drawing.FontStyle.Italic;
                if (Underline) fs |= System.Drawing.FontStyle.Underline;
                return fs;
            }
        }

        public bool Equals(CellStyle o)
        {
            if (ReferenceEquals(o, null)) return false;
            if (ReferenceEquals(o, this)) return true;
            return FontName == o.FontName && FontSize == o.FontSize && Bold == o.Bold && Italic == o.Italic &&
                   Underline == o.Underline && ForeColor.ToArgb() == o.ForeColor.ToArgb() && ForeColor.IsEmpty == o.ForeColor.IsEmpty &&
                   BackColor.ToArgb() == o.BackColor.ToArgb() && BackColor.IsEmpty == o.BackColor.IsEmpty &&
                   HAlign == o.HAlign && VAlign == o.VAlign && Wrap == o.Wrap && NumberFormat == o.NumberFormat && Borders == o.Borders;
        }

        public override bool Equals(object obj) { return Equals(obj as CellStyle); }

        public override int GetHashCode()
        {
            unchecked
            {
                int h = FontName.GetHashCode();
                h = h * 31 + FontSize.GetHashCode();
                h = h * 31 + (int)FontStyle;
                h = h * 31 + ForeColor.ToArgb();
                h = h * 31 + BackColor.ToArgb();
                h = h * 31 + (int)HAlign * 7 + (int)VAlign;
                h = h * 31 + NumberFormat.GetHashCode();
                h = h * 31 + (int)Borders;
                return h;
            }
        }
    }
}
