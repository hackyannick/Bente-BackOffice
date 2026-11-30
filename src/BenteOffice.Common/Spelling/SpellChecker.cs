using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using WeCantSpell.Hunspell;

namespace BenteOffice.Common.Spelling
{
    /// <summary>Sprache der Rechtschreibprüfung (Hunspell-Wörterbuch).</summary>
    public sealed class SpellLanguage
    {
        public SpellLanguage(string code, string displayName, string fileBase)
        {
            Code = code; DisplayName = displayName; FileBase = fileBase;
        }

        public string Code { get; private set; }
        public string DisplayName { get; private set; }
        public string FileBase { get; private set; }
        public override string ToString() { return DisplayName; }
    }

    /// <summary>Ein Wort im Text (Position und Länge in Zeichen).</summary>
    public struct SpellToken
    {
        public SpellToken(int start, string text) { Start = start; Text = text; }
        public int Start;
        public string Text;
        public int Length { get { return Text.Length; } }
        public int End { get { return Start + Text.Length; } }
    }

    /// <summary>
    /// Rechtschreibprüfung auf Basis von Hunspell-Wörterbüchern (WeCantSpell.Hunspell, rein verwaltet).
    /// Die Wörterbücher liegen im Ordner "Woerterbuecher" neben dem Programm.
    /// </summary>
    public sealed class SpellChecker
    {
        private static readonly SpellLanguage[] KnownLanguages =
        {
            new SpellLanguage("de-DE", "Deutsch (Deutschland)", "de_DE"),
            new SpellLanguage("de-AT", "Deutsch (Österreich)", "de_AT"),
            new SpellLanguage("de-CH", "Deutsch (Schweiz)", "de_CH"),
            new SpellLanguage("en-US", "Englisch (USA)", "en_US"),
            new SpellLanguage("en-GB", "Englisch (Großbritannien)", "en_GB")
        };

        private static readonly Dictionary<string, Task<SpellChecker>> Loaded = new Dictionary<string, Task<SpellChecker>>(StringComparer.OrdinalIgnoreCase);
        private static readonly object StaticLock = new object();
        private static HashSet<string> _userWords;
        private static readonly HashSet<string> IgnoredWords = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>Wird ausgelöst, wenn sich Benutzerwörterbuch oder Ignorierliste ändern (Text neu prüfen).</summary>
        public static event EventHandler WordListsChanged;

        public static bool IgnoreUppercase = true;
        public static bool IgnoreWordsWithDigits = true;

        private readonly WordList _words;
        private readonly Dictionary<string, bool> _cache = new Dictionary<string, bool>(StringComparer.Ordinal);
        private readonly object _lock = new object();

        public SpellLanguage Language { get; private set; }

        private SpellChecker(SpellLanguage language, WordList words)
        {
            Language = language;
            _words = words;
        }

        // ------------------------------------------------------------------
        // Wörterbücher finden und laden
        // ------------------------------------------------------------------

        public static string DictionaryFolder
        {
            get
            {
                var baseDir = AppDomain.CurrentDomain.BaseDirectory;
                foreach (var c in new[]
                {
                    Path.Combine(baseDir, "Woerterbuecher"),
                    Path.Combine(baseDir, "..", "Woerterbuecher"),
                    Path.Combine(baseDir, "..", "..", "..", "..", "..", "dictionaries")
                })
                {
                    try { if (Directory.Exists(c)) return Path.GetFullPath(c); } catch { }
                }
                return Path.Combine(baseDir, "Woerterbuecher");
            }
        }

        /// <summary>Sprachen, für die ein Wörterbuch vorhanden ist.</summary>
        public static IList<SpellLanguage> AvailableLanguages
        {
            get
            {
                var dir = DictionaryFolder;
                return KnownLanguages.Where(l => File.Exists(Path.Combine(dir, l.FileBase + ".dic")) && File.Exists(Path.Combine(dir, l.FileBase + ".aff"))).ToList();
            }
        }

        public static SpellLanguage FindLanguage(string code)
        {
            var all = AvailableLanguages;
            return all.FirstOrDefault(l => string.Equals(l.Code, code, StringComparison.OrdinalIgnoreCase)) ?? all.FirstOrDefault();
        }

