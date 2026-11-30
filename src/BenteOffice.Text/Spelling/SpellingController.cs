using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using BenteOffice.Common.Spelling;

namespace BenteOffice.Text.Spelling
{
    /// <summary>
    /// Rechtschreibprüfung während der Eingabe: prüft den Text nach einer kurzen Pause im Hintergrund
    /// und unterstreicht unbekannte Wörter wie in Word mit einer roten Wellenlinie.
    /// </summary>
    public sealed class SpellingController : IDisposable
    {
        private readonly RichTextBoxEx _rtb;
        private readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer { Interval = 600 };
        private List<SpellToken> _errors = new List<SpellToken>();
        private SpellChecker _checker;
        private SpellLanguage _language;
        private bool _enabled = true;
        private int _version;
        private int _lastLength;
        private CancellationTokenSource _cts;
        private readonly EventHandler _listsChanged;

        /// <summary>Anzahl/Lage der Fehler hat sich geändert.</summary>
        public event EventHandler ErrorsChanged;

        public SpellingController(RichTextBoxEx rtb)
        {
            _rtb = rtb;
            _rtb.TextChanged += OnTextChanged;
            _rtb.PaintOverlay += OnPaintOverlay;
            _timer.Tick += (s, e) => { _timer.Stop(); Recheck(); };
            _listsChanged = (s, e) =>
            {
                if (_rtb.IsDisposed || !_rtb.IsHandleCreated) return;
                try { _rtb.BeginInvoke((Action)Recheck); } catch { }
            };
            SpellChecker.WordListsChanged += _listsChanged;
            _lastLength = rtb.TextLength;
        }

        public SpellChecker Checker { get { return _checker; } }
        public SpellLanguage Language { get { return _language; } }
        public IList<SpellToken> Errors { get { return _errors.AsReadOnly(); } }
        public bool IsReady { get { return _checker != null; } }

        /// <summary>Rechtschreibung während der Eingabe prüfen.</summary>
        public bool CheckAsYouType
        {
            get { return _enabled; }
            set
            {
                _enabled = value;
                if (!value) { SetErrors(new List<SpellToken>()); }
                else Schedule(50);
            }
        }

        /// <summary>Lädt das Wörterbuch der Sprache (im Hintergrund) und prüft anschließend neu.</summary>
        public async Task SetLanguageAsync(SpellLanguage language)
        {
            _language = language;
            if (language == null) { _checker = null; SetErrors(new List<SpellToken>()); return; }
            try
            {
                var checker = await SpellChecker.LoadAsync(language);
                if (_language != language) return;
                _checker = checker;
                Schedule(50);
            }
            catch
            {
                _checker = null;
            }
        }

        private void Schedule(int delay)
        {
            _timer.Stop();
            _timer.Interval = Math.Max(1, delay);
            _timer.Start();
        }

        private void OnTextChanged(object sender, EventArgs e)
        {
            int newLength = _rtb.TextLength;
            int delta = newLength - _lastLength;
            _lastLength = newLength;
            if (_errors.Count > 0)
            {
                // Bereiche verschieben, das gerade bearbeitete Wort nicht mehr markieren
                int caret = _rtb.SelectionStart;
                int editStart = delta >= 0 ? caret - delta : caret;
                int editEnd = delta >= 0 ? caret : caret - delta;
                var moved = new List<SpellToken>(_errors.Count);
                foreach (var t in _errors)
                {
                    if (t.End < editStart) moved.Add(t);
                    else if (t.Start > editEnd && delta >= 0) moved.Add(new SpellToken(t.Start + delta, t.Text));
                    else if (t.Start >= editEnd && delta < 0) moved.Add(new SpellToken(t.Start + delta, t.Text));
                }
                _errors = moved;
                _rtb.Invalidate();
            }
            if (_enabled) Schedule(600);
        }

