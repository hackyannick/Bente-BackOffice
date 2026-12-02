using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace BenteOffice.Presentation.Model
{
    /// <summary>Aufgelöste Zeichenformatierung eines Textabschnitts.</summary>
    public struct ResolvedFormat
    {
        public string Font;
        public float Size;
        public bool Bold, Italic, Underline;
        public Color Color;

        public FontStyle Style
        {
            get
            {
                var s = FontStyle.Regular;
                if (Bold) s |= FontStyle.Bold;
                if (Italic) s |= FontStyle.Italic;
                if (Underline) s |= FontStyle.Underline;
                return s;
            }
        }
    }

    /// <summary>
    /// Platzhaltergeometrie der Folienlayouts, Formatvorgaben der Platzhalter
    /// sowie das Anwenden von Layouts, Designs und Foliengrößen.
    /// </summary>
    public static class LayoutEngine
    {
        public const string TitlePrompt = "Klicken Sie, um Titel hinzuzufügen";
        public const string SubtitlePrompt = "Klicken Sie, um Untertitel hinzuzufügen";
        public const string BodyPrompt = "Klicken Sie, um Text hinzuzufügen";

        public static readonly float[] BodySizes = { 32, 28, 24, 20, 20, 20, 20, 20, 20 };

        /// <summary>Einzug je Gliederungsebene in Punkt.</summary>
        public const float LevelIndent = 36f;

        // ------------------------------------------------------------------
        // Geometrie
        // ------------------------------------------------------------------

        public static RectangleF TitleRect(RectangleF area, bool titleSlide)
        {
            if (titleSlide)
                return new RectangleF(area.X + area.Width * 0.075f, area.Y + area.Height * 0.31f, area.Width * 0.85f, area.Height * 0.2144f);
            float mx = area.Width * 0.05f;
            return new RectangleF(area.X + mx, area.Y + area.Height * 0.04f, area.Width - 2 * mx, area.Height * 0.1667f);
        }

        public static RectangleF SubtitleRect(RectangleF area)
        {
            return new RectangleF(area.X + area.Width * 0.15f, area.Y + area.Height * 0.5667f, area.Width * 0.7f, area.Height * 0.2556f);
        }

        public static RectangleF BodyRect(RectangleF area, int column, int columns)
        {
            float mx = area.Width * 0.05f;
            float y = area.Y + area.Height * 0.2333f, h = area.Height * 0.66f;
            float w = area.Width - 2 * mx;
            if (columns <= 1) return new RectangleF(area.X + mx, y, w, h);
            float gap = area.Width * 0.0167f;
            float cw = (w - gap) / 2f;
            return new RectangleF(area.X + mx + column * (cw + gap), y, cw, h);
        }

        /// <summary>Vorgabeposition eines Platzhalters für Design, Layout und Foliengröße.</summary>
        public static RectangleF PlaceholderRect(DesignTemplate design, SizeF size, SlideLayout layout, PlaceholderKind kind)
        {
            var area = design.LayoutArea(size);
            switch (kind)
            {
                case PlaceholderKind.Title: return TitleRect(area, layout == SlideLayout.TitleSlide);
                case PlaceholderKind.Subtitle: return SubtitleRect(area);
                case PlaceholderKind.Body: return BodyRect(area, 0, layout == SlideLayout.TwoColumns ? 2 : 1);
                case PlaceholderKind.Body2: return BodyRect(area, 1, 2);
            }
            return new RectangleF(size.Width * 0.25f, size.Height * 0.25f, size.Width * 0.5f, size.Height * 0.5f);
        }

        public static IEnumerable<PlaceholderKind> PlaceholdersOf(SlideLayout layout)
        {
            switch (layout)
            {
                case SlideLayout.TitleSlide: return new[] { PlaceholderKind.Title, PlaceholderKind.Subtitle };
                case SlideLayout.TitleAndText: return new[] { PlaceholderKind.Title, PlaceholderKind.Body };
                case SlideLayout.TitleOnly: return new[] { PlaceholderKind.Title };
                case SlideLayout.TwoColumns: return new[] { PlaceholderKind.Title, PlaceholderKind.Body, PlaceholderKind.Body2 };
                default: return new PlaceholderKind[0];
            }
        }

        public static ShapeElement CreatePlaceholder(DesignTemplate design, SizeF size, SlideLayout layout, PlaceholderKind kind)
        {
            var s = new ShapeElement
            {
                Kind = ShapeKind.TextBox,
                Placeholder = kind,
                Bounds = PlaceholderRect(design, size, layout, kind),
                Anchor = kind == PlaceholderKind.Title ? VerticalAnchor.Middle : VerticalAnchor.Top
            };
            var p = new TextParagraph();
            p.Runs.Add(new TextRun());
            p.Align = DefaultAlign(design, layout, kind);
            s.Paragraphs.Add(p);
            return s;
        }

        public static TextAlign DefaultAlign(DesignTemplate design, SlideLayout layout, PlaceholderKind kind)
        {
            if (kind == PlaceholderKind.Subtitle) return TextAlign.Center;
            if (kind == PlaceholderKind.Title) return layout == SlideLayout.TitleSlide ? TextAlign.Center : design.TitleAlign;
            return TextAlign.Left;
        }

        public static string PromptOf(PlaceholderKind kind)
        {
            switch (kind)
            {
                case PlaceholderKind.Title: return TitlePrompt;
                case PlaceholderKind.Subtitle: return SubtitlePrompt;
                case PlaceholderKind.Body:
                case PlaceholderKind.Body2: return BodyPrompt;
            }
            return null;
        }

        // ------------------------------------------------------------------
        // Formatvorgaben
        // ------------------------------------------------------------------

        public static bool IsBodyLike(ShapeElement s)
        {
            return s.Placeholder == PlaceholderKind.Body || s.Placeholder == PlaceholderKind.Body2;
        }

        public static BulletStyle EffectiveBullet(ShapeElement s, TextParagraph p)
        {
            if (p.Bullet.HasValue) return p.Bullet.Value;
            return IsBodyLike(s) ? BulletStyle.Bullet : BulletStyle.None;
        }

        public static ResolvedFormat Defaults(DesignTemplate d, ShapeElement s, int level)
        {
            var f = new ResolvedFormat { Font = d.BodyFont, Size = 18, Color = d.BodyColor };
            switch (s.Placeholder)
            {
                case PlaceholderKind.Title:
                    f.Font = d.TitleFont; f.Size = 44; f.Bold = d.TitleBold; f.Color = d.TitleColor;
                    break;
                case PlaceholderKind.Subtitle:
                    f.Size = 32;
                    break;
                case PlaceholderKind.Body:
                case PlaceholderKind.Body2:
                    f.Size = BodySizes[Math.Max(0, Math.Min(BodySizes.Length - 1, level))];
                    break;
                default:
                    if (s.Kind != ShapeKind.TextBox) f.Color = d.ShapeText;
                    break;
            }
            return f;
        }

        public static ResolvedFormat Resolve(DesignTemplate d, ShapeElement s, TextParagraph p, TextRun r)
        {
            var f = Defaults(d, s, p.Level);
            if (r == null) return f;
            if (!string.IsNullOrEmpty(r.Font)) f.Font = r.Font;
            if (r.Size > 0) f.Size = r.Size;
            if (r.Bold.HasValue) f.Bold = r.Bold.Value;
            if (r.Italic.HasValue) f.Italic = r.Italic.Value;
            if (r.Underline.HasValue) f.Underline = r.Underline.Value;
            if (!r.Color.IsEmpty) f.Color = r.Color;
            return f;
        }

        /// <summary>Speichert eine aufgelöste Formatierung so, dass Vorgabewerte geerbt bleiben.</summary>
        public static void Store(DesignTemplate d, ShapeElement s, int level, TextRun r, ResolvedFormat f)
        {
            var def = Defaults(d, s, level);
            r.Font = string.Equals(f.Font, def.Font, StringComparison.OrdinalIgnoreCase) ? null : f.Font;
            r.Size = Math.Abs(f.Size - def.Size) < 0.05f ? 0 : f.Size;
            r.Bold = f.Bold == def.Bold ? (bool?)null : f.Bold;
            r.Italic = f.Italic == def.Italic ? (bool?)null : f.Italic;
            r.Underline = f.Underline == def.Underline ? (bool?)null : f.Underline;
            r.Color = f.Color.ToArgb() == def.Color.ToArgb() ? Color.Empty : f.Color;
        }

        public static char BulletCharFor(DesignTemplate d, int level)
        {
            switch (level % 4)
            {
                case 0: return d.BulletChar;
                case 1: return '–';
                case 2: return '•';
                default: return '–';
            }
        }

        // ------------------------------------------------------------------
        // Layout, Design und Foliengröße anwenden
        // ------------------------------------------------------------------

        public static void ApplyLayout(PresentationDocument pres, Slide slide, SlideLayout layout)
        {
            var design = slide.Design;
            var size = pres.SlideSize;
            var old = slide.Elements.OfType<ShapeElement>().Where(e => e.IsPlaceholder).ToList();
            var wanted = PlaceholdersOf(layout).ToList();

            Func<PlaceholderKind, ShapeElement> take = k =>
            {
                var hit = old.FirstOrDefault(o => o.Placeholder == k);
                if (hit == null && k == PlaceholderKind.Subtitle) hit = old.FirstOrDefault(o => o.Placeholder == PlaceholderKind.Body);
                if (hit == null && k == PlaceholderKind.Body) hit = old.FirstOrDefault(o => o.Placeholder == PlaceholderKind.Subtitle);
                if (hit != null) old.Remove(hit);
                return hit;
            };

            var result = new List<ShapeElement>();
            foreach (var k in wanted)
            {
                var existing = take(k);
                var fresh = CreatePlaceholder(design, size, layout, k);
                if (existing != null)
                {
                    bool wasDefault = IsAtDefault(existing, design, size, slide.Layout);
                    existing.Placeholder = k;
                    existing.Anchor = fresh.Anchor;
                    if (wasDefault) existing.Bounds = fresh.Bounds;
                    if (existing.HasText)
                    {
                        foreach (var p in existing.Paragraphs)
                        {
                            if (k == PlaceholderKind.Title || k == PlaceholderKind.Subtitle) { p.Align = fresh.Paragraphs[0].Align; p.Level = 0; }
                            else if (p.Align == TextAlign.Center) p.Align = TextAlign.Left;
                        }
                    }
                    else existing.Paragraphs = fresh.Paragraphs;
                    result.Add(existing);
                }
                else result.Add(fresh);
            }

            // übrige Platzhalter: leere entfernen, gefüllte als freie Textfelder behalten
            foreach (var o in old)
            {
                if (!o.HasText) slide.Elements.Remove(o);
                else
                {
                    o.Placeholder = PlaceholderKind.None;
                    o.AutoGrow = false;
                }
            }

            // Platzhalter unten in der Z-Reihenfolge einsortieren (in Layout-Reihenfolge)
            foreach (var r in result) slide.Elements.Remove(r);
            slide.Elements.InsertRange(0, result);
            slide.Layout = layout;
            slide.Touch();
        }

        public static bool IsAtDefault(ShapeElement s, DesignTemplate design, SizeF size, SlideLayout layout)
        {
            if (!s.IsPlaceholder) return false;
            var d = PlaceholderRect(design, size, layout, s.Placeholder);
            return Math.Abs(d.X - s.Bounds.X) < 0.6f && Math.Abs(d.Y - s.Bounds.Y) < 0.6f &&
                   Math.Abs(d.Width - s.Bounds.Width) < 0.6f && Math.Abs(d.Height - s.Bounds.Height) < 0.6f;
        }

        public static void ApplyDesign(PresentationDocument pres, Slide slide, string designKey)
        {
            var oldDesign = slide.Design;
            var newDesign = DesignCatalog.Get(designKey);
            foreach (var s in slide.Elements.OfType<ShapeElement>().Where(e => e.IsPlaceholder))
            {
                if (IsAtDefault(s, oldDesign, pres.SlideSize, slide.Layout))
                    s.Bounds = PlaceholderRect(newDesign, pres.SlideSize, slide.Layout, s.Placeholder);
                if (s.Placeholder == PlaceholderKind.Title)
                {
                    var oldAlign = DefaultAlign(oldDesign, slide.Layout, s.Placeholder);
                    var newAlign = DefaultAlign(newDesign, slide.Layout, s.Placeholder);
                    foreach (var p in s.Paragraphs) if (p.Align == oldAlign) p.Align = newAlign;
                }
            }
            slide.DesignKey = newDesign.Key;
            slide.Touch();
        }

        /// <summary>Ändert die Foliengröße und passt die Positionen aller Elemente an.</summary>
        public static void ChangeSlideSize(PresentationDocument pres, SizeF newSize)
        {
            var old = pres.SlideSize;
            if (old == newSize) return;
            float sx = newSize.Width / old.Width, sy = newSize.Height / old.Height;
            foreach (var slide in pres.Slides)
            {
                foreach (var e in slide.Elements)
                {
                    var sh = e as ShapeElement;
                    if (sh != null && IsAtDefault(sh, slide.Design, old, slide.Layout))
                    {
                        sh.Bounds = PlaceholderRect(slide.Design, newSize, slide.Layout, sh.Placeholder);
                        continue;
                    }
                    var b = e.Bounds;
                    if (e is PictureElement)
                    {
                        // Seitenverhältnis von Grafiken bleibt erhalten
                        float k = Math.Min(sx, sy);
                        float cx = (b.X + b.Width / 2) * sx, cy = (b.Y + b.Height / 2) * sy;
                        e.Bounds = new RectangleF(cx - b.Width * k / 2, cy - b.Height * k / 2, b.Width * k, b.Height * k);
                    }
                    else e.Bounds = new RectangleF(b.X * sx, b.Y * sy, b.Width * sx, b.Height * sy);
                }
                slide.Touch();
            }
            pres.SlideSize = newSize;
        }
    }
}
