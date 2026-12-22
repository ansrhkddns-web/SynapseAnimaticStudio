using System;
using System.Collections.Generic;
using System.Linq;

namespace SynapseAnimaticStudio
{
    /// Reading side of plugin/studio/core/model.js. Changes are made only by the server, so the rules exist once.
    /// windows/tools/parity.mjs compares every function here with the JavaScript one.
    public class Clip
    {
        public string Id; public J D; public string Track, Media, Pace, Blend, Fit, Label, Note, Words, Prompt, Color; public int Start, Dur, FadeIn, FadeOut; public double In, Span; public bool Reverse, Disabled, Silent; public Dictionary<string, double> Props; public Dictionary<string, Key[]> Keys; public TextStyle Text; public string Trans; public int TransDur; public string[] Takes;
        public struct Key { public int F; public double V; public string E; }
        public int End => Start + Dur; public double Speed => Span / Dur;
        public Clip() { }
        public Clip(string id, J d)
        {
            Id = id; D = d; Track = d["track"].Str(); Media = d["media"].V as string; Pace = d["pace"].V as string; Blend = d["blend"].Str("normal"); Fit = d["fit"].Str(); Label = d["label"].Str(); Note = d["note"].Str(); Words = d["words"].Str(); Prompt = d["prompt"].Str(); Color = d["color"].V as string;
            Start = d["start"].Int(); Dur = Math.Max(1, d["dur"].Int(1)); FadeIn = d["fadeIn"].Int(); FadeOut = d["fadeOut"].Int(); In = d["in"].Num(); Span = d["span"].Num(Dur); Reverse = d["reverse"].True; Disabled = d["disabled"].True; Silent = d["sound"].V is bool b && !b;
            if (d["props"].Map != null) Props = d["props"].Map.Where(x => x.Value.V is double).ToDictionary(x => x.Key, x => x.Value.Num()); if (d["keys"].Map != null) Keys = d["keys"].Map.ToDictionary(x => x.Key, x => x.Value.Select(k => new Key { F = k[0].Int(), V = k[1].Num(), E = k[2].Str("linear") }).ToArray());
            if (d["text"].Map != null) Text = new TextStyle(d["text"]); if (d["transition"].Map != null) { Trans = d["transition"]["type"].Str(); TransDur = d["transition"]["dur"].Int(12); } Takes = d["takes"].Select(x => x.Str()).ToArray();
        }
        public Clip Copy() => (Clip)MemberwiseClone();
    }
    public class TextStyle
    {
        public string Text, Font, Color, Align, BoxColor, StrokeColor, Anim; public double Size, Weight, Box, Stroke, Shadow, Track, Line; public string Sig;
        public TextStyle(J d) { Text = d["text"].Str(); Font = d["font"].Str("Wanted Sans Variable"); Color = d["color"].Str("#ffffff"); Align = d["align"].Str("center"); BoxColor = d["boxColor"].Str("#000000"); StrokeColor = d["strokeColor"].Str("#000000"); Anim = d["anim"].Str("none"); Size = d["size"].Num(6); Weight = d["weight"].Num(700); Box = d["box"].Num(); Stroke = d["stroke"].Num(); Shadow = d["shadow"].Num(40); Track = d["track"].Num(); Line = d["line"].Num(1.3); Sig = d.ToString(); }
    }
    public class Media { public string Id, Name, Path, Kind, Ver, Added; public double Duration, Fps; public int W, H; public bool HasAudio, Alpha; public J D; public bool Sound => Kind == "audio" || HasAudio; public Media(string id, J d) { Id = id; D = d; Name = d["name"].Str(); Path = d["path"].Str(); Kind = d["kind"].Str(); Added = d["added"].Str(); Duration = d["duration"].Num(); Fps = d["fps"].Num(24); W = d["width"].Int(); H = d["height"].Int(); HasAudio = d["hasAudio"].True; Alpha = d["alpha"].True; Ver = Path + "|" + d["size"] + "|" + d["mtime"]; } }
    public class Track { public string Id, Name, Kind; public double Order, Gain; public bool Muted, Solo, Hidden, Locked; public int Height; public J D; public Track(string id, J d) { Id = id; D = d; Name = d["name"].Str(id); Kind = d["kind"].Str(); Order = d["order"].Num(); Gain = d["gain"].Num(); Muted = d["muted"].True; Solo = d["solo"].True; Hidden = d["hidden"].True; Locked = d["locked"].True; Height = d["height"].Int(); } }
    public class Marker { public string Id, Label, Kind, Color; public int At; public Marker(string id, J d) { Id = id; At = d["at"].Int(); Label = d["label"].Str(); Kind = d["kind"].Str(); Color = d["color"].V as string; } }
    public class Request { public string Id, Text, State; public string[] Clips, Tags; public double PinX, PinY; public bool Pin; public int? At; public List<(string By, string Text)> Thread; public J D; public Request(string id, J d) { Id = id; D = d; Text = d["text"].Str(); State = d["state"].Str("open"); Clips = d["clips"].Select(x => x.Str()).ToArray(); Tags = d["tags"].Select(x => x.Str()).ToArray(); Pin = d["pin"].Map != null; PinX = d["pin"]["x"].Num(); PinY = d["pin"]["y"].Num(); At = d["at"].V is double a ? (int)a : (int?)null; Thread = d["thread"].Select(x => (x["by"].Str(), x["text"].Str())).ToList(); } }
    public class Layer { public Clip C; public int K; public string Trans; public double U; public Clip From; public int FromK; }