        /// <summary>Lädt ein Wörterbuch im Hintergrund (einmal pro Sprache und Prozess).</summary>
        public static Task<SpellChecker> LoadAsync(SpellLanguage language)
        {
            if (language == null) return Task.FromResult<SpellChecker>(null);
            lock (StaticLock)
            {
                Task<SpellChecker> t;
                if (Loaded.TryGetValue(language.Code, out t) && !t.IsFaulted) return t;
                var dir = DictionaryFolder;
                t = Task.Run(() =>
                {
                    var words = WordList.CreateFromFiles(Path.Combine(dir, language.FileBase + ".dic"), Path.Combine(dir, language.FileBase + ".aff"));
                    LoadUserWords();
                    return new SpellChecker(language, words);
                });
                Loaded[language.Code] = t;
                return t;
            }
        }

        // ------------------------------------------------------------------
        // Benutzerwörterbuch und Ignorierliste
        // ------------------------------------------------------------------

        private static string UserDictionaryPath { get { return Path.Combine(AppPaths.DataDirectory, "benutzer.dic"); } }

        private static void LoadUserWords()
        {
            lock (StaticLock)
            {
                if (_userWords != null) return;
                _userWords = new HashSet<string>(StringComparer.Ordinal);
                try
                {
                    if (File.Exists(UserDictionaryPath))
                        foreach (var line in File.ReadAllLines(UserDictionaryPath, Encoding.UTF8))
                            if (line.Trim().Length > 0) _userWords.Add(line.Trim());
                }
                catch { }
            }
        }

        public static IList<string> UserWords
        {
            get { LoadUserWords(); lock (StaticLock) return _userWords.OrderBy(w => w, StringComparer.CurrentCultureIgnoreCase).ToList(); }
        }

        public static void AddToUserDictionary(string word)
        {
            if (string.IsNullOrWhiteSpace(word)) return;
            LoadUserWords();
            lock (StaticLock)
            {
                if (!_userWords.Add(word.Trim())) return;
                SaveUserWords();
            }
            RaiseChanged();
        }

        public static void RemoveFromUserDictionary(string word)
        {
            LoadUserWords();
            lock (StaticLock)
            {
                if (!_userWords.Remove(word)) return;
                SaveUserWords();
            }
            RaiseChanged();
        }

        private static void SaveUserWords()
        {
            try { File.WriteAllLines(UserDictionaryPath, _userWords.OrderBy(w => w, StringComparer.Ordinal), new UTF8Encoding(false)); } catch { }
        }

        /// <summary>"Alle ignorieren" – gilt bis zum Programmende.</summary>
        public static void IgnoreAll(string word)
        {
            lock (StaticLock) IgnoredWords.Add(word);
            RaiseChanged();
        }

        private static void RaiseChanged()
        {
            lock (StaticLock)
                foreach (var t in Loaded.Values)
                    if (t.Status == TaskStatus.RanToCompletion && t.Result != null)
                        lock (t.Result._lock) t.Result._cache.Clear();
            var h = WordListsChanged;
            if (h != null) h(null, EventArgs.Empty);
        }

        private static bool IsUserWord(string word)
        {
            lock (StaticLock)
            {
                if (IgnoredWords.Contains(word)) return true;
                if (_userWords == null) return false;
                if (_userWords.Contains(word)) return true;
                // "haus" im Benutzerwörterbuch erlaubt auch "Haus" am Satzanfang
                if (word.Length > 1 && char.IsUpper(word[0]))
                    return _userWords.Contains(char.ToLower(word[0]) + word.Substring(1));
                return false;
            }
        }

        // ------------------------------------------------------------------
        // Prüfen
        // ------------------------------------------------------------------

        public bool Check(string word)
        {
            if (word != null && word.IndexOf('\u00AD') >= 0) word = word.Replace("\u00AD", "");
            if (string.IsNullOrEmpty(word) || word.Length < 2) return true;
            if (IgnoreWordsWithDigits && word.Any(char.IsDigit)) return true;
            if (IgnoreUppercase && word.Length > 1 && word.All(c => !char.IsLetter(c) || char.IsUpper(c))) return true;
            if (IsUserWord(word)) return true;

            lock (_lock)
            {
                bool ok;
                if (_cache.TryGetValue(word, out ok)) return ok;
                ok = CheckCore(word);
                if (_cache.Count > 50000) _cache.Clear();
                _cache[word] = ok;
                return ok;
            }
        }