        /// <summary>Prüft den gesamten Text neu.</summary>
        public void Recheck()
        {
            if (!_enabled || _checker == null || _rtb.IsDisposed) return;
            var text = _rtb.Text;
            var checker = _checker;
            int version = ++_version;
            int caret = _rtb.SelectionStart;
            if (_cts != null) _cts.Cancel();
            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            Task.Run(() => checker.FindErrors(text, token), token).ContinueWith(t =>
            {
                if (t.IsCanceled || t.IsFaulted || version != _version || _rtb.IsDisposed) return;
                var result = t.Result;
                // Das Wort, das gerade getippt wird (Einfügemarke direkt dahinter), noch nicht anstreichen
                if (_rtb.SelectionLength == 0 && _rtb.SelectionStart == caret)
                    result = result.Where(r => r.End != caret).ToList();
                SetErrors(result);
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        private void SetErrors(List<SpellToken> errors)
        {
            _errors = errors;
            _rtb.Invalidate();
            var h = ErrorsChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        /// <summary>Fehler an einer Zeichenposition (für das Kontextmenü).</summary>
        public SpellToken? ErrorAt(int index)
        {
            foreach (var t in _errors)
                if (index >= t.Start && index <= t.End) return t;
            return null;
        }

        /// <summary>Nächster Fehler ab einer Position (mit Umlauf zum Anfang).</summary>
        public SpellToken? NextError(int from)
        {
            if (_errors.Count == 0) return null;
            foreach (var t in _errors.OrderBy(x => x.Start))
                if (t.Start >= from) return t;
            return _errors.OrderBy(x => x.Start).First();
        }

        /// <summary>Ersetzt ein Wort im Dokument; die Formatierung des Wortes bleibt erhalten.</summary>
        public void Replace(SpellToken token, string replacement)
        {
            if (token.End > _rtb.TextLength) return;
            if (_rtb.Text.Substring(token.Start, token.Length) != token.Text) return;
            _rtb.Select(token.Start, token.Length);
            _rtb.SelectedText = replacement;
        }

        // ------------------------------------------------------------------
        // Wellenlinien zeichnen
        // ------------------------------------------------------------------

        private void OnPaintOverlay(object sender, PaintEventArgs e)
        {
            if (!_enabled || _errors.Count == 0) return;
            var clip = e.ClipRectangle;
            int len = _rtb.TextLength;
            int first = Math.Max(0, _rtb.GetCharIndexFromPosition(new Point(0, clip.Top)) - 100);
            int last = Math.Min(len, _rtb.GetCharIndexFromPosition(new Point(_rtb.Width, clip.Bottom)) + 100);
            float zoom = _rtb.ZoomFactor <= 0 ? 1f : _rtb.ZoomFactor;
            int defaultHeight = (int)Math.Ceiling(_rtb.Font.GetHeight(e.Graphics) * zoom);

            using (var pen = new Pen(Color.Red, 1f))
            {
                foreach (var t in _errors)
                {
                    if (t.End < first || t.Start > last || t.End > len) continue;
                    var p1 = _rtb.GetPositionFromCharIndex(t.Start);
                    if (p1.Y > clip.Bottom + 4 || p1.Y + defaultHeight * 3 < clip.Top) continue;

                    // Ende des Wortes (gleiche Zeile)
                    int x2;
                    var pEnd = _rtb.GetPositionFromCharIndex(Math.Min(len, t.End));
                    if (t.End < len && pEnd.Y == p1.Y && pEnd.X > p1.X) x2 = pEnd.X;
                    else
                    {
                        var pLast = _rtb.GetPositionFromCharIndex(t.End - 1);
                        x2 = pLast.Y == p1.Y ? pLast.X + Math.Max(4, (pLast.X - p1.X) / Math.Max(1, t.Length - 1)) : p1.X + t.Length * defaultHeight / 2;
                    }

                    // Unterkante der Zeile: Anfang der nächsten Zeile, begrenzt auf eine plausible Schrifthöhe
                    int line = _rtb.GetLineFromCharIndex(t.Start);
                    int nextLineStart = _rtb.GetFirstCharIndexFromLine(line + 1);
                    int bottom = p1.Y + defaultHeight;
                    if (nextLineStart > t.Start)
                    {
                        int nextTop = _rtb.GetPositionFromCharIndex(nextLineStart).Y;
                        if (nextTop > p1.Y) bottom = Math.Min(nextTop, p1.Y + (int)(defaultHeight * 1.8));
                    }
                    DrawWave(e.Graphics, pen, p1.X, x2, bottom - 2);
                }
            }
        }

        private static void DrawWave(Graphics g, Pen pen, int x1, int x2, int y)
        {
            if (x2 - x1 < 3) x2 = x1 + 3;
            var pts = new List<Point>();
            bool up = true;
            for (int x = x1; x <= x2; x += 2)
            {
                pts.Add(new Point(x, up ? y : y + 2));
                up = !up;
            }
            if (pts.Count > 1) g.DrawLines(pen, pts.ToArray());
        }

        public void Dispose()
        {
            _timer.Dispose();
            SpellChecker.WordListsChanged -= _listsChanged;
            if (_cts != null) _cts.Cancel();
        }
    }
}