    public class Project
    {
        public string Name; public int Rev, W, H, Rate; public double Fps; public string Bg; public J Settings;
        public Dictionary<string, Media> Media; public Dictionary<string, Track> Tracks; public Dictionary<string, Clip> Clips; public Dictionary<string, Marker> Markers; public Dictionary<string, Request> Requests;
        Dictionary<string, List<Clip>> lanes; List<Track> pics, sounds; int length = -1;
        static Dictionary<string, T> All<T>(J d, Func<string, J, T> f) => d.Map?.ToDictionary(x => x.Key, x => f(x.Key, x.Value)) ?? new Dictionary<string, T>();
        public Project(J d) { Name = d["name"].Str(); Rev = d["rev"].Int(); Set(d["settings"]); Media = All(d["media"], (i, x) => new Media(i, x)); Tracks = All(d["tracks"], (i, x) => new Track(i, x)); Clips = All(d["clips"], (i, x) => new Clip(i, x)); Markers = All(d["markers"], (i, x) => new Marker(i, x)); Requests = All(d["requests"], (i, x) => new Request(i, x)); }
        Project() { }
        void Set(J s) { Settings = s; W = s["width"].Int(1920); H = s["height"].Int(1080); Fps = s["fps"].Num(24); Rate = s["sampleRate"].Int(48000); Bg = s["background"].Str("#000000"); }
        static Dictionary<string, T> Dup<T>(Dictionary<string, T> d) => new Dictionary<string, T>(d);
        public Project Clone() => new Project { Name = Name, Rev = Rev, Settings = Settings, W = W, H = H, Rate = Rate, Fps = Fps, Bg = Bg, Media = Dup(Media), Tracks = Dup(Tracks), Clips = Dup(Clips), Markers = Dup(Markers), Requests = Dup(Requests) };
        /// The project after a difference from the server: { "clips/id": new value or null }
        public Project Patched(J diff)
        {
            var p = Clone(); foreach (var kv in diff.Map) { var a = kv.Key.Split(new[] { '/' }, 2); var v = kv.Value; if (a.Length == 1) { if (a[0] == "name") p.Name = v.Str(); else p.Set(v); continue; } string id = a[1]; switch (a[0]) { case "media": Put(p.Media, id, v, () => new Media(id, v)); break; case "tracks": Put(p.Tracks, id, v, () => new Track(id, v)); break; case "clips": Put(p.Clips, id, v, () => new Clip(id, v)); break; case "markers": Put(p.Markers, id, v, () => new Marker(id, v)); break; case "requests": Put(p.Requests, id, v, () => new Request(id, v)); break; } }
            return p;
        }
        static void Put<T>(Dictionary<string, T> d, string id, J v, Func<T> f) { if (v.Is) d[id] = f(); else d.Remove(id); }

