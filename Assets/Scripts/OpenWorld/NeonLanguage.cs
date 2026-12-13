using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

// Game language. German is the source text everywhere; English comes from
// StreamingAssets/Lang/en.tsv (German<TAB>English, "{}" = any text, "{0}" in the
// English side = the first hole). The GUI proxy in NeonLanguageGui.cs routes every
// IMGUI text through T(), so callers keep writing German literals.
public static class NeonLanguage
{
    private const string PrefKey = "NeonDistrict.Language";
    private static bool? english;
    private static Dictionary<string, string> exact, upper;
    private static List<(Regex re, string en)> templates;
    private static List<(string de, string en)> fragments;
    private static readonly Dictionary<string, string> cache = new Dictionary<string, string>(StringComparer.Ordinal);
    private static readonly Dictionary<string, int> shapeTemplate = new Dictionary<string, int>(StringComparer.Ordinal);
    private static HashSet<string> missing;
    private static string capturePath;

    public static bool English
    {
        get
        {
            if (english == null)
            {
                string arg = Argument("-neon-lang");
                english = arg != null ? arg == "en" : PlayerPrefs.GetString(PrefKey, "de") == "en";
                capturePath = Argument("-neon-lang-capture");
            }
            return english.Value;
        }
        set
        {
            english = value;
            if (Argument("-neon-lang") == null) { PlayerPrefs.SetString(PrefKey, value ? "en" : "de"); PlayerPrefs.Save(); }
            cache.Clear();
        }
    }

    // Shown in both languages so a player who cannot read the current one still finds it.
    public static string MenuLabel => English ? "Language / Sprache:  English" : "Sprache / Language:  Deutsch";

    public static string T(string s)
    {
        if (s == null || s.Length < 2 || !English) return s;
        if (cache.TryGetValue(s, out string done)) return done;
        Load();
        string result = Translate(s, 0) ?? s;
        if (cache.Count > 8000) { cache.Clear(); shapeTemplate.Clear(); }
        cache[s] = result;
        if (capturePath != null && ReferenceEquals(result, s) && HasWord(s)) Capture(s);
        return result;
    }

    public static GUIContent T(GUIContent c)
    {
        if (c == null || !English || string.IsNullOrEmpty(c.text)) return c;
        string t = T(c.text);
        return ReferenceEquals(t, c.text) ? c : new GUIContent(t, c.image, c.tooltip);
    }

