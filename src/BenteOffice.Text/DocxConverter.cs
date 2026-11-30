using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace BenteOffice.Text
{
    /// <summary>
    /// Einfache Konvertierung zwischen RTF (RichTextBox) und Word-Dokumenten (.docx).
    /// Übernommen werden Absätze, Ausrichtung, Aufzählungen sowie Zeichenformate
    /// (fett, kursiv, unterstrichen, durchgestrichen, Schriftart, -größe, -farbe, Hervorhebung).
    /// </summary>
    public static class DocxConverter
    {
        // ======================= Export =======================

        public static void Save(RichTextBox source, string path, PageLayout page)
        {
            using (var rtb = new RichTextBoxEx())
            {
                var handle = rtb.Handle;
                rtb.Rtf = source.Rtf;
                using (var doc = WordprocessingDocument.Create(path, WordprocessingDocumentType.Document))
                {
                    var main = doc.AddMainDocumentPart();
                    var body = new W.Body();
                    main.Document = new W.Document(body);
                    bool usesBullets = false, usesNumbers = false;

                    string text = rtb.Text;
                    int pos = 0;
                    while (pos <= text.Length)
                    {
                        int end = text.IndexOf('\n', pos);
                        if (end < 0) end = text.Length;
                        var para = new W.Paragraph();
                        var pPr = new W.ParagraphProperties();

                        rtb.Select(pos, 0);
                        var align = rtb.SelectionAlignment;
                        bool justify = rtb.SelectionJustified;
                        var just = justify ? W.JustificationValues.Both
                            : align == HorizontalAlignment.Center ? W.JustificationValues.Center
                            : align == HorizontalAlignment.Right ? W.JustificationValues.Right
                            : W.JustificationValues.Left;
                        pPr.Append(new W.Justification { Val = just });

                        var numbering = rtb.SelectionNumbering;
                        if (numbering == ListNumbering.None && rtb.SelectionBullet) numbering = ListNumbering.Bullet;
                        if (numbering != ListNumbering.None)
                        {
                            bool bullet = numbering == ListNumbering.Bullet;
                            if (bullet) usesBullets = true; else usesNumbers = true;
                            pPr.Append(new W.NumberingProperties(new W.NumberingLevelReference { Val = 0 }, new W.NumberingId { Val = bullet ? 1 : 2 }));
                        }
                        else if (rtb.SelectionIndent > 0 || rtb.SelectionHangingIndent != 0 || rtb.SelectionRightIndent > 0)
                        {
                            int left = PxToTwips(rtb.SelectionIndent + rtb.SelectionHangingIndent);
                            int hanging = PxToTwips(rtb.SelectionHangingIndent);
                            var ind = new W.Indentation { Left = left.ToString(CultureInfo.InvariantCulture), Right = PxToTwips(rtb.SelectionRightIndent).ToString(CultureInfo.InvariantCulture) };
                            if (hanging > 0) ind.Hanging = hanging.ToString(CultureInfo.InvariantCulture);
                            else if (hanging < 0) ind.FirstLine = (-hanging).ToString(CultureInfo.InvariantCulture);
                            pPr.Append(ind);
                        }
                        para.Append(pPr);

                        // Läufe mit gleichem Format zusammenfassen
                        int i = pos;
                        while (i < end)
                        {
                            rtb.Select(i, 1);
                            var fmt = CharFormat.Read(rtb, rtb.BackColor);
                            int j = i + 1;
                            while (j < end)
                            {
                                rtb.Select(j, 1);
                                if (!CharFormat.Read(rtb, rtb.BackColor).Equals(fmt)) break;
                                j++;
                            }
                            para.Append(CreateRun(text.Substring(i, j - i), fmt));
                            i = j;
                        }
                        body.Append(para);
                        pos = end + 1;
                        if (end == text.Length) break;
                    }

                    uint pw = 11906, ph = 16838;
                    int mt = 1417, mb = 1134; uint ml = 1417, mr = 1417;
                    if (page != null)
                    {
                        pw = (uint)(page.PaperWidth * 14.4); ph = (uint)(page.PaperHeight * 14.4);
                        if (page.Landscape) { var t = pw; pw = ph; ph = t; }
                        mt = (int)(page.Margins.Top * 14.4); mb = (int)(page.Margins.Bottom * 14.4);
                        ml = (uint)(page.Margins.Left * 14.4); mr = (uint)(page.Margins.Right * 14.4);
                    }
                    var pgSz = new W.PageSize { Width = pw, Height = ph };
                    if (page != null && page.Landscape) pgSz.Orient = W.PageOrientationValues.Landscape;
                    body.Append(new W.SectionProperties(pgSz,
                        new W.PageMargin { Top = mt, Bottom = mb, Left = ml, Right = mr, Header = 708, Footer = 708, Gutter = 0 }));

                    if (usesBullets || usesNumbers) AddNumbering(main);
                    AddDefaultStyles(main);
                    main.Document.Save();
                }
            }
        }

        private static int PxToTwips(int px) { return px * 15; }

        private static W.Run CreateRun(string text, CharFormat f)
        {
            var run = new W.Run();
            var rPr = new W.RunProperties();
            if (!string.IsNullOrEmpty(f.FontName))
                rPr.Append(new W.RunFonts { Ascii = f.FontName, HighAnsi = f.FontName, ComplexScript = f.FontName });
            if (f.Bold) rPr.Append(new W.Bold());
            if (f.Italic) rPr.Append(new W.Italic());
            if (f.Strike) rPr.Append(new W.Strike());
            if (!f.Color.IsEmpty && f.Color.ToArgb() != Color.Black.ToArgb())
                rPr.Append(new W.Color { Val = Hex(f.Color) });
            if (f.Size > 0) rPr.Append(new W.FontSize { Val = ((int)Math.Round(f.Size * 2)).ToString(CultureInfo.InvariantCulture) });
            if (!f.Back.IsEmpty && f.Back.ToArgb() != Color.White.ToArgb())
                rPr.Append(new W.Shading { Val = W.ShadingPatternValues.Clear, Color = "auto", Fill = Hex(f.Back) });
            if (f.Underline) rPr.Append(new W.Underline { Val = W.UnderlineValues.Single });
            if (f.Offset > 0) rPr.Append(new W.VerticalTextAlignment { Val = W.VerticalPositionValues.Superscript });
            else if (f.Offset < 0) rPr.Append(new W.VerticalTextAlignment { Val = W.VerticalPositionValues.Subscript });
            if (rPr.HasChildren) run.Append(rPr);

            // Tabulatoren als eigene Elemente
            var parts = text.Split('\t');
            for (int i = 0; i < parts.Length; i++)
            {
                if (i > 0) run.Append(new W.TabChar());
                if (parts[i].Length > 0)
                    run.Append(new W.Text(parts[i]) { Space = SpaceProcessingModeValues.Preserve });
            }
            return run;
        }

        private static string Hex(Color c) { return string.Format("{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B); }

        private static void AddNumbering(MainDocumentPart main)
        {
            var part = main.AddNewPart<NumberingDefinitionsPart>();
            var bulletAbs = new W.AbstractNum(
                new W.Level(
                    new W.NumberingFormat { Val = W.NumberFormatValues.Bullet },
                    new W.LevelText { Val = "\u2022" },
                    new W.LevelJustification { Val = W.LevelJustificationValues.Left },
                    new W.PreviousParagraphProperties(new W.Indentation { Left = "720", Hanging = "360" }),
                    new W.NumberingSymbolRunProperties(new W.RunFonts { Ascii = "Symbol", HighAnsi = "Symbol", Hint = W.FontTypeHintValues.Default })
                ) { LevelIndex = 0 }) { AbstractNumberId = 1 };
            var numAbs = new W.AbstractNum(
                new W.Level(
                    new W.StartNumberingValue { Val = 1 },
                    new W.NumberingFormat { Val = W.NumberFormatValues.Decimal },
                    new W.LevelText { Val = "%1." },
                    new W.LevelJustification { Val = W.LevelJustificationValues.Left },
                    new W.PreviousParagraphProperties(new W.Indentation { Left = "720", Hanging = "360" })
                ) { LevelIndex = 0 }) { AbstractNumberId = 2 };
            // Für das Aufzählungszeichen reicht die Standardschrift
            bulletAbs.Descendants<W.NumberingSymbolRunProperties>().First().Remove();
            part.Numbering = new W.Numbering(bulletAbs, numAbs,
                new W.NumberingInstance(new W.AbstractNumId { Val = 1 }) { NumberID = 1 },
                new W.NumberingInstance(new W.AbstractNumId { Val = 2 }) { NumberID = 2 });
            part.Numbering.Save();
        }

        private static void AddDefaultStyles(MainDocumentPart main)
        {
            var part = main.AddNewPart<StyleDefinitionsPart>();
            part.Styles = new W.Styles(
                new W.DocDefaults(
                    new W.RunPropertiesDefault(new W.RunPropertiesBaseStyle(
                        new W.RunFonts { Ascii = "Times New Roman", HighAnsi = "Times New Roman", ComplexScript = "Times New Roman" },
                        new W.FontSize { Val = "24" },
                        new W.Languages { Val = "de-DE" })),
                    new W.ParagraphPropertiesDefault(new W.ParagraphPropertiesBaseStyle(new W.SpacingBetweenLines { After = "0", Line = "240", LineRule = W.LineSpacingRuleValues.Auto }))));
            part.Styles.Save();
        }

        private struct CharFormat
        {
            public string FontName;
            public float Size;
            public bool Bold, Italic, Underline, Strike;
            public Color Color, Back;
            public int Offset;

            public static CharFormat Read(RichTextBox rtb, Color background)
            {
                var f = new CharFormat();
                var font = rtb.SelectionFont;
                if (font != null)
                {
                    f.FontName = font.Name;
                    f.Size = font.SizeInPoints;
                    f.Bold = font.Bold; f.Italic = font.Italic; f.Underline = font.Underline; f.Strike = font.Strikeout;
                }
                f.Color = rtb.SelectionColor;
                try { f.Back = rtb.SelectionBackColor; } catch { f.Back = Color.Empty; }
                if (f.Back.ToArgb() == background.ToArgb() || f.Back.ToArgb() == SystemColors.Window.ToArgb() || f.Back.ToArgb() == SystemColors.Control.ToArgb())
                    f.Back = Color.Empty;
                f.Offset = rtb.SelectionCharOffset;
                return f;
            }

            public bool Equals(CharFormat o)
            {
                return FontName == o.FontName && Math.Abs(Size - o.Size) < 0.01f && Bold == o.Bold && Italic == o.Italic &&
                       Underline == o.Underline && Strike == o.Strike && Color.ToArgb() == o.Color.ToArgb() &&
                       Back.ToArgb() == o.Back.ToArgb() && Offset == o.Offset;
            }
        }

        // ======================= Import =======================

        public static string LoadAsRtf(string path)
        {
            using (var doc = WordprocessingDocument.Open(path, false))
            {
                var main = doc.MainDocumentPart;
                var builder = new RtfBuilder();
                var styles = main.StyleDefinitionsPart != null ? main.StyleDefinitionsPart.Styles : null;
                var numbering = main.NumberingDefinitionsPart != null ? main.NumberingDefinitionsPart.Numbering : null;

                string defFont = "Times New Roman";
                float defSize = 12f;
                if (styles != null && styles.DocDefaults != null)
                {
                    var rpd = styles.DocDefaults.Descendants<W.RunPropertiesBaseStyle>().FirstOrDefault();
                    if (rpd != null)
                    {
                        var rf = rpd.GetFirstChild<W.RunFonts>();
                        if (rf != null && rf.Ascii != null && rf.Ascii.Value != null) defFont = rf.Ascii.Value;
                        var sz = rpd.GetFirstChild<W.FontSize>();
                        float s;
                        if (sz != null && sz.Val != null && float.TryParse(sz.Val.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out s)) defSize = s / 2f;
                    }
                }

                var body = main.Document.Body;
                foreach (var block in body.Elements())
                {
                    var p = block as W.Paragraph;
                    if (p != null) { AppendParagraph(builder, p, defFont, defSize, numbering, styles); continue; }
                    var table = block as W.Table;
                    if (table != null)
                    {
                        foreach (var row in table.Elements<W.TableRow>())
                        {
                            var cells = row.Elements<W.TableCell>().ToList();
                            builder.BeginRow(cells.Count);
                            foreach (var cell in cells)
                            {
                                bool first = true;
                                foreach (var cp in cell.Elements<W.Paragraph>())
                                {
                                    if (!first) builder.Raw("\\line ");
                                    AppendRuns(builder, cp, defFont, defSize, styles);
                                    first = false;
                                }
                                builder.EndCell();
                            }
                            builder.EndRow();
                        }
                        builder.Raw("\\pard\\par\n");
                    }
                }
                return builder.ToString();
            }
        }

        private static void AppendParagraph(RtfBuilder b, W.Paragraph p, string defFont, float defSize, W.Numbering numbering, W.Styles styles)
        {
            var pPr = p.ParagraphProperties;
            b.Raw("\\pard");
            string align = "\\ql";
            bool isBullet = false, isNumber = false;
            if (pPr != null)
            {
                if (pPr.Justification != null && pPr.Justification.Val != null)
                {
                    var v = pPr.Justification.Val.Value;
                    if (v == W.JustificationValues.Center) align = "\\qc";
                    else if (v == W.JustificationValues.Right) align = "\\qr";
                    else if (v == W.JustificationValues.Both) align = "\\qj";
                }
                if (pPr.NumberingProperties != null && pPr.NumberingProperties.NumberingId != null)
                {
                    isBullet = IsBulletList(numbering, pPr.NumberingProperties.NumberingId.Val);
                    isNumber = !isBullet;
                }
                var ind = pPr.Indentation;
                if (ind != null && !isBullet && !isNumber)
                {
                    int left = ParseInt(ind.Left != null ? ind.Left.Value : null);
                    int right = ParseInt(ind.Right != null ? ind.Right.Value : null);
                    int first = ParseInt(ind.FirstLine != null ? ind.FirstLine.Value : null) - ParseInt(ind.Hanging != null ? ind.Hanging.Value : null);
                    if (left != 0) b.Raw("\\li" + left);
                    if (right != 0) b.Raw("\\ri" + right);
                    if (first != 0) b.Raw("\\fi" + first);
                }
                var sp = pPr.SpacingBetweenLines;
                if (sp != null)
                {
                    if (sp.Before != null) b.Raw("\\sb" + ParseInt(sp.Before.Value));
                    if (sp.After != null) b.Raw("\\sa" + ParseInt(sp.After.Value));
                }
                // Überschriften etwas hervorheben
                if (pPr.ParagraphStyleId != null && pPr.ParagraphStyleId.Val != null)
                {
                    var sid = pPr.ParagraphStyleId.Val.Value ?? "";
                    if (sid.StartsWith("Heading", StringComparison.OrdinalIgnoreCase) || sid.StartsWith("berschrift", StringComparison.OrdinalIgnoreCase) || sid.StartsWith("Title", StringComparison.OrdinalIgnoreCase))
                        b.HeadingLevel = sid.Length > 0 && char.IsDigit(sid[sid.Length - 1]) ? sid[sid.Length - 1] - '0' : 1;
                }
            }
            b.Raw(align);
            if (isBullet) b.Raw("{\\pntext\\f" + b.Font("Symbol") + "\\'B7\\tab}{\\*\\pn\\pnlvlblt\\pnf" + b.Font("Symbol") + "\\pnindent360{\\pntxtb\\'B7}}\\fi-360\\li720");
            if (isNumber) b.Raw("{\\*\\pn\\pnlvlbody\\pndec\\pnstart1\\pnindent360{\\pntxta.}}\\fi-360\\li720");
            b.Raw(" ");
            AppendRuns(b, p, defFont, defSize, styles);
            b.HeadingLevel = 0;
            b.Raw("\\par\n");
        }

        private static void AppendRuns(RtfBuilder b, OpenXmlElement container, string defFont, float defSize, W.Styles styles)
        {
            foreach (var run in container.Descendants<W.Run>())
            {
                var rPr = run.RunProperties;
                string font = defFont;
                float size = b.HeadingLevel > 0 ? Math.Max(defSize, 18 - 2 * b.HeadingLevel) : defSize;
                bool bold = b.HeadingLevel > 0, italic = false, underline = false, strike = false;
                Color color = Color.Empty, back = Color.Empty;
                int offset = 0;
                if (rPr != null)
                {
                    if (rPr.RunFonts != null && rPr.RunFonts.Ascii != null && rPr.RunFonts.Ascii.Value != null) font = rPr.RunFonts.Ascii.Value;
                    if (rPr.FontSize != null && rPr.FontSize.Val != null)
                    {
                        float s;
                        if (float.TryParse(rPr.FontSize.Val.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out s)) size = s / 2f;
                    }
                    if (rPr.Bold != null) bold = rPr.Bold.Val == null || rPr.Bold.Val.Value;
                    if (rPr.Italic != null) italic = rPr.Italic.Val == null || rPr.Italic.Val.Value;
                    if (rPr.Strike != null) strike = rPr.Strike.Val == null || rPr.Strike.Val.Value;
                    if (rPr.Underline != null) underline = rPr.Underline.Val == null || rPr.Underline.Val.Value != W.UnderlineValues.None;
                    if (rPr.Color != null && rPr.Color.Val != null) color = ParseHex(rPr.Color.Val.Value);
                    if (rPr.Shading != null && rPr.Shading.Fill != null) back = ParseHex(rPr.Shading.Fill.Value);
                    if (rPr.Highlight != null && rPr.Highlight.Val != null) back = HighlightColor(rPr.Highlight.Val.Value);
                    if (rPr.VerticalTextAlignment != null && rPr.VerticalTextAlignment.Val != null)
                    {
                        if (rPr.VerticalTextAlignment.Val.Value == W.VerticalPositionValues.Superscript) offset = 1;
                        else if (rPr.VerticalTextAlignment.Val.Value == W.VerticalPositionValues.Subscript) offset = -1;
                    }
                }

                var sb = new StringBuilder();
                foreach (var child in run.ChildElements)
                {
                    if (child is W.Text) sb.Append(RtfBuilder.Escape(((W.Text)child).Text));
                    else if (child is W.TabChar) sb.Append("\\tab ");
                    else if (child is W.Break)
                    {
                        var br = (W.Break)child;
                        if (br.Type != null && br.Type.Value == W.BreakValues.Page) sb.Append("\\page ");
                        else sb.Append("\\line ");
                    }
                    else if (child is W.CarriageReturn) sb.Append("\\line ");
                }
                if (sb.Length == 0) continue;

                b.Raw("{\\f" + b.Font(font) + "\\fs" + (int)Math.Round(size * 2));
                if (bold) b.Raw("\\b");
                if (italic) b.Raw("\\i");
                if (underline) b.Raw("\\ul");
                if (strike) b.Raw("\\strike");
                if (offset > 0) b.Raw("\\super");
                if (offset < 0) b.Raw("\\sub");
                if (!color.IsEmpty) b.Raw("\\cf" + b.Color(color));
                if (!back.IsEmpty) b.Raw("\\highlight" + b.Color(back));
                b.Raw(" ");
                b.Raw(sb.ToString());
                b.Raw("}");
            }
        }

        private static bool IsBulletList(W.Numbering numbering, int numId)
        {
            if (numbering == null) return true;
            var inst = numbering.Elements<W.NumberingInstance>().FirstOrDefault(n => n.NumberID != null && n.NumberID.Value == numId);
            if (inst == null || inst.AbstractNumId == null) return true;
            var abs = numbering.Elements<W.AbstractNum>().FirstOrDefault(a => a.AbstractNumberId != null && a.AbstractNumberId.Value == inst.AbstractNumId.Val.Value);
            if (abs == null) return true;
            var lvl = abs.Elements<W.Level>().FirstOrDefault();
            if (lvl == null || lvl.NumberingFormat == null || lvl.NumberingFormat.Val == null) return true;
            return lvl.NumberingFormat.Val.Value == W.NumberFormatValues.Bullet;
        }

        private static int ParseInt(string s)
        {
            int v;
            return s != null && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : 0;
        }

        private static Color ParseHex(string hex)
        {
            if (string.IsNullOrEmpty(hex) || hex.Length != 6 || hex == "auto") return Color.Empty;
            try { return Color.FromArgb(Convert.ToInt32(hex.Substring(0, 2), 16), Convert.ToInt32(hex.Substring(2, 2), 16), Convert.ToInt32(hex.Substring(4, 2), 16)); }
            catch { return Color.Empty; }
        }

        private static Color HighlightColor(W.HighlightColorValues v)
        {
            if (v == W.HighlightColorValues.Yellow) return Color.Yellow;
            if (v == W.HighlightColorValues.Green) return Color.Lime;
            if (v == W.HighlightColorValues.Cyan) return Color.Cyan;
            if (v == W.HighlightColorValues.Magenta) return Color.Magenta;
            if (v == W.HighlightColorValues.Blue) return Color.Blue;
            if (v == W.HighlightColorValues.Red) return Color.Red;
            if (v == W.HighlightColorValues.LightGray) return Color.LightGray;
            if (v == W.HighlightColorValues.DarkGray) return Color.DarkGray;
            if (v == W.HighlightColorValues.None) return Color.Empty;
            return Color.Yellow;
        }
    }

    /// <summary>Hilfsklasse zum Erzeugen von RTF mit Schrift- und Farbtabelle.</summary>
    public class RtfBuilder
    {
        private readonly List<string> _fonts = new List<string>();
        private readonly List<Color> _colors = new List<Color>();
        private readonly StringBuilder _body = new StringBuilder();
        private float _cellWidth;

        public int HeadingLevel { get; set; }

        public int Font(string name)
        {
            int i = _fonts.IndexOf(name);
            if (i < 0) { _fonts.Add(name); i = _fonts.Count - 1; }
            return i;
        }

        public int Color(Color c)
        {
            for (int i = 0; i < _colors.Count; i++) if (_colors[i].ToArgb() == c.ToArgb()) return i + 1;
            _colors.Add(c);
            return _colors.Count;
        }

        public void Raw(string s) { _body.Append(s); }

        public void BeginRow(int cells)
        {
            _cellWidth = 9000f / Math.Max(1, cells);
            _body.Append("\\trowd\\trgaph108\\trleft0");
            for (int i = 1; i <= cells; i++)
                _body.Append("\\clbrdrt\\brdrs\\brdrw10\\clbrdrl\\brdrs\\brdrw10\\clbrdrb\\brdrs\\brdrw10\\clbrdrr\\brdrs\\brdrw10\\cellx" + (int)(_cellWidth * i));
            _body.Append("\\pard\\intbl ");
        }

        public void EndCell() { _body.Append("\\cell "); }
        public void EndRow() { _body.Append("\\row\n"); }

        private static readonly Dictionary<char, byte> Ansi = BuildAnsiMap();

        private static Dictionary<char, byte> BuildAnsiMap()
        {
            var map = new Dictionary<char, byte>();
            try
            {
                var enc = Encoding.GetEncoding(1252);
                for (int b = 128; b < 256; b++)
                {
                    var str = enc.GetString(new[] { (byte)b });
                    if (str.Length == 1 && str[0] != '?' && !map.ContainsKey(str[0])) map[str[0]] = (byte)b;
                }
            }
            catch { }
            return map;
        }

        public static string Escape(string text)
        {
            var sb = new StringBuilder(text.Length);
            foreach (var ch in text)
            {
                if (ch == '\\' || ch == '{' || ch == '}') sb.Append('\\').Append(ch);
                else if (ch == '\t') sb.Append("\\tab ");
                else if (ch == '\n') sb.Append("\\par\n");
                else if (ch == '\r') continue;
                else if (ch < 128) sb.Append(ch);
                else if (Ansi.ContainsKey(ch)) sb.Append("\\'").Append(Ansi[ch].ToString("x2"));
                else sb.Append("\\u").Append(((short)ch).ToString(CultureInfo.InvariantCulture)).Append('?');
            }
            return sb.ToString();
        }

        public override string ToString()
        {
            if (_fonts.Count == 0) Font("Times New Roman");
            var sb = new StringBuilder();
            sb.Append("{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1031{\\fonttbl");
            for (int i = 0; i < _fonts.Count; i++)
            {
                var charset = _fonts[i] == "Symbol" ? "\\fcharset2" : "\\fcharset0";
                sb.Append("{\\f").Append(i).Append("\\fnil").Append(charset).Append(' ').Append(_fonts[i]).Append(";}");
            }
            sb.Append("}\n{\\colortbl ;");
            foreach (var c in _colors) sb.AppendFormat("\\red{0}\\green{1}\\blue{2};", c.R, c.G, c.B);
            sb.Append("}\n");
            var body = _body.ToString();
            if (body.EndsWith("\\par\n", StringComparison.Ordinal) && !body.EndsWith("\\pard\\par\n", StringComparison.Ordinal))
                body = body.Substring(0, body.Length - 5);
            sb.Append(body);
            sb.Append("}");
            return sb.ToString();
        }
    }
}