        public List<Clip> On(string track) { var l = lanes; if (l == null) { l = new Dictionary<string, List<Clip>>(); foreach (var g in Clips.Values.GroupBy(c => c.Track)) l[g.Key] = g.OrderBy(c => c.Start).ToList(); lanes = l; } return l.TryGetValue(track, out var r) ? r : None; }
        static readonly List<Clip> None = new List<Clip>();
        public List<Track> Pictures => pics ?? (pics = Tracks.Values.Where(t => t.Kind != "audio").OrderBy(t => t.Order).ToList());
        public List<Track> Sounds => sounds ?? (sounds = Tracks.Values.Where(t => t.Kind == "audio").OrderBy(t => t.Order).ToList());
        public int Length { get { if (length < 0) length = Clips.Count == 0 ? 0 : Clips.Values.Max(c => c.End); return length; } }
        public double Frames(string media) => !Media.TryGetValue(media ?? "", out var m) ? 0 : m.Kind == "image" ? double.PositiveInfinity : m.Duration * Fps;
        public Media MediaOf(Clip c) => c?.Media != null && Media.TryGetValue(c.Media, out var m) ? m : null;
        /// What to draw at a frame, bottom to top
        public List<Layer> Layers(int frame)
        {
            var o = new List<Layer>(); foreach (var t in Pictures)
            {
                if (t.Hidden) continue; var L = On(t.Id); int i = Find(L, frame); if (i < 0) continue; var c = L[i]; var l = new Layer { C = c, K = frame - c.Start };
                if (c.Trans != null && l.K < c.TransDur) { l.Trans = c.Trans; l.U = (l.K + 1.0) / (c.TransDur + 1); if (i > 0 && L[i - 1].End == c.Start) { l.From = L[i - 1]; l.FromK = frame - L[i - 1].Start; } }
                o.Add(l);
            }
            return o;
        }
        public static int Find(List<Clip> L, int f) { int a = 0, b = L.Count - 1; while (a <= b) { int m = (a + b) / 2; if (f < L[m].Start) b = m - 1; else if (f >= L[m].End) a = m + 1; else return m; } return -1; }
        public IEnumerable<Clip> Audible() { bool solo = Tracks.Values.Any(t => t.Solo); return Clips.Values.Where(c => Tracks.TryGetValue(c.Track, out var t) && MediaOf(c) is Media m && !c.Silent && m.Sound && !(solo ? !t.Solo : t.Muted)); }
    }

