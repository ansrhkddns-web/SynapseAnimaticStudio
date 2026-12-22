using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace SynapseAnimaticStudio
{
    /// Screen texts. Korean in the source, English from the same table as the web editor (plugin/studio/ui/i18n.js).
    public static class L
    {
        static readonly Dictionary<string, string> en = new Dictionary<string, string>(); static readonly List<(Regex R, string T)> ko = new List<(Regex, string)>(); public static string Lang = "ko";
        public static void Load(string file, string lang)
        {
            Lang = lang; ko.Clear(); if (!File.Exists(file)) return; var s = File.ReadAllText(file); int a = s.IndexOf("EN = {") + 5, b = s.IndexOf("\n};", a); foreach (var kv in J.Parse(s.Substring(a, b + 2 - a)).Map) en[kv.Key] = kv.Value.Str();
            foreach (Match m in Regex.Matches(s, @"\[/((?:[^/\\]|\\.)+)/(\w*), ""((?:[^""\\]|\\.)*)""\]")) ko.Add((new Regex(m.Groups[1].Value, (m.Groups[2].Value.Contains("i") ? RegexOptions.IgnoreCase : 0) | (m.Groups[2].Value.Contains("s") ? RegexOptions.Singleline : 0)), m.Groups[3].Value));
        }
        public static string T(string s, params object[] a) { if (Lang != "ko" && en.TryGetValue(s, out var e)) s = e; for (int i = 0; i < a.Length; i++) s = s.Replace("{" + i + "}", Convert.ToString(a[i])); return s; }
        /// Messages of the core are English because Claude reads them too
        public static string Err(string m) { if (Lang == "ko") foreach (var (r, t) in ko) { var x = r.Match(m); if (x.Success) { var o = t; for (int i = 1; i < x.Groups.Count; i++) o = o.Replace("$" + i, x.Groups[i].Value); return o; } } return Regex.Replace(m, @"^Operation \d+ \(\w+\): ", ""); }
        public static string Ago(DateTime utc) { int m = (int)(DateTime.UtcNow - utc).TotalMinutes; return m < 1 ? T("방금 전") : m < 60 ? T("{0}분 전", m) : m < 1440 ? T("{0}시간 전", m / 60) : T("{0}일 전", m / 1440); }
    }
}