    private static string Translate(string s, int depth)
    {
        if (exact.TryGetValue(s, out string en)) return en;
        string core = s.Trim();
        if (core.Length == 0) return null;
        if (core.Length != s.Length)
        {
            string inner = Translate(core, depth);
            if (inner == null) return null;
            int lead = s.IndexOf(core, StringComparison.Ordinal);
            return s.Substring(0, lead) + inner + s.Substring(lead + core.Length);
        }
        if (s.IndexOf('\n') >= 0)
        {
            string[] lines = s.Split('\n');
            bool any = false;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Length > 1 ? Translate(lines[i], depth) : null;
                if (line != null) { lines[i] = line; any = true; }
            }
            return any ? string.Join("\n", lines) : null;
        }
        if (IsUpper(s) && upper.TryGetValue(s, out en)) return en;
        if (depth > 1) return null;
        return MatchTemplate(s, depth) ?? (depth == 0 ? ReplaceFragments(s) : null);
    }

    // Last resort for text glued together in code ("Hebebühne mit " + key + " absenken"):
    // swap the known pieces. Word order may stay German-like, but the words are English.
    private static string ReplaceFragments(string s)
    {
        string result = s;
        foreach (var f in fragments)
            if (result.IndexOf(f.de, StringComparison.Ordinal) >= 0) result = result.Replace(f.de, f.en);
        return ReferenceEquals(result, s) || result == s ? null : result;
    }

    private static string MatchTemplate(string s, int depth)
    {
        // Counters change every frame; remember which template fits each digit shape.
        string shape = Regex.Replace(s, "[0-9]", "0");
        if (!shapeTemplate.TryGetValue(shape, out int index))
        {
            index = -1;
            for (int i = 0; i < templates.Count && index < 0; i++) if (templates[i].re.IsMatch(s)) index = i;
            shapeTemplate[shape] = index;
        }
        if (index < 0) return null;
        Match m = templates[index].re.Match(s);
        if (!m.Success) return null;
        string result = templates[index].en;
        for (int g = 1; g < m.Groups.Count; g++)
        {
            string hole = m.Groups[g].Value;
            string translated = hole.Length > 1 ? Translate(hole, depth + 1) : null;
            result = result.Replace("{" + (g - 1) + "}", translated ?? hole);
        }
        return result;
    }

    private static void Load()
    {
        if (exact != null) return;
        exact = new Dictionary<string, string>(StringComparer.Ordinal);
        upper = new Dictionary<string, string>(StringComparer.Ordinal);
        templates = new List<(Regex, string)>();
        fragments = new List<(string, string)>();
        string path = Path.Combine(Application.streamingAssetsPath, "Lang", "en.tsv");
        if (!File.Exists(path)) { Debug.LogWarning("[NeonLanguage] missing " + path); return; }
        foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
        {
            if (raw.Length == 0 || raw[0] == '#') continue;
            int tab = raw.IndexOf('\t');
            if (tab <= 0 || tab == raw.Length - 1) continue;
            string de = Unescape(raw.Substring(0, tab)), en = Unescape(raw.Substring(tab + 1));
            if (de[0] == '~')
            {
                // "~" marks a piece of a longer text; spaces around it are part of the key.
                de = de.Substring(1);
                if (de.Trim().Length >= 4) fragments.Add((de, en));
                de = de.Trim(); en = en.Trim();
                if (de.Length < 2 || exact.ContainsKey(de)) continue;
            }
            if (de.Contains("{}"))
            {
                if (!HasWord(de.Replace("{}", ""))) continue; // a template of holes alone would match any text
                string[] parts = de.Split(new[] { "{}" }, StringSplitOptions.None);
                var pattern = new StringBuilder("^");
                for (int i = 0; i < parts.Length; i++) { if (i > 0) pattern.Append("(.+?)"); pattern.Append(Regex.Escape(parts[i])); }
                int n = 0;
                en = Regex.Replace(en, @"\{\}", _ => "{" + n++ + "}");
                templates.Add((new Regex(pattern.Append('$').ToString(), RegexOptions.Singleline | RegexOptions.CultureInvariant), en));
            }
            else
            {
                exact[de] = en;
                upper[de.ToUpperInvariant()] = en.ToUpperInvariant();
            }
        }
        // Longer literal text first, so "{} Credits gewonnen" beats "{} Credits".
        templates.Sort((a, b) => Literal(b.re).CompareTo(Literal(a.re)));
        fragments.Sort((a, b) => b.de.Length.CompareTo(a.de.Length));
    }

    private static int Literal(Regex re) => re.ToString().Replace("(.+?)", "").Length;
    private static string Unescape(string s) => s.Replace("\\n", "\n").Replace("\\t", "\t");
    private static bool IsUpper(string s) { foreach (char c in s) if (char.IsLower(c)) return false; return true; }
    private static bool HasWord(string s) { int run = 0; foreach (char c in s) { run = char.IsLetter(c) ? run + 1 : 0; if (run >= 3) return true; } return false; }

    private static void Capture(string s)
    {
        if (missing == null)
        {
            missing = new HashSet<string>(StringComparer.Ordinal);
            if (File.Exists(capturePath)) foreach (string line in File.ReadAllLines(capturePath, Encoding.UTF8)) missing.Add(line);
        }
        string line2 = Regex.Replace(s, "[0-9]+", "#").Replace("\n", "\\n");
        if (missing.Add(line2)) File.AppendAllText(capturePath, line2 + "\n", Encoding.UTF8);
    }

    private static string Argument(string name)
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++) if (args[i] == name) return args[i + 1];
        return null;
    }
}