    public static class M
    {
        public static readonly Dictionary<string, double[]> Props = new Dictionary<string, double[]> { ["x"] = new[] { 0d, -400, 400 }, ["y"] = new[] { 0d, -400, 400 }, ["scale"] = new[] { 100d, 1, 2000 }, ["rot"] = new[] { 0d, -3600, 3600 }, ["opacity"] = new[] { 100d, 0, 100 }, ["cropL"] = new[] { 0d, 0, 100 }, ["cropR"] = new[] { 0d, 0, 100 }, ["cropT"] = new[] { 0d, 0, 100 }, ["cropB"] = new[] { 0d, 0, 100 }, ["exposure"] = new[] { 0d, -4, 4 }, ["contrast"] = new[] { 0d, -100, 100 }, ["sat"] = new[] { 100d, 0, 300 }, ["temp"] = new[] { 0d, -100, 100 }, ["tint"] = new[] { 0d, -100, 100 }, ["shadows"] = new[] { 0d, -100, 100 }, ["highlights"] = new[] { 0d, -100, 100 }, ["vignette"] = new[] { 0d, 0, 100 }, ["grain"] = new[] { 0d, 0, 100 }, ["blur"] = new[] { 0d, 0, 100 }, ["gain"] = new[] { 0d, -60, 24 }, ["pan"] = new[] { 0d, -100, 100 } };
        public static readonly string[] Transitions = { "dissolve", "dip", "flash", "wipe", "slide", "zoom", "blur" }, Blends = { "normal", "add", "screen", "multiply", "overlay" }, Paces = { "even", "accel", "decel", "burst" }, Eases = { "linear", "in", "out", "inout", "hold" }, Anims = { "none", "fade", "rise", "type", "words", "pop" };
        static readonly Dictionary<string, double[]> curves = new Dictionary<string, double[]>();
        static double Rate(string p, double u) => p == "accel" ? 0.9 + 1.9 * Math.Pow(u, 2.2) : p == "decel" ? 0.9 + 1.9 * Math.Pow(1 - u, 2.2) : 0.85 + 1.9 * Math.Exp(-Math.Pow((u - 0.48) / 0.17, 2));
        public static double[] PaceCurve(int n, string pace)
        {
            if (pace != "accel" && pace != "decel" && pace != "burst") return null; string key = n + pace; lock (curves) { if (curves.TryGetValue(key, out var c)) return c; c = new double[n + 1]; for (int i = 0; i < n; i++) c[i + 1] = c[i] + Rate(pace, (i + 0.5) / n); double t = c[n] == 0 ? 1 : c[n]; for (int i = 1; i <= n; i++) c[i] /= t; c[n] = 1; if (curves.Count > 400) curves.Clear(); curves[key] = c; return c; }
        }
        public static double SourceFrame(Clip c, double k)
        {
            int n = c.Dur; double u; var v = PaceCurve(n, c.Pace); if (v == null) u = k / n; else if (k <= 0) u = k * v[1]; else if (k >= n) u = 1 + (k - n) * (1 - v[n - 1]); else { int i = (int)Math.Floor(k); u = v[i] + (v[i + 1] - v[i]) * (k - i); }
            return c.Reverse ? c.In + c.Span * (1 - u) - c.Span / n : c.In + c.Span * u;
        }
        static double Ease(string e, double u) => e == "in" ? u * u * u : e == "out" ? 1 - Math.Pow(1 - u, 3) : e == "inout" ? (u < 0.5 ? 4 * u * u * u : 1 - Math.Pow(-2 * u + 2, 3) / 2) : e == "hold" ? 0 : u;
        public static double Prop(Clip c, string name, double k)
        {
            if (c.Keys == null || !c.Keys.TryGetValue(name, out var L) || L.Length == 0) return c.Props != null && c.Props.TryGetValue(name, out var v) ? v : Props[name][0];
            if (k <= L[0].F) return L[0].V; for (int i = 1; i < L.Length; i++) if (k < L[i].F) return L[i - 1].V + (L[i].V - L[i - 1].V) * Ease(L[i - 1].E, (k - L[i - 1].F) / (L[i].F - L[i - 1].F)); return L[L.Length - 1].V;
        }
        public static string Timecode(double f, double fps) { long n = (long)Math.Max(0, Math.Floor(f + 0.5)), r = (long)Math.Floor(fps + 0.5), s = n / r; return $"{s / 3600:00}:{s / 60 % 60:00}:{s % 60:00}:{n % r:00}"; }
        public static string Short(double f, double fps) { var t = Timecode(f, fps); return t.StartsWith("00:") ? t.Substring(3) : t; }
        public static int? ParseTimecode(string s, double fps)
        {
            s = s.Trim(); var iv = System.Globalization.CultureInfo.InvariantCulture; if (s.Length > 0 && s.All(char.IsDigit)) return int.TryParse(s, out var q) ? q : (int?)null; if (s.EndsWith("s") && double.TryParse(s.TrimEnd('s'), System.Globalization.NumberStyles.Float, iv, out var sec)) return (int)Math.Round(sec * fps);
            double t = 0; var a = s.Split(':', ';'); if (a.Length < 2) return null; double f = 0; for (int i = 0; i < a.Length; i++) { if (!double.TryParse(a[i], System.Globalization.NumberStyles.Float, iv, out var n)) return null; if (i == a.Length - 1) f = n; else t = t * 60 + n; } return (int)Math.Round(t * Math.Round(fps) + f);
        }
    }
}
