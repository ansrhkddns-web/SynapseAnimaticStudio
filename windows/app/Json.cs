using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace SynapseAnimaticStudio
{
    /// JSON value. Missing keys read as Null, so nothing has to be checked on the way down.
    public sealed class J : IEnumerable<J>
    {
        public readonly object V; public static readonly J Null = new J(null);
        public J(object v) { V = v; }
        public static J Obj(params object[] kv) { var d = new Dictionary<string, J>(); for (int i = 0; i + 1 < kv.Length; i += 2) d[(string)kv[i]] = Of(kv[i + 1]); return new J(d); }
        public static J Arr(IEnumerable<object> a) => new J(a.Select(Of).ToList());
        public static J List(params object[] a) => new J(a.Select(Of).ToList());
        public static J Of(object v) => v is J j ? j : v == null || v is string || v is bool || v is double ? new J(v) : v is int i ? new J((double)i) : v is long l ? new J((double)l) : v is float f ? new J((double)f) : v is IDictionary<string, J> d ? new J(new Dictionary<string, J>(d)) : v is IEnumerable e ? new J(e.Cast<object>().Select(Of).ToList()) : throw new ArgumentException(v.GetType().Name);
        public bool Is => V != null; public bool True => V is bool b && b; public Dictionary<string, J> Map => V as Dictionary<string, J>; public List<J> Items => V as List<J>;
        public J this[string k] => V is Dictionary<string, J> d && d.TryGetValue(k, out var v) ? v : Null;
        public J this[int i] => V is List<J> a && i >= 0 && i < a.Count ? a[i] : Null;
        public double Num(double d = 0) => V is double n ? n : d; public int Int(int d = 0) => V is double n ? (int)Math.Round(n) : d; public double? Maybe => V as double?;
        public string Str(string d = "") => V as string ?? d; public int Count => Items?.Count ?? Map?.Count ?? 0;
        public J With(string k, object v) { var d = Map == null ? new Dictionary<string, J>() : new Dictionary<string, J>(Map); d[k] = Of(v); return new J(d); }
        public J Without(params string[] ks) { var d = new Dictionary<string, J>(Map); foreach (var k in ks) d.Remove(k); return new J(d); }
        public IEnumerator<J> GetEnumerator() => (Items ?? new List<J>()).GetEnumerator(); IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        public override string ToString() { var b = new StringBuilder(); Write(b); return b.ToString(); }

        void Write(StringBuilder b)
        {
            switch (V)
            {
                case null: b.Append("null"); break;
                case bool t: b.Append(t ? "true" : "false"); break;
                case double n: b.Append(double.IsNaN(n) || double.IsInfinity(n) ? "null" : n == Math.Floor(n) && Math.Abs(n) < 1e15 ? ((long)n).ToString(CultureInfo.InvariantCulture) : n.ToString("R", CultureInfo.InvariantCulture)); break;
                case string s: Quote(b, s); break;
                case List<J> a: b.Append('['); for (int i = 0; i < a.Count; i++) { if (i > 0) b.Append(','); a[i].Write(b); } b.Append(']'); break;
                case Dictionary<string, J> d: b.Append('{'); bool first = true; foreach (var kv in d) { if (!first) b.Append(','); first = false; Quote(b, kv.Key); b.Append(':'); kv.Value.Write(b); } b.Append('}'); break;
            }
        }
        static void Quote(StringBuilder b, string s) { b.Append('"'); foreach (char c in s) if (c == '"' || c == '\\') b.Append('\\').Append(c); else if (c < 32) b.Append("\\u").Append(((int)c).ToString("x4")); else b.Append(c); b.Append('"'); }

        public static J Parse(string s) { int i = 0; var v = Read(s, ref i); Skip(s, ref i); if (i != s.Length) throw new FormatException("JSON"); return v; }
        static void Skip(string s, ref int i) { while (i < s.Length && (s[i] == ' ' || s[i] == '\n' || s[i] == '\r' || s[i] == '\t' || s[i] == '\uFEFF')) i++; }
        static J Read(string s, ref int i)
        {
            Skip(s, ref i); if (i >= s.Length) throw new FormatException("JSON"); char c = s[i];
            if (c == '{') { var d = new Dictionary<string, J>(); i++; Skip(s, ref i); if (s[i] == '}') { i++; return new J(d); } for (; ; ) { Skip(s, ref i); var k = Text(s, ref i); Skip(s, ref i); if (s[i++] != ':') throw new FormatException("JSON"); d[k] = Read(s, ref i); Skip(s, ref i); if (s[i] == ',') { i++; continue; } if (s[i++] == '}') return new J(d); throw new FormatException("JSON"); } }
            if (c == '[') { var a = new List<J>(); i++; Skip(s, ref i); if (s[i] == ']') { i++; return new J(a); } for (; ; ) { a.Add(Read(s, ref i)); Skip(s, ref i); if (s[i] == ',') { i++; continue; } if (s[i++] == ']') return new J(a); throw new FormatException("JSON"); } }
            if (c == '"') return new J(Text(s, ref i));
            if (string.CompareOrdinal(s, i, "true", 0, 4) == 0) { i += 4; return new J(true); } if (string.CompareOrdinal(s, i, "false", 0, 5) == 0) { i += 5; return new J(false); } if (string.CompareOrdinal(s, i, "null", 0, 4) == 0) { i += 4; return Null; }
            int at = i; while (i < s.Length && "+-.eE0123456789".IndexOf(s[i]) >= 0) i++; return new J(double.Parse(s.Substring(at, i - at), NumberStyles.Float, CultureInfo.InvariantCulture));
        }
        static string Text(string s, ref int i)
        {
            if (s[i] != '"') throw new FormatException("JSON"); int e = i + 1; while (s[e] != '"' && s[e] != '\\') e++; if (s[e] == '"') { var r = s.Substring(i + 1, e - i - 1); i = e + 1; return r; }
            var b = new StringBuilder(s, i + 1, e - i - 1, Math.Max(16, e - i)); i = e;
            for (; ; ) { char c = s[i++]; if (c == '"') return b.ToString(); if (c != '\\') { b.Append(c); continue; } c = s[i++]; switch (c) { case 'n': b.Append('\n'); break; case 't': b.Append('\t'); break; case 'r': b.Append('\r'); break; case 'b': b.Append('\b'); break; case 'f': b.Append('\f'); break; case 'u': b.Append((char)Convert.ToInt32(s.Substring(i, 4), 16)); i += 4; break; default: b.Append(c); break; } }
        }
    }
}
