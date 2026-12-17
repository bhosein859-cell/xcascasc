using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace WarehouseTycoon.Education
{
    /// <summary>
    /// Persian (RTL) text engine for legacy UGUI Text:
    ///  1) Arabic/Persian contextual shaping (isolated / final / initial / medial forms,
    ///     lam-alef ligatures, ZWNJ and combining-mark handling),
    ///  2) line-by-line visual re-ordering (RTL runs reversed, LTR/numeric runs preserved
    ///     in reading order, paired brackets mirrored, combining marks glued to base),
    ///  3) Persian digit conversion (skipping Unity rich-text tags).
    /// </summary>
    public static class PersianText
    {
        public enum Mode { Off, ReorderOnly, FullShaping }

        public static Mode CurrentMode { get; private set; } = Mode.FullShaping;
        static bool _modeLocked;

        // Forms layout: [isolated, final, initial, medial]
        static readonly Dictionary<char, char[]> Forms = new Dictionary<char, char[]>();
        static readonly HashSet<char> Dual = new HashSet<char>();      // connects both sides
        static readonly HashSet<char> Right = new HashSet<char>();     // connects only to previous
        static readonly HashSet<char> Marks = new HashSet<char>();     // combining harakat

        static PersianText()
        {
            // --- dual-joining letters ---
            Add('\u0628', '\uFE8F', '\uFE90', '\uFE91', '\uFE92'); // beh
            Add('\u067E', '\uFB56', '\uFB57', '\uFB58', '\uFB59'); // peh
            Add('\u062A', '\uFE95', '\uFE96', '\uFE97', '\uFE98'); // teh
            Add('\u062B', '\uFE99', '\uFE9A', '\uFE9B', '\uFE9C'); // theh
            Add('\u062C', '\uFE9D', '\uFE9E', '\uFE9F', '\uFEA0'); // jeem
            Add('\u0686', '\uFB7A', '\uFB7B', '\uFB7C', '\uFB7D'); // cheh
            Add('\u062D', '\uFEA1', '\uFEA2', '\uFEA3', '\uFEA4'); // hah
            Add('\u062E', '\uFEA5', '\uFEA6', '\uFEA7', '\uFEA8'); // khah
            Add('\u0633', '\uFEB1', '\uFEB2', '\uFEB3', '\uFEB4'); // seen
            Add('\u0634', '\uFEB5', '\uFEB6', '\uFEB7', '\uFEB8'); // sheen
            Add('\u0635', '\uFEB9', '\uFEBA', '\uFEBB', '\uFEBC'); // sad
            Add('\u0636', '\uFEBD', '\uFEBE', '\uFEBF', '\uFEC0'); // dad
            Add('\u0637', '\uFEC1', '\uFEC2', '\uFEC3', '\uFEC4'); // tah
            Add('\u0638', '\uFEC5', '\uFEC6', '\uFEC7', '\uFEC8'); // zah
            Add('\u0639', '\uFEC9', '\uFECA', '\uFECB', '\uFECC'); // ain
            Add('\u063A', '\uFECD', '\uFECE', '\uFECF', '\uFED0'); // ghain
            Add('\u0641', '\uFED1', '\uFED2', '\uFED3', '\uFED4'); // feh
            Add('\u0642', '\uFED5', '\uFED6', '\uFED7', '\uFED8'); // qaf
            Add('\u0643', '\uFED9', '\uFEDA', '\uFEDB', '\uFEDC'); // kaf (Arabic)
            Add('\u06A9', '\uFB8E', '\uFB8F', '\uFB90', '\uFB91'); // keheh (Persian)
            Add('\u06AF', '\uFB92', '\uFB93', '\uFB94', '\uFB95'); // gaf
            Add('\u0644', '\uFEDD', '\uFEDE', '\uFEDF', '\uFEE0'); // lam
            Add('\u0645', '\uFEE1', '\uFEE2', '\uFEE3', '\uFEE4'); // meem
            Add('\u0646', '\uFEE5', '\uFEE6', '\uFEE7', '\uFEE8'); // noon
            Add('\u0647', '\uFEE9', '\uFEEA', '\uFEEB', '\uFEEC'); // heh
            Add('\u06CC', '\uFBFC', '\uFBFD', '\uFBFE', '\uFBFF'); // Farsi yeh
            Add('\u064A', '\uFEF1', '\uFEF2', '\uFEF3', '\uFEF4'); // yeh (Arabic)
            Add('\u0626', '\uFE89', '\uFE8A', '\uFE8B', '\uFE8C'); // yeh with hamza
            Add('\u0640', '\u0640', '\u0640', '\u0640', '\u0640'); // tatweel

            // --- right-joining letters (isolated / final only) ---
            AddRight('\u0622', '\uFE81', '\uFE82'); // alef madda
            AddRight('\u0623', '\uFE83', '\uFE84'); // alef hamza above
            AddRight('\u0625', '\uFE87', '\uFE88'); // alef hamza below
            AddRight('\u0627', '\uFE8D', '\uFE8E'); // alef
            AddRight('\u0624', '\uFE85', '\uFE86'); // waw hamza
            AddRight('\u0648', '\uFEED', '\uFEEE'); // waw
            AddRight('\u0629', '\uFE93', '\uFE94'); // teh marbuta
            AddRight('\u0649', '\uFEEF', '\uFEF0'); // alef maksura
            AddRight('\u062F', '\uFEA9', '\uFEAA'); // dal
            AddRight('\u0630', '\uFEAB', '\uFEAC'); // thal
            AddRight('\u0631', '\uFEAD', '\uFEAE'); // reh
            AddRight('\u0632', '\uFEAF', '\uFEB0'); // zain
            AddRight('\u0698', '\uFB8A', '\uFB8B'); // zheh (Persian)
            AddRight('\u06C0', '\uFBA4', '\uFBA5'); // heh with yeh above

            // --- non-joining ---
            Forms['\u0621'] = new[] { '\uFE80', '\0', '\0', '\0' }; // standalone hamza

            // --- combining marks stay glued to their base letter ---
            for (char c = '\u064B'; c <= '\u0655'; c++) Marks.Add(c);
            Marks.Add('\u0670');
            for (char c = '\u06D6'; c <= '\u06DB'; c++) Marks.Add(c);
            Marks.Add('\u0304'); // combining macron (e.g., d̄)
        }

        static void Add(char c, char iso, char fin, char ini, char med)
        {
            Forms[c] = new[] { iso, fin, ini, med };
            Dual.Add(c);
        }

        static void AddRight(char c, char iso, char fin)
        {
            Forms[c] = new[] { iso, fin, '\0', '\0' };
            Right.Add(c);
        }

        // ------------------------------------------------------------------
        // Font capability probe
        // ------------------------------------------------------------------
        public static void DetectMode(Font font)
        {
            if (_modeLocked) return;
            if (font == null) { CurrentMode = Mode.FullShaping; return; }

            const string probe = "\uFE8D\uFE91\uFBFC\u0686\u06A9\u06CC";
            try { font.RequestCharactersInTexture(probe, 32, FontStyle.Normal); }
            catch { /* non-dynamic font or headless fallback */ }

            bool hasPres = HasGlyph(font, '\uFE8D') && HasGlyph(font, '\uFE91') && HasGlyph(font, '\uFBFC');
            bool hasPers = HasGlyph(font, '\u0686') && HasGlyph(font, '\u06A9') && HasGlyph(font, '\u06CC');
            CurrentMode = hasPers ? (hasPres ? Mode.FullShaping : Mode.ReorderOnly) : Mode.Off;
            _modeLocked = true;
        }

        static bool HasGlyph(Font font, char c)
        {
            try
            {
                if (font.HasCharacter(c)) return true;
                return font.GetCharacterInfo(c, out CharacterInfo info, 32) && info.advance > 0;
            }
            catch { return false; }
        }

        // ------------------------------------------------------------------
        // Public entry points
        // ------------------------------------------------------------------
        /// <summary>Convert a logical (possibly multi-line) Persian string to visually ordered LTR text.</summary>
        public static string Fix(string input)
        {
            if (string.IsNullOrEmpty(input) || CurrentMode == Mode.Off) return input;
            if (!ContainsRtl(input)) return input;

            string[] lines = input.Replace("\r\n", "\n").Split('\n');
            if (lines.Length == 1) return FixLine(lines[0]);

            var sb = new StringBuilder(input.Length + lines.Length);
            for (int i = 0; i < lines.Length; i++)
            {
                if (i > 0) sb.Append('\n');
                sb.Append(FixLine(lines[i]));
            }
            return sb.ToString();
        }

        /// <summary>Fix + optional Persian digits. UI text should always go through here.</summary>
        public static string T(string input, bool persianDigits = true)
        {
            var s = Fix(input);
            return persianDigits ? ToPersianDigits(s) : s;
        }

        public static string ToPersianDigits(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            var sb = new StringBuilder(s.Length);
            bool inTag = false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '<') { inTag = true; sb.Append(c); continue; }
                if (c == '>') { inTag = false; sb.Append(c); continue; }
                if (!inTag && c >= '0' && c <= '9') sb.Append((char)('\u06F0' + (c - '0')));
                else sb.Append(c);
            }
            return sb.ToString();
        }

        public static string ToLatinDigits(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            var sb = new StringBuilder(s.Length);
            foreach (char c in s)
            {
                if (c >= '\u06F0' && c <= '\u06F9') sb.Append((char)('0' + (c - '\u06F0')));
                else if (c >= '\u0660' && c <= '\u0669') sb.Append((char)('0' + (c - '\u0660')));
                else sb.Append(c);
            }
            return sb.ToString();
        }

        static bool ContainsRtl(string s)
        {
            for (int i = 0; i < s.Length; i++)
                if (IsRtlLetter(s[i])) return true;
            return false;
        }

        static string FixLine(string line)
        {
            if (string.IsNullOrEmpty(line)) return line;
            if (!ContainsRtl(line)) return line;
            var shaped = CurrentMode == Mode.FullShaping ? Shape(line) : line.Replace("\u200C", "");
            return ReorderLine(shaped);
        }

        // ------------------------------------------------------------------
        // Stage 1 — contextual shaping (logical order preserved)
        // ------------------------------------------------------------------
        static string Shape(string input)
        {
            var chars = input.ToCharArray();
            var sb = new StringBuilder(chars.Length);
            for (int i = 0; i < chars.Length; i++)
            {
                char c = chars[i];
                if (c == '\u200C') continue; // ZWNJ broke joining; strip so legacy Text never renders a box

                if (!Forms.TryGetValue(c, out char[] forms))
                {
                    sb.Append(c);
                    continue;
                }

                char prev = '\0';
                for (int j = i - 1; j >= 0; j--)
                {
                    if (Marks.Contains(chars[j])) continue;
                    prev = chars[j];
                    break;
                }

                int nextIdx = -1;
                char next = '\0';
                for (int j = i + 1; j < chars.Length; j++)
                {
                    if (Marks.Contains(chars[j])) continue;
                    next = chars[j];
                    nextIdx = j;
                    break;
                }

                bool joinPrev = prev != '\0' && CanConnectForward(prev) && CanReceive(c);

                // Lam-Alef ligatures
                if (c == '\u0644' && nextIdx >= 0 && TryLamAlef(next, joinPrev, out char lig))
                {
                    sb.Append(lig);
                    for (int m = i + 1; m < nextIdx; m++) sb.Append(chars[m]);
                    i = nextIdx;
                    continue;
                }

                bool joinNext = next != '\0' && CanReceive(next) && CanConnectForward(c);

                char outc;
                if (joinPrev && joinNext && forms[3] != '\0') outc = forms[3];
                else if (joinPrev && forms[1] != '\0') outc = forms[1];
                else if (joinNext && forms[2] != '\0') outc = forms[2];
                else outc = forms[0];

                sb.Append(outc);
            }
            return sb.ToString();
        }

        static bool TryLamAlef(char alef, bool joinPrev, out char ligature)
        {
            switch (alef)
            {
                case '\u0622': ligature = joinPrev ? '\uFEF6' : '\uFEF5'; return true;
                case '\u0623': ligature = joinPrev ? '\uFEF8' : '\uFEF7'; return true;
                case '\u0625': ligature = joinPrev ? '\uFEFA' : '\uFEF9'; return true;
                case '\u0627': ligature = joinPrev ? '\uFEFC' : '\uFEFB'; return true;
                default: ligature = '\0'; return false;
            }
        }

        static bool CanConnectForward(char c) => Dual.Contains(c);
        static bool CanReceive(char c) => Dual.Contains(c) || Right.Contains(c);

        // ------------------------------------------------------------------
        // Stage 2 — simplified visual reordering (RTL base direction)
        // ------------------------------------------------------------------
        enum RunKind { Rtl, Ltr, Neutral }

        struct Run
        {
            public RunKind Kind;
            public string Text;
        }

        static string ReorderLine(string s)
        {
            var runs = new List<Run>();
            var cur = new StringBuilder();
            RunKind curKind = RunKind.Neutral;
            bool hasCur = false;

            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];

                // Keep combining marks with the preceding run.
                if (Marks.Contains(c) && hasCur)
                {
                    cur.Append(c);
                    continue;
                }

                RunKind kind;
                if (IsRtlLetter(c)) kind = RunKind.Rtl;
                else if (IsLtrOrDigit(c)) kind = RunKind.Ltr;
                else kind = RunKind.Neutral;

                if (!hasCur || kind != curKind)
                {
                    if (hasCur) runs.Add(new Run { Kind = curKind, Text = cur.ToString() });
                    cur.Clear();
                    curKind = kind;
                    hasCur = true;
                }
                cur.Append(c);
            }
            if (hasCur) runs.Add(new Run { Kind = curKind, Text = cur.ToString() });

            // Merge short neutral connectors between two LTR/number runs so phrases like
            // "First-Expired-First-Out" or "12.5 / 30" stay in left-to-right order.
            var merged = new List<Run>(runs.Count);
            for (int i = 0; i < runs.Count; i++)
            {
                if (runs[i].Kind == RunKind.Neutral &&
                    merged.Count > 0 && merged[merged.Count - 1].Kind == RunKind.Ltr &&
                    i + 1 < runs.Count && runs[i + 1].Kind == RunKind.Ltr &&
                    IsLtrBridge(runs[i].Text))
                {
                    var prev = merged[merged.Count - 1];
                    prev.Text += runs[i].Text + runs[i + 1].Text;
                    merged[merged.Count - 1] = prev;
                    i++;
                }
                else
                {
                    merged.Add(runs[i]);
                }
            }

            // Emit runs in reverse order (RTL paragraph direction).
            var outSb = new StringBuilder(s.Length);
            for (int i = merged.Count - 1; i >= 0; i--)
            {
                var r = merged[i];
                if (r.Kind == RunKind.Rtl)
                    outSb.Append(ReverseKeepingMarks(r.Text));
                else if (r.Kind == RunKind.Neutral)
                    outSb.Append(ReverseAndMirrorNeutral(r.Text));
                else
                    outSb.Append(r.Text);
            }
            return outSb.ToString();
        }

        static bool IsLtrBridge(string t)
        {
            for (int i = 0; i < t.Length; i++)
            {
                char c = t[i];
                if (c == ' ' || c == '-' || c == '.' || c == ',' || c == '/' || c == ':' || c == '_' || c == '×') continue;
                return false;
            }
            return true;
        }

        static bool IsRtlLetter(char c)
        {
            if (c >= '\u0660' && c <= '\u0669') return false; // Arabic-Indic digits are LTR
            if (c >= '\u06F0' && c <= '\u06F9') return false; // Persian digits are LTR
            if (c == '\u060C' || c == '\u061F' || c == '\u061B') return false; // neutral RTL punct
            return (c >= '\u0600' && c <= '\u06FF') ||
                   (c >= '\u0750' && c <= '\u077F') ||
                   (c >= '\u08A0' && c <= '\u08FF') ||
                   (c >= '\uFB50' && c <= '\uFDFF') ||
                   (c >= '\uFE70' && c <= '\uFEFF');
        }

        static bool IsLtrOrDigit(char c)
        {
            return (c >= 'A' && c <= 'Z') ||
                   (c >= 'a' && c <= 'z') ||
                   (c >= '0' && c <= '9') ||
                   (c >= '\u0660' && c <= '\u0669') ||
                   (c >= '\u06F0' && c <= '\u06F9');
        }

        static string ReverseKeepingMarks(string s)
        {
            var units = new List<string>(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                if (Marks.Contains(s[i]) && units.Count > 0)
                    units[units.Count - 1] += s[i];
                else
                    units.Add(s[i].ToString());
            }
            var sb = new StringBuilder(s.Length);
            for (int i = units.Count - 1; i >= 0; i--) sb.Append(units[i]);
            return sb.ToString();
        }

        static string ReverseAndMirrorNeutral(string s)
        {
            var sb = new StringBuilder(s.Length);
            for (int i = s.Length - 1; i >= 0; i--)
            {
                char c = s[i];
                switch (c)
                {
                    case '(': c = ')'; break;
                    case ')': c = '('; break;
                    case '[': c = ']'; break;
                    case ']': c = '['; break;
                    case '{': c = '}'; break;
                    case '}': c = '{'; break;
                    case '«': c = '»'; break;
                    case '»': c = '«'; break;
                }
                sb.Append(c);
            }
            return sb.ToString();
        }
    }
}
