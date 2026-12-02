using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;

namespace BenteOffice.Presentation.Model
{
    /// <summary>Folienlayouts (wie in PowerPoint 2003).</summary>
    public enum SlideLayout
    {
        TitleSlide,
        TitleAndText,
        TitleOnly,
        Blank,
        TwoColumns
    }

    /// <summary>Platzhalterart eines Textelements.</summary>
    public enum PlaceholderKind
    {
        None,
        Title,
        Subtitle,
        Body,
        Body2
    }

    public enum ShapeKind
    {
        TextBox,
        Rectangle,
        RoundedRectangle,
        Ellipse,
        Triangle,
        BlockArrow,
        Line,
        Arrow
    }

    public enum TextAlign { Left, Center, Right, Justify }

    public enum VerticalAnchor { Top, Middle, Bottom }

    public enum BulletStyle { None, Bullet, Number }

    public enum TransitionKind
    {
        None,
        Fade,
        WipeLeft,
        WipeDown,
        PushLeft,
        PushUp,
        CoverLeft,
        Dissolve,
        Circle,
        Blinds,
        Checkerboard
    }

    public enum TransitionSpeed { Slow, Medium, Fast }

    /// <summary>Gemeinsame Hilfen für Namen in der Oberfläche.</summary>
    public static class ModelNames
    {
        public static string Layout(SlideLayout l)
        {
            switch (l)
            {
                case SlideLayout.TitleSlide: return "Titelfolie";
                case SlideLayout.TitleAndText: return "Titel und Text";
                case SlideLayout.TitleOnly: return "Nur Titel";
                case SlideLayout.Blank: return "Leer";
                case SlideLayout.TwoColumns: return "Titel und zweispaltiger Text";
            }
            return l.ToString();
        }

        public static string Transition(TransitionKind k)
        {
            switch (k)
            {
                case TransitionKind.None: return "Ohne Übergang";
                case TransitionKind.Fade: return "Überblenden";
                case TransitionKind.WipeLeft: return "Wischen nach links";
                case TransitionKind.WipeDown: return "Wischen nach unten";
                case TransitionKind.PushLeft: return "Schieben nach links";
                case TransitionKind.PushUp: return "Schieben nach oben";
                case TransitionKind.CoverLeft: return "Abdecken nach links";
                case TransitionKind.Dissolve: return "Auflösen";
                case TransitionKind.Circle: return "Kreis";
                case TransitionKind.Blinds: return "Jalousie horizontal";
                case TransitionKind.Checkerboard: return "Schachbrett";
            }
            return k.ToString();
        }

        public static string Speed(TransitionSpeed s)
        {
            switch (s)
            {
                case TransitionSpeed.Slow: return "Langsam";
                case TransitionSpeed.Fast: return "Schnell";
                default: return "Mittel";
            }
        }

        public static string Shape(ShapeKind k)
        {
            switch (k)
            {
                case ShapeKind.TextBox: return "Textfeld";
                case ShapeKind.Rectangle: return "Rechteck";
                case ShapeKind.RoundedRectangle: return "Abgerundetes Rechteck";
                case ShapeKind.Ellipse: return "Ellipse";
                case ShapeKind.Triangle: return "Dreieck";
                case ShapeKind.BlockArrow: return "Blockpfeil";
                case ShapeKind.Line: return "Linie";
                case ShapeKind.Arrow: return "Pfeil";
            }
            return k.ToString();
        }
    }

    // =====================================================================
    // Text
    // =====================================================================

    /// <summary>
    /// Textabschnitt mit einheitlicher Formatierung. Nicht gesetzte Werte (null, 0, Color.Empty)
    /// werden aus dem Foliendesign und der Platzhalterart übernommen.
    /// </summary>
    public sealed class TextRun
    {
        public string Text = "";
        public string Font;
        public float Size;
        public bool? Bold;
        public bool? Italic;
        public bool? Underline;
        public Color Color = Color.Empty;

        public TextRun() { }
        public TextRun(string text) { Text = text ?? ""; }

        public TextRun Clone()
        {
            return (TextRun)MemberwiseClone();
        }

        public TextRun CloneEmpty()
        {
            var r = Clone();
            r.Text = "";
            return r;
        }

        public bool SameFormat(TextRun o)
        {
            return o != null && Font == o.Font && Size == o.Size && Bold == o.Bold && Italic == o.Italic &&
                   Underline == o.Underline && Color.ToArgb() == o.Color.ToArgb() && Color.IsEmpty == o.Color.IsEmpty;
        }
    }

