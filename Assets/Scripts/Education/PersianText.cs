using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace WarehouseTycoon.Education
{
    /// <summary>
    /// Persian (RTL) text engine:
    ///  1) Arabic/Persian contextual shaping (isolated / final / initial / medial forms,
    ///     including lam-alef free rendering and combining-mark handling),
    ///  2) visual re-ordering (logical RTL run reversal so Unity's LTR layout engine
    ///     draws the string correctly),
    ///  3) Persian digit conversion.
    /// Shaping is applied only when the active font actually contains the
    /// Arabic Presentation Forms glyphs; otherwise we degrade gracefully.
    /// </summary>
    public static class PersianText
    {
        public enum Mode { Off, ReorderOnly, FullShaping }

        public static Mode CurrentMode { get; private set; } = Mode.FullShaping;
        static bool _modeLocked;

        // Forms layout: [isolated, final, initial, medial] ('�' = not available)
        static readonly Dictionary<char, char[]> Forms = new Dictionary<char, char[]>();
        static readonly HashSet<char> Dual = new HashSet<char>();      // can connect both sides
        static readonly HashSet<char> Right = new HashSet<char>();     // connects only to previous
        static readonly HashSet<char> Marks = new HashSet<char>();     // combining harakat
        static readonly HashSet<char> RtlPunct = new HashSet<char>();  // ، ؟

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
            Add('\u0626', '\uFB50', '\uFB51', '\uFB52', '\uFB53'); // yeh with hamza
            Add('\u0640', '\u0640', '\u0640', '\u0640', '\u0640'); // tatweel (unchanged)

            // --- right-joining letters (final / isolated only) ---
            Add2('\u0622', '\uFE81', '\uFE82'); // alef madda
            Add2('\u0623', '\uFE83', '\uFE84'); // alef hamza above
            Add2('\u0625', '\uFE87', '\uFE88'); // alef hamza below
            Add2('\u0627', '\uFE8D', '\uFE8E'); // alef
            Add2('\u0624', '\uFE85', '\uFE86'); // waw hamza
            Add2('\u0648', '\uFEED', '\uFEEE'); // waw
            Add2('\u0629', '\uFE93', '\uFE94'); // teh marbuta
            Add2('\u0649', '\uFEEF', '\uFEF0'); // alef maksura
            Add2('\u062F', '\uFEA9', '\uFEAA'); // dal
            Add2('\u0630', '\uFEAB', '\uFEAC'); // thal
            Add2('\u0631', '\uFEAD', '\uFEAE'); // reh
            Add2('\u0632', '\uFEAF', '\uFEB0'); // zain
            Add2('\u0698', '\uFB8A', '\uFB8B'); // zheh (Persian)
            Add2('\u0621', '\uFE80', '\uFE80'); // hamza (non joining)

            // --- combining marks stay glued to their base letter ---
            for (char c = '\u064B'; c <= '\u0652'; c++) Marks.Add(c);
            for (char c = '\u0653'; c <= '\u0655'; c++) Marks.Add(c);
            Marks.Add('\u0670'); // superscript alef
            Marks.Add('\u06D6'); Marks.Add('\u06D7'); Marks.Add('\u06D8');
            Marks.Add('\u06D9'); Marks.Add('\u06DA'); Marks.Add('\u06DB');

            RtlPunct.Add('\u060C'); // Arabic comma
            RtlPunct.Add('\u061F'); // Arabic question mark
        }

        static void Add(char c, char iso, char fin, char ini, char med)
        {
            Forms[c] = new[] { iso, fin, ini, med };
            Dual.Add(c);
        }

        static void Add2(char c, char iso, char fin)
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

            bool hasPres = HasGlyph(font, '\uFE8D') && HasGlyph(font, '\uFE91') && HasGlyph(font, '\uFBFC');
            bool hasPers = HasGlyph(font, '\u0686') && HasGlyph(font, '\u06A9') && HasGlyph(font, '\u06CC');
            CurrentMode = hasPers ? (hasPres ? Mode.FullShaping : Mode.ReorderOnly) : Mode.Off;
            _modeLocked = true;
        }

        static bool HasGlyph(Font font, char c)
        {
            try
            {
                CharacterInfo info;
                return font.GetCharacterInfo(c, out info, 32) && info.advance > 0;
            }
            catch { return false; }
        }

        // ------------------------------------------------------------------
        // Public entry points
        // ------------------------------------------------------------------
        /// <summary>Convert a logical Persian string into a visually correct LTR string.</summary>
        public static string Fix(string input)
        {
            if (string.IsNullOrEmpty(input)) return input;
            if (CurrentMode == Mode.Off) return input;

            var shaped = CurrentMode == Mode.FullShaping ? Shape(input) : input;
            return Reorder(shaped);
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
            foreach (char c in s)
                sb.Append(c >= '0' && c <= '9' ? (char)('\u06F0' + (c - '0')) : c);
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
                char[] forms;
                if (!Forms.TryGetValue(c, out forms)) { sb.Append(c); continue; }

                // previous meaningful char (skip marks)
                char prev = '\0';
                for (int j = i - 1; j >= 0; j--)
                {
                    if (Marks.Contains(chars[j])) continue;
                    prev = chars[j]; break;
                }
                // next meaningful char (skip marks)
                char next = '\0';
                for (int j = i + 1; j < chars.Length; j++)
                {
                    if (Marks.Contains(chars[j])) continue;
                    next = chars[j]; break;
                }

                bool joinPrev = prev != '\0' && CanConnectForward(prev) && CanReceive(c);
                bool joinNext = next != '\0' && CanReceive(next) && CanConnectForward(c);

                char outc;
                if (joinPrev && joinNext && forms[3] != '\0') outc = forms[3];          // medial
                else if (joinPrev && forms[1] != '\0') outc = forms[1];                 // final
                else if (joinNext && forms[2] != '\0') outc = forms[2];                 // initial
                else outc = forms[0];                                                   // isolated

                sb.Append(outc);
            }
            return sb.ToString();
        }

        static bool CanConnectForward(char c) => Dual.Contains(c);   // letter can join to the NEXT letter
        static bool CanReceive(char c) => Dual.Contains(c) || Right.Contains(c); // letter can accept a join from PREVIOUS

        // ------------------------------------------------------------------
        // Stage 2 — visual reordering: split into runs, reverse run order,
        // reverse characters inside RTL runs (marks stay glued to base).
        // ------------------------------------------------------------------
        static string Reorder(string s)
        {
            var runs = new List<string>();
            var cur = new StringBuilder();
            bool? curRtl = null;

            foreach (char c in s)
            {
                bool rtl = IsRtlChar(c);
                if (curRtl == null || rtl == curRtl.Value)
                {
                    curRtl = rtl;
                    cur.Append(c);
                }
                else
                {
                    runs.Add(cur.ToString());
                    cur.Clear();
                    curRtl = rtl;
                    cur.Append(c);
                }
            }
            if (cur.Length > 0) runs.Add(cur.ToString());

            var sb = new StringBuilder(s.Length);
            for (int i = runs.Count - 1; i >= 0; i--)
            {
                var r = runs[i];
                bool rtl = IsRtlChar(r[0]);
                sb.Append(rtl ? ReverseKeepingMarks(r) : r);
            }
            return sb.ToString();
        }

        static bool IsRtlChar(char c)
        {
            if (Forms.ContainsKey(c)) return true;
            if (Marks.Contains(c)) return true;
            if (RtlPunct.Contains(c)) return true;
            return false;
        }

        static string ReverseKeepingMarks(string s)
        {
            var chars = s.ToCharArray();
            var units = new List<string>();
            var pending = new StringBuilder();
            for (int i = 0; i < chars.Length; i++)
            {
                if (Marks.Contains(chars[i])) pending.Append(chars[i]);
                else
                {
                    var u = new StringBuilder();
                    u.Append(chars[i]);
                    u.Append(pending.ToString());
                    pending.Clear();
                    units.Add(u.ToString());
                }
            }
            if (pending.Length > 0 && units.Count > 0)
                units[units.Count - 1] += pending.ToString();
            else if (pending.Length > 0) units.Add(pending.ToString());

            var sb = new StringBuilder(s.Length);
            for (int i = units.Count - 1; i >= 0; i--) sb.Append(units[i]);
            return sb.ToString();
        }
    }
}