        private bool CheckCore(string word)
        {
            if (_words.Check(word)) return true;
            // typografischer Apostroph
            if (word.IndexOf('’') >= 0 && _words.Check(word.Replace('’', '\''))) return true;
            // Bindestrich-Wörter: gültig, wenn alle Teile gültig sind ("Exchange-Server" ⇒ beide Teile)
            if (word.IndexOf('-') > 0)
            {
                var parts = word.Split(new[] { '-' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length > 1 && parts.All(p => p.Length < 2 || _words.Check(p) || IsUserWord(p) || (IgnoreUppercase && p.All(char.IsUpper)) || p.Any(char.IsDigit)))
                    return true;
            }
            return false;
        }

        /// <summary>Korrekturvorschläge (kann bei langen Komposita einige hundert Millisekunden dauern).</summary>
        public List<string> Suggest(string word, int max = 8)
        {
            if (string.IsNullOrEmpty(word)) return new List<string>();
            try
            {
                IEnumerable<string> s;
                lock (_lock) s = _words.Suggest(word).ToList();
                return s.Distinct().Take(max).ToList();
            }
            catch
            {
                return new List<string>();
            }
        }

        /// <summary>Alle falsch geschriebenen Wörter eines Textes.</summary>
        public List<SpellToken> FindErrors(string text, CancellationToken cancel = default(CancellationToken))
        {
            var result = new List<SpellToken>();
            foreach (var tok in Tokenize(text))
            {
                if (cancel.IsCancellationRequested) break;
                if (Check(tok.Text)) continue;
                // Abkürzungen mit Punkt ("bzw.", "Nr.")
                if (tok.End < text.Length && text[tok.End] == '.' && _words.Check(tok.Text + ".")) continue;
                result.Add(tok);
            }
            return result;
        }

        // ------------------------------------------------------------------
        // Zerlegen in Wörter
        // ------------------------------------------------------------------

        private static bool IsWordChar(char c)
        {
            return char.IsLetterOrDigit(c) || c == '­';
        }

        /// <summary>
        /// Zerlegt Text in Wörter. Bindestriche und Apostrophe innerhalb eines Wortes gehören dazu;
        /// Internet- und E-Mail-Adressen sowie Pfade werden übersprungen.
        /// </summary>
        public static IEnumerable<SpellToken> Tokenize(string text)
        {
            if (string.IsNullOrEmpty(text)) yield break;
            int i = 0, n = text.Length;
            while (i < n)
            {
                // Abschnitt bis zum nächsten Leerraum betrachten
                while (i < n && char.IsWhiteSpace(text[i])) i++;
                int chunkStart = i;
                while (i < n && !char.IsWhiteSpace(text[i])) i++;
                int chunkEnd = i;
                if (chunkEnd <= chunkStart) continue;
                if (IsAddressLike(text, chunkStart, chunkEnd)) continue;

                int j = chunkStart;
                while (j < chunkEnd)
                {
                    while (j < chunkEnd && !IsWordChar(text[j])) j++;
                    int ws = j;
                    while (j < chunkEnd)
                    {
                        char c = text[j];
                        if (IsWordChar(c)) { j++; continue; }
                        // Bindestrich/Apostroph nur zwischen zwei Buchstaben
                        if ((c == '-' || c == '\'' || c == '’') && j + 1 < chunkEnd && IsWordChar(text[j + 1]) && j > ws) { j++; continue; }
                        break;
                    }
                    if (j > ws)
                    {
                        var w = text.Substring(ws, j - ws).Replace("­", "");
                        if (w.Length > 0) yield return new SpellToken(ws, text.Substring(ws, j - ws));
                    }
                }
            }
        }

        private static bool IsAddressLike(string text, int start, int end)
        {
            var chunk = text.Substring(start, end - start);
            return chunk.IndexOf('@') >= 0 || chunk.IndexOf("://", StringComparison.Ordinal) >= 0 ||
                   chunk.StartsWith("www.", StringComparison.OrdinalIgnoreCase) || chunk.IndexOf('\\') >= 0 ||
                   chunk.IndexOf('/') > 0 && chunk.IndexOf('.') > 0;
        }
    }
}