    public sealed class TextParagraph
    {
        public TextAlign Align = TextAlign.Left;
        public int Level;
        /// <summary>null = Vorgabe des Platzhalters (Textplatzhalter: Aufzählungszeichen).</summary>
        public BulletStyle? Bullet;
        public List<TextRun> Runs = new List<TextRun>();

        public TextParagraph() { }
        public TextParagraph(string text) { Runs.Add(new TextRun(text)); }

        public string Text { get { return string.Concat(Runs.Select(r => r.Text)); } }

        public bool IsEmpty { get { return Runs.All(r => string.IsNullOrEmpty(r.Text)); } }

        public TextParagraph Clone()
        {
            var p = (TextParagraph)MemberwiseClone();
            p.Runs = Runs.Select(r => r.Clone()).ToList();
            return p;
        }

        /// <summary>Fasst benachbarte Abschnitte mit gleicher Formatierung zusammen.</summary>
        public void Normalize()
        {
            for (int i = Runs.Count - 1; i > 0; i--)
            {
                if (Runs[i].SameFormat(Runs[i - 1]))
                {
                    Runs[i - 1].Text += Runs[i].Text;
                    Runs.RemoveAt(i);
                }
            }
            if (Runs.Count > 1) Runs.RemoveAll(r => r.Text.Length == 0 && Runs.Count > 1);
            if (Runs.Count == 0) Runs.Add(new TextRun());
        }
    }

    // =====================================================================
    // Folienelemente
    // =====================================================================

    public abstract class SlideElement
    {
        /// <summary>Position und Größe in Punkt (1/72 Zoll) auf der Folie.</summary>
        public RectangleF Bounds;

        public abstract SlideElement Clone();

        public virtual bool HasText { get { return false; } }
    }

    /// <summary>Textfeld, Platzhalter, AutoForm oder Linie.</summary>
    public sealed class ShapeElement : SlideElement
    {
        public ShapeKind Kind = ShapeKind.TextBox;
        public PlaceholderKind Placeholder = PlaceholderKind.None;
        public Color FillColor = Color.Empty;
        public Color LineColor = Color.Empty;
        public float LineWidth = 0.75f;
        public bool FlipH, FlipV;
        public VerticalAnchor Anchor = VerticalAnchor.Top;
        public bool WordWrap = true;
        /// <summary>Höhe wächst mit dem Text (Textfelder).</summary>
        public bool AutoGrow;
        public List<TextParagraph> Paragraphs = new List<TextParagraph>();

        public bool IsLine { get { return Kind == ShapeKind.Line || Kind == ShapeKind.Arrow; } }

        public bool IsPlaceholder { get { return Placeholder != PlaceholderKind.None; } }

        public bool CanHoldText { get { return !IsLine; } }

        public override bool HasText { get { return Paragraphs.Any(p => !p.IsEmpty); } }

        public string PlainText { get { return string.Join("\n", Paragraphs.Select(p => p.Text)); } }

        /// <summary>Anfangs- und Endpunkt einer Linie.</summary>
        public PointF LineStart
        {
            get { return new PointF(FlipH ? Bounds.Right : Bounds.Left, FlipV ? Bounds.Bottom : Bounds.Top); }
        }

        public PointF LineEnd
        {
            get { return new PointF(FlipH ? Bounds.Left : Bounds.Right, FlipV ? Bounds.Top : Bounds.Bottom); }
        }

        public void SetLine(PointF a, PointF b)
        {
            Bounds = RectangleF.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
            FlipH = b.X < a.X;
            FlipV = b.Y < a.Y;
        }

        public void SetPlainText(string text)
        {
            Paragraphs.Clear();
            foreach (var line in (text ?? "").Replace("\r\n", "\n").Split('\n'))
                Paragraphs.Add(new TextParagraph(line));
        }

        public override SlideElement Clone()
        {
            var s = (ShapeElement)MemberwiseClone();
            s.Paragraphs = Paragraphs.Select(p => p.Clone()).ToList();
            return s;
        }
    }

    /// <summary>Grafik (Bilddaten werden unverändert gespeichert).</summary>
    public sealed class PictureElement : SlideElement
    {
        private byte[] _data;
        private Image _image;

        public Color LineColor = Color.Empty;
        public float LineWidth = 0.75f;

        public byte[] Data
        {
            get { return _data; }
            set { _data = value; _image = null; }
        }

        /// <summary>Dateiendung (".png", ".jpg" …) passend zu den Daten.</summary>
        public string Extension
        {
            get { return DetectExtension(_data); }
        }

        public Image Image
        {
            get
            {
                if (_image == null && _data != null)
                {
                    try { _image = Image.FromStream(new MemoryStream(_data)); }
                    catch { _image = null; }
                }
                return _image;
            }
        }

        public static string DetectExtension(byte[] d)
        {
            if (d == null || d.Length < 4) return ".png";
            if (d[0] == 0x89 && d[1] == 0x50) return ".png";
            if (d[0] == 0xFF && d[1] == 0xD8) return ".jpg";
            if (d[0] == 'G' && d[1] == 'I' && d[2] == 'F') return ".gif";
            if (d[0] == 'B' && d[1] == 'M') return ".bmp";
            if ((d[0] == 'I' && d[1] == 'I') || (d[0] == 'M' && d[1] == 'M')) return ".tif";
            if (d[0] == 0xD7 && d[1] == 0xCD) return ".wmf";
            if (d[0] == 1 && d[1] == 0 && d[2] == 0 && d[3] == 0) return ".emf";
            return ".png";
        }

        public static string ContentTypeFor(string ext)
        {
            switch (ext)
            {
                case ".jpg": return "image/jpeg";
                case ".gif": return "image/gif";
                case ".bmp": return "image/bmp";
                case ".tif": return "image/tiff";
                case ".wmf": return "image/x-wmf";
                case ".emf": return "image/x-emf";
                default: return "image/png";
            }
        }

        public override SlideElement Clone()
        {
            // Bilddaten werden geteilt (unveränderlich)
            return (PictureElement)MemberwiseClone();
        }
    }

    // =====================================================================
    // Folie und Präsentation
    // =====================================================================

    public sealed class Slide
    {
        private static int _versionCounter;

        public SlideLayout Layout = SlideLayout.TitleAndText;
        public string DesignKey = DesignCatalog.DefaultKey;
        /// <summary>Eigener Hintergrund; Color.Empty = Hintergrund des Designs.</summary>
        public Color Background = Color.Empty;
        public List<SlideElement> Elements = new List<SlideElement>();
        public string Notes = "";
        public TransitionKind Transition = TransitionKind.None;
        public TransitionSpeed TransitionSpeed = TransitionSpeed.Medium;
        public bool AdvanceOnClick = true;
        /// <summary>Automatisch weiter nach Sekunden (0 = aus).</summary>
        public float AdvanceAfter;

        /// <summary>Änderungszähler (für zwischengespeicherte Miniaturansichten).</summary>
        public int Version { get; private set; }

        public Slide() { Touch(); }

        public void Touch() { Version = System.Threading.Interlocked.Increment(ref _versionCounter); }

        public DesignTemplate Design { get { return DesignCatalog.Get(DesignKey); } }

        public ShapeElement FindPlaceholder(PlaceholderKind kind)
        {
            return Elements.OfType<ShapeElement>().FirstOrDefault(e => e.Placeholder == kind);
        }

        public ShapeElement TitleShape
        {
            get { return FindPlaceholder(PlaceholderKind.Title); }
        }

        public string TitleText
        {
            get
            {
                var t = TitleShape;
                return t == null ? "" : t.PlainText.Replace('\n', ' ').Trim();
            }
        }

        public Slide Clone()
        {
            var s = (Slide)MemberwiseClone();
            s.Elements = Elements.Select(e => e.Clone()).ToList();
            s.Touch();
            return s;
        }
    }

    public sealed class PresentationDocument
    {
        public const float DefaultWidth = 720f, DefaultHeight = 540f;

        /// <summary>Foliengröße in Punkt.</summary>
        public SizeF SlideSize = new SizeF(DefaultWidth, DefaultHeight);
        public List<Slide> Slides = new List<Slide>();
        public string Title = "";
        public string Author = "";

        public float Width { get { return SlideSize.Width; } }
        public float Height { get { return SlideSize.Height; } }

        public PresentationDocument Clone()
        {
            var p = (PresentationDocument)MemberwiseClone();
            p.Slides = Slides.Select(s => s.Clone()).ToList();
            return p;
        }

        /// <summary>Neue, leere Präsentation mit einer Titelfolie.</summary>
        public static PresentationDocument CreateNew(string designKey = null)
        {
            var p = new PresentationDocument();
            var s = new Slide { DesignKey = designKey ?? DesignCatalog.DefaultKey };
            LayoutEngine.ApplyLayout(p, s, SlideLayout.TitleSlide);
            p.Slides.Add(s);
            return p;
        }
    }
}
