using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SynapseAnimaticStudio
{
    static unsafe class Native
    {
        const string D = "sas_engine.dll"; const CharSet U = CharSet.Unicode;
        [StructLayout(LayoutKind.Sequential)] public struct VidInfo { public int W, H; public double Fps, Duration; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] public struct Text { [MarshalAs(UnmanagedType.LPWStr)] public string S; [MarshalAs(UnmanagedType.LPWStr)] public string Font; public float Size, Weight; public uint Color, BoxColor, StrokeColor; public int Align, Anim; public float Box, Stroke, Shadow, Track, Line; }
        [DllImport(D, CharSet = U, CallingConvention = CallingConvention.Cdecl)] public static extern int sas_init(int software, string font);
        [DllImport(D, CallingConvention = CallingConvention.Cdecl)] static extern int sas_error(byte[] o, int n);
        [DllImport(D, CharSet = U, CallingConvention = CallingConvention.Cdecl)] public static extern int sas_card(StringBuilder o, int n);
        [DllImport(D, CallingConvention = CallingConvention.Cdecl)] public static extern int sas_lost();
        [DllImport(D, CallingConvention = CallingConvention.Cdecl)] public static extern void tex_ref(IntPtr t);
        [DllImport(D, CallingConvention = CallingConvention.Cdecl)] public static extern void tex_release(IntPtr t);
        [DllImport(D, CallingConvention = CallingConvention.Cdecl)] public static extern void tex_size(IntPtr t, out int w, out int h);
        [DllImport(D, CharSet = U, CallingConvention = CallingConvention.Cdecl)] public static extern IntPtr img_open(string path);
        [DllImport(D, CharSet = U, CallingConvention = CallingConvention.Cdecl)] public static extern IntPtr vid_open(string path, int stack, out VidInfo i);
        [DllImport(D, CallingConvention = CallingConvention.Cdecl)] public static extern IntPtr vid_at(IntPtr v, double s);
        [DllImport(D, CallingConvention = CallingConvention.Cdecl)] public static extern void vid_close(IntPtr v);
        [DllImport(D, CharSet = U, CallingConvention = CallingConvention.Cdecl)] public static extern IntPtr aud_open(string path, out int rate);
        [DllImport(D, CallingConvention = CallingConvention.Cdecl)] public static extern int aud_read(IntPtr a, long from, int n, [Out] float[] l, [Out] float[] r);
        [DllImport(D, CallingConvention = CallingConvention.Cdecl)] public static extern void aud_close(IntPtr a);
        [DllImport(D, CallingConvention = CallingConvention.Cdecl)] public static extern IntPtr out_open(int rate);
        [DllImport(D, CallingConvention = CallingConvention.Cdecl)] public static extern int out_write(IntPtr o, float[] l, float[] r, int n);
        [DllImport(D, CallingConvention = CallingConvention.Cdecl)] public static extern int out_queued(IntPtr o);
        [DllImport(D, CallingConvention = CallingConvention.Cdecl)] public static extern double out_pos(IntPtr o);
        [DllImport(D, CallingConvention = CallingConvention.Cdecl)] public static extern void out_start(IntPtr o);
        [DllImport(D, CallingConvention = CallingConvention.Cdecl)] public static extern void out_stop(IntPtr o);
        [DllImport(D, CallingConvention = CallingConvention.Cdecl)] public static extern void out_volume(IntPtr o, float v);
        [DllImport(D, CallingConvention = CallingConvention.Cdecl)] public static extern int out_dead(IntPtr o);
        [DllImport(D, CallingConvention = CallingConvention.Cdecl)] public static extern void out_close(IntPtr o);
        [DllImport(D, CallingConvention = CallingConvention.Cdecl)] public static extern IntPtr comp_new();
        [DllImport(D, CallingConvention = CallingConvention.Cdecl)] public static extern void comp_free(IntPtr c);
        [DllImport(D, CallingConvention = CallingConvention.Cdecl)] public static extern int comp_begin(IntPtr c, int w, int h, int ow, int oh, uint bg);
        [DllImport(D, CallingConvention = CallingConvention.Cdecl)] public static extern int comp_layer(IntPtr c, IntPtr t, float[] p, int which);
        [DllImport(D, CallingConvention = CallingConvention.Cdecl)] public static extern int comp_mix(IntPtr c, int trans, float u, int mode, float vig, float grain, float seed);
        [DllImport(D, CallingConvention = CallingConvention.Cdecl)] public static extern int comp_place(IntPtr c, float x, float y, float w, float h, int wipe);
        [DllImport(D, CallingConvention = CallingConvention.Cdecl)] public static extern int comp_read(IntPtr c, byte[] to, int stride);
        [DllImport(D, CallingConvention = CallingConvention.Cdecl)] public static extern IntPtr text_draw(ref Text t, int w, int h, double k, double dur, double fps);
        [DllImport(D, CharSet = U, CallingConvention = CallingConvention.Cdecl)] public static extern int font_list(StringBuilder o, int n);
        [DllImport(D, CharSet = U, CallingConvention = CallingConvention.Cdecl)] public static extern IntPtr enc_open(string path, int w, int h, uint fn, uint fd, uint bitrate, int rate, int codec);
        [DllImport(D, CallingConvention = CallingConvention.Cdecl)] public static extern int enc_video(IntPtr e, IntPtr c);
        [DllImport(D, CallingConvention = CallingConvention.Cdecl)] public static extern int enc_audio(IntPtr e, float[] l, float[] r, int n);
        [DllImport(D, CallingConvention = CallingConvention.Cdecl)] public static extern int enc_close(IntPtr e, int keep);
        [DllImport("ole32.dll")] static extern int CoInitializeEx(IntPtr r, int f); public static void CoInit() => CoInitializeEx(IntPtr.Zero, 0);
        public static string Error() { var b = new byte[500]; sas_error(b, b.Length); return Encoding.UTF8.GetString(b).TrimEnd('\0'); }
        public static void Need(int ok) { if (ok == 0) throw new EngineError(Error()); }
        public static IntPtr Need(IntPtr p) { if (p == IntPtr.Zero) throw new EngineError(Error()); return p; }
    }
    public class EngineError : Exception { public EngineError(string m) : base(m) { } }

    /// Files of one project as the engine reads them, plus the thumbnail sheets and sound peaks for the screen.
    public class Library
    {
        public readonly string Key; public event Action Loaded; readonly ConcurrentDictionary<string, Task<(string File, bool Stack)>> paths = new ConcurrentDictionary<string, Task<(string, bool)>>(); readonly Dictionary<string, object> sheets = new Dictionary<string, object>(); readonly LinkedList<(string Key, Func<Task> Go)> waiting = new LinkedList<(string, Func<Task>)>(); int pumping;
        readonly Dictionary<string, IntPtr> stills = new Dictionary<string, IntPtr>(); public Func<HashSet<string>> First = () => new HashSet<string>();
        public Library(string key) { Key = key; }
        string Api(string name, string id) => $"p/{Key}/{name}?id={Uri.EscapeDataString(id)}";
        Task<(string File, bool Stack)> Path(Media m, bool copy) => paths.GetOrAdd(m.Id + m.Ver + copy, _ => Task.Run(async () => { var r = await Server.Get(Api("path", m.Id) + (copy ? "&copy=1" : "")).ConfigureAwait(false); return (r["file"].Str(), r["stacked"].True); }));
        (string File, bool Stack) Where(Media m, bool copy) { var t = Path(m, copy); try { return t.GetAwaiter().GetResult(); } catch { paths.TryRemove(m.Id + m.Ver + copy, out _); throw; } }
        T Open<T>(Media m, Func<string, bool, T> f, Func<T, bool> good)
        {
            var a = Where(m, false); var v = f(a.File, a.Stack); if (good(v)) return v; var why = Native.Error(); if (a.Stack) throw new EngineError(why);
            var b = Where(m, true); v = f(b.File, b.Stack); if (good(v)) return v; throw new EngineError(m.Name + ": " + why); // the original is a kind Windows cannot read: use the edit copy
        }
        public IntPtr Video(Media m) => Open(m, (f, s) => Native.vid_open(f, s ? 1 : 0, out _), v => v != IntPtr.Zero);
        public IntPtr Audio(Media m, out int rate) { int r = 0; var a = Open(m, (f, s) => Native.aud_open(f, out r), v => v != IntPtr.Zero); rate = r; return a; }
        /// A picture file, kept on the graphics card. The caller gets its own reference.
        public IntPtr Still(Media m) { var k = m.Id + m.Ver; lock (stills) { if (!stills.TryGetValue(k, out var t)) { t = Open(m, (f, s) => Native.img_open(f), v => v != IntPtr.Zero); if (stills.Count > 40) { var old = stills.First(); stills.Remove(old.Key); Native.tex_release(old.Value); } stills[k] = t; } Native.tex_ref(t); return t; } }

        public BitmapSource Thumbs(Media m) => m == null || m.Kind == "audio" ? null : Lazy("t" + m.Id, m.Ver, async () => { var b = await Server.Bytes(Api("thumbs", m.Id)).ConfigureAwait(false); var i = new BitmapImage(); i.BeginInit(); i.CacheOption = BitmapCacheOption.OnLoad; i.StreamSource = new MemoryStream(b); i.EndInit(); i.Freeze(); return i; }) as BitmapSource;
        public byte[] Wave(Media m) => m == null || !m.Sound ? null : Lazy("w" + m.Id, m.Ver, async () => await Server.Bytes(Api("wave", m.Id)).ConfigureAwait(false)) as byte[];
        readonly HashSet<string> coming = new HashSet<string>(); public int Left { get { lock (sheets) return coming.Count; } } public bool Coming(Media m, char what) { lock (sheets) return m != null && coming.Contains(what + m.Id); }
        object Lazy(string k, string ver, Func<Task<object>> f)
        {
            lock (sheets) { if (sheets.TryGetValue(k + ver, out var v)) return v; sheets[k + ver] = null; coming.Add(k); waiting.AddLast((k, async () => { try { var r = await f().ConfigureAwait(false); lock (sheets) sheets[k + ver] = r; Loaded?.Invoke(); } catch (Exception e) { if (!(e is ServerError)) App.Log(e); } finally { lock (sheets) coming.Remove(k); } })); if (pumping >= 2) return null; pumping++; }
            Task.Run(Pump); return null;
        }
        async Task Pump() { for (; ; ) { HashSet<string> see = First(); Func<Task> go; lock (sheets) { if (waiting.Count == 0) { pumping--; return; } var n = waiting.First; for (var x = waiting.First; x != null; x = x.Next) if (see.Contains(x.Value.Key)) { n = x; break; } waiting.Remove(n); go = n.Value.Go; } await go().ConfigureAwait(false); } }
        public const int TW = 160, TH = 90, COLS = 20, MAX = 200; readonly Dictionary<(string, int), CroppedBitmap> cells = new Dictionary<(string, int), CroppedBitmap>();
        /// The little picture nearest to a source time
        public ImageSource Cell(Media m, double seconds)
        {
            var s = Thumbs(m); if (s == null) return null; double step = Math.Max(0.25, m.Duration / MAX); int n = m.Kind == "image" ? 1 : Math.Max(1, Math.Min(MAX, (int)Math.Ceiling(m.Duration / step))), i = m.Kind == "image" ? 0 : Math.Max(0, Math.Min(n - 1, (int)Math.Floor(seconds / step)));
            if (cells.TryGetValue((m.Id + m.Ver, i), out var c)) return c; int x = i % COLS * TW, y = i / COLS * TH; if (x + TW > s.PixelWidth || y + TH > s.PixelHeight) { x = 0; y = 0; if (s.PixelWidth < TW || s.PixelHeight < TH) return s; } c = new CroppedBitmap(s, new System.Windows.Int32Rect(x, y, TW, TH)); c.Freeze(); if (cells.Count > 4000) cells.Clear(); return cells[(m.Id + m.Ver, i)] = c;
        }
        public void Close() { lock (stills) { foreach (var t in stills.Values) Native.tex_release(t); stills.Clear(); } }
    }

    /// Picture sources for frames asked for one at a time: scrubbing, stills. Not for several threads.
    public class Scrubber : IDisposable
    {
        readonly Library lib; readonly LinkedList<(string Key, IntPtr V)> open = new LinkedList<(string, IntPtr)>(); public Scrubber(Library l) { lib = l; }
        public IntPtr At(Media m, double s)
        {
            if (m.Kind == "image") return lib.Still(m); var k = m.Id + m.Ver; for (var n = open.First; n != null; n = n.Next) if (n.Value.Key == k) { open.Remove(n); open.AddFirst(n); return Native.Need(Native.vid_at(n.Value.V, s)); }
            var v = lib.Video(m); open.AddFirst((k, v)); while (open.Count > 12) { Native.vid_close(open.Last.Value.V); open.RemoveLast(); } return Native.Need(Native.vid_at(v, s));
        }
        public void Dispose() { foreach (var o in open) Native.vid_close(o.V); open.Clear(); }
    }

    /// Pictures of one clip, one after another, decoded ahead on their own thread.
    class Feed
    {
        public readonly string Sig; readonly Library lib; readonly Media m; readonly Clip c; readonly double fps; readonly int step; readonly Queue<(int K, IntPtr T)> q = new Queue<(int, IntPtr)>(); readonly object gate = new object(); IntPtr last, still; int lastK = int.MinValue, newest = int.MinValue; bool done, closed; public Exception Error;
        public Feed(Library l, Media md, Clip clip, int k0, double f, int st) { lib = l; m = md; c = clip; fps = f; step = st; Sig = Sign(clip, md, st); newest = k0 - 1; new Thread(() => Run(k0)) { IsBackground = true, Name = "feed", Priority = ThreadPriority.AboveNormal }.Start(); }
        public static string Sign(Clip c, Media m, int step) => string.Join("|", m.Id + m.Ver, c.In.ToString("R"), c.Span.ToString("R"), c.Dur, c.Pace, c.Reverse, step);
        void Run(int k0)
        {
            IntPtr v = IntPtr.Zero; try
            {
                if (m.Kind == "image") { var t = lib.Still(m); lock (gate) { still = t; done = true; if (closed) Drop(); Monitor.PulseAll(gate); } return; }
                v = lib.Video(m); int end = c.Dur + 300, batch = c.Reverse ? 10 : 1;
                for (int k = k0; k < end && !closed;)
                {
                    var ks = new List<int>(); for (int i = 0; i < batch && k < end; i++, k += step) ks.Add(k); var got = new Dictionary<int, IntPtr>(); foreach (int x in ks.OrderBy(x => M.SourceFrame(c, x))) { if (closed) break; got[x] = Native.Need(Native.vid_at(v, M.SourceFrame(c, x) / fps)); }
                    lock (gate) { foreach (int x in ks) if (got.TryGetValue(x, out var t)) { if (closed) Native.tex_release(t); else { q.Enqueue((x, t)); newest = x; } } Monitor.PulseAll(gate); while (q.Count >= 10 && !closed) Monitor.Wait(gate); }
                }
            }
            catch (Exception e) { Error = e; }
            finally { if (v != IntPtr.Zero) Native.vid_close(v); lock (gate) { done = true; Monitor.PulseAll(gate); } }
        }
        /// Newest picture at or before k, borrowed until the next call. Zero when none is ready.
        public IntPtr Take(int k) { lock (gate) { if (still != IntPtr.Zero) return still; while (q.Count > 0 && q.Peek().K <= k) { var x = q.Dequeue(); if (last != IntPtr.Zero) Native.tex_release(last); last = x.T; lastK = x.K; Monitor.PulseAll(gate); } return last; } }
        public IntPtr Exact(int k) { lock (gate) while (!done && lastK < k && newest < k) Monitor.Wait(gate); return Take(k); }
        public bool Ready(int k) { lock (gate) return done || newest >= k; }
        void Drop() { foreach (var x in q) Native.tex_release(x.T); q.Clear(); if (last != IntPtr.Zero) Native.tex_release(last); if (still != IntPtr.Zero) Native.tex_release(still); last = still = IntPtr.Zero; }
        public void Close() { lock (gate) { closed = done = true; Drop(); Monitor.PulseAll(gate); } }
    }
    class Feeds
    {
        readonly Library lib; readonly Dictionary<string, Feed> map = new Dictionary<string, Feed>(); public Feeds(Library l) { lib = l; }
        public Feed Get(Project p, Clip c, int k, int step = 1, string id = null) { id = id ?? c.Id; var m = p.MediaOf(c); if (map.TryGetValue(id, out var f)) { if (f.Sig == Feed.Sign(c, m, step)) return f; f.Close(); } return map[id] = new Feed(lib, m, c, Math.Max(k, 0), p.Fps, step); }
        public void Keep(HashSet<string> ids) { foreach (var id in map.Keys.Where(x => !ids.Contains(x)).ToList()) { map[id].Close(); map.Remove(id); } }
        public void Clear() => Keep(new HashSet<string>());
    }

    /// Draws a frame of the project from prepared pictures
    public class Composer : IDisposable
    {
        public readonly IntPtr H = Native.comp_new(); readonly Dictionary<string, (string Sig, IntPtr T)> text = new Dictionary<string, (string, IntPtr)>(); int w, h;
        public static uint Rgb(string s) { return s != null && s.StartsWith("#") && uint.TryParse(s.Substring(1), NumberStyles.HexNumber, null, out var v) ? v : 0; }
        public static Native_Text Style(TextStyle t) => new Native_Text { V = new Native.Text { S = t.Text, Font = t.Font, Size = (float)t.Size, Weight = (float)t.Weight, Color = Rgb(t.Color), BoxColor = Rgb(t.BoxColor), StrokeColor = Rgb(t.StrokeColor), Align = t.Align == "left" ? 0 : t.Align == "right" ? 2 : 1, Anim = Math.Max(0, Array.IndexOf(M.Anims, t.Anim)), Box = (float)t.Box, Stroke = (float)t.Stroke, Shadow = (float)t.Shadow, Track = (float)t.Track, Line = (float)t.Line } };
        public struct Native_Text { internal Native.Text V; }
        IntPtr Letters(Clip c, int k, double fps) { var sig = c.Text.Sig + w + "x" + h + (c.Text.Anim == "none" ? "" : "|" + k + "/" + c.Dur); if (text.TryGetValue(c.Id, out var o) && o.Sig == sig) return o.T; var st = Style(c.Text).V; var t = Native.Need(Native.text_draw(ref st, w, h, k, c.Dur, fps)); if (o.T != IntPtr.Zero) Native.tex_release(o.T); if (text.Count > 30) { foreach (var x in text.Values.Where(x => x.T != o.T)) Native.tex_release(x.T); text.Clear(); } text[c.Id] = (sig, t); return t; }
        void Shot(Clip c, int k, IntPtr pic, int which, double fps)
        {
            float V(string n) => (float)M.Prop(c, n, k); bool flat = c.Text != null; if (flat) pic = Letters(c, k, fps); if (pic == IntPtr.Zero) { Native.Need(Native.comp_layer(H, pic, null, which)); return; }
            Native.tex_size(pic, out int pw, out int ph); double f = c.Text != null || c.Fit == "fill" ? 0 : c.Fit == "cover" ? Math.Max((double)w / pw, (double)h / ph) : Math.Min((double)w / pw, (double)h / ph), fade = Math.Min(1, Math.Min(c.FadeIn > 0 ? (k + 1.0) / (c.FadeIn + 1) : 1, c.FadeOut > 0 ? (c.Dur - (double)k) / (c.FadeOut + 1) : 1));
            Native.Need(Native.comp_layer(H, pic, new[] { w, h, f > 0 ? (float)(pw * f) : w, f > 0 ? (float)(ph * f) : h, V("x") / 100, V("y") / 100, V("scale") / 100, (float)(V("rot") * Math.PI / 180), V("opacity") / 100 * (float)Math.Max(0, fade), flat ? 1 : 0, V("exposure"), V("contrast") / 100, V("sat") / 100, V("temp") / 100, V("tint") / 100, V("shadows") / 100, V("highlights") / 100, 0, 0, 0, V("cropL") / 100, V("cropR") / 100, V("cropT") / 100, V("cropB") / 100, V("blur") / 100 }, which));
        }
        public void Draw(Project p, List<Layer> layers, Func<Clip, int, IntPtr> pic, int frame, int W, int Hh, int ow = 0, int oh = 0)
        {
            w = W; h = Hh; Native.Need(Native.comp_begin(H, w, h, ow > 0 ? ow : w, oh > 0 ? oh : h, Rgb(p.Bg)));
            foreach (var l in layers)
            {
                var c = l.C; if (c.Disabled) continue; Shot(c, l.K, c.Media != null ? pic(c, l.K) : IntPtr.Zero, 0, p.Fps); int tr = -1; if (l.Trans != null) { tr = Math.Max(0, Array.IndexOf(M.Transitions, l.Trans)); if (l.From != null && !l.From.Disabled) Shot(l.From, l.FromK, l.From.Media != null ? pic(l.From, l.FromK) : IntPtr.Zero, 1, p.Fps); else Native.Need(Native.comp_layer(H, IntPtr.Zero, null, 1)); }
                Native.Need(Native.comp_mix(H, tr, (float)l.U, Math.Max(0, Array.IndexOf(M.Blends, c.Blend)), (float)M.Prop(c, "vignette", l.K) / 100, (float)M.Prop(c, "grain", l.K) / 100, (float)(frame * 0.6180339 % 1)));
            }
        }
        public void Place(double x, double y, double bw, double bh, bool wipe) => Native.Need(Native.comp_place(H, (float)x, (float)y, (float)bw, (float)bh, wipe ? 1 : 0));
        public void Read(byte[] to, int stride) => Native.Need(Native.comp_read(H, to, stride));
        public void Dispose() { foreach (var t in text.Values) Native.tex_release(t.T); text.Clear(); Native.comp_free(H); }
    }

    /// Sound of the project as stereo samples, the same for playing and for export
    class Mixer : IDisposable
    {
        class Src { public IntPtr A; public int Rate; public readonly Dictionary<long, float[][]> Blocks = new Dictionary<long, float[][]>(); public readonly Queue<long> Order = new Queue<long>(); }
        readonly Library lib; readonly Dictionary<string, Src> map = new Dictionary<string, Src>(); public Mixer(Library l) { lib = l; }
        Src Get(Media m) { var k = m.Id + m.Ver; if (map.TryGetValue(k, out var s)) return s; s = new Src(); try { s.A = lib.Audio(m, out s.Rate); } catch (Exception e) when (e is EngineError || e is ServerError) { } return map[k] = s; }
        static float[][] Block(Src s, long n) { if (n < 0) return null; if (s.Blocks.TryGetValue(n, out var b)) return b; int len = s.Rate * 2; b = new[] { new float[len], new float[len] }; if (Native.aud_read(s.A, n * len, len, b[0], b[1]) == 0) b = null; s.Blocks[n] = b; s.Order.Enqueue(n); if (s.Order.Count > 20) s.Blocks.Remove(s.Order.Dequeue()); return b; }
        public void Mix(Project p, long from, int n, int rate, float[] L, float[] R, Dictionary<string, float> meters = null)
        {
            Array.Clear(L, 0, n); Array.Clear(R, 0, n); double spf = rate / p.Fps;
            foreach (var c in p.Audible())
            {
                if (c.Disabled || c.Start * spf >= from + n || c.End * spf <= from) continue; var s = Get(p.MediaOf(c)); if (s.A == IntPtr.Zero) continue; var t = p.Tracks[c.Track]; double c0 = c.Start * spf; int i0 = (int)Math.Max(0, Math.Ceiling(c0 - from)), i1 = (int)Math.Min(n, Math.Ceiling(c.End * spf - from)); if (i1 <= i0) continue;
                bool plain = c.Pace == null && !c.Reverse; double per = s.Rate / p.Fps, v = c.Span / c.Dur; double At(int i) => plain ? (c.In + (from + i - c0) / spf * v) * per : (M.SourceFrame(c, (from + i - c0) / spf) + (c.Reverse ? v : 0)) * per;
                int block = s.Rate * 2; double p0 = At(i0); bool exact = plain && Math.Abs(per * v / spf - 1) < 1e-9 && Math.Abs(p0 - Math.Round(p0)) < 1e-3; long start = (long)Math.Round(p0) - i0; long bn = long.MinValue; float[][] b = null; double g = 0, gl = 1, gr = 1, tg = Math.Pow(10, t.Gain / 20), edge = rate * 0.003, len = c.Dur * spf; float peak = 0;
                void Load(long j) { long q = j >= 0 ? j / block : -1; if (q != bn) { bn = q; b = Block(s, q); } }
                float Lx(long j) { Load(j); return b == null ? 0 : b[0][j - bn * block]; }
                float Rx(long j) { Load(j); return b == null ? 0 : b[1][j - bn * block]; }
                for (int i = i0; i < i1; i++)
                {
                    double o = from + i - c0; if (((i - i0) & 63) == 0) { double k = o / spf; g = tg * Math.Pow(10, M.Prop(c, "gain", k) / 20) * Math.Min(1, Math.Min(c.FadeIn > 0 ? k / c.FadeIn : 1, c.FadeOut > 0 ? (c.Dur - k) / c.FadeOut : 1)); double pan = M.Prop(c, "pan", k) / 100; gl = Math.Min(1, 1 - pan); gr = Math.Min(1, 1 + pan); }
                    double x, y; if (v == 0) x = y = 0; else if (exact) { x = Lx(start + i); y = Rx(start + i); } else { double q = At(i); long j = (long)Math.Floor(q); double f = q - j; double H(Func<long, float> z) { double a0 = z(j - 1), a1 = z(j), a2 = z(j + 1), a3 = z(j + 2); return a1 + 0.5 * f * (a2 - a0 + f * (2 * a0 - 5 * a1 + 4 * a2 - a3 + f * (3 * (a1 - a2) + a3 - a0))); } x = H(Lx); y = H(Rx); }
                    double e = g * Math.Max(0, Math.Min(1, Math.Min((o + 1) / edge, (len - o) / edge))); x *= e * gl; y *= e * gr; L[i] += (float)x; R[i] += (float)y; peak = Math.Max(peak, (float)Math.Max(Math.Abs(x), Math.Abs(y)));
                }
                if (meters != null) meters[c.Track] = Math.Max(meters.TryGetValue(c.Track, out var was) ? was : 0, peak);
            }
        }
        public void Dispose() { foreach (var s in map.Values) if (s.A != IntPtr.Zero) Native.aud_close(s.A); map.Clear(); }
    }

    /// The program monitor: draws the frame under the playhead and plays. All work happens on its own thread.
    public class Player
    {
        readonly Library lib; readonly Thread thread; readonly object gate = new object(); readonly AutoResetEvent wake = new AutoResetEvent(false); volatile bool quit; Project p; public static bool Silent;
        int vw = 640, vh = 360; bool dirty; volatile int playing; double f0; IntPtr dev; int devRate; bool sound; readonly System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch(); int session; double volume = 1;
        public int Frame { get; private set; } public int Playing => playing; public (int A, int B)? Loop; public int Dropped; /* the playhead may stand on the very end, to add something there */ public bool PastEnd; public (string Clip, string Media)? Compare; public float MeterL, MeterR; public Dictionary<string, float> MeterTracks = new Dictionary<string, float>();
        /// A finished picture: pixels, width, height, frame. Called on the drawing thread.
        public Action<byte[], int, int, int> Show; public Action<int> Moved; public Action State; public Action<string> Trouble;
        public Player(Library l) { lib = l; thread = new Thread(Work) { IsBackground = true, Name = "monitor", Priority = ThreadPriority.AboveNormal }; thread.Start(); }
        public double Volume { get => volume; set { volume = value; if (dev != IntPtr.Zero) Native.out_volume(dev, Silent ? 0 : (float)value); } }
        public void Set(Project q) { lock (gate) { p = q; dirty = true; remix = true; } wake.Set(); }
        public void Size(int w, int h) { lock (gate) { if (w == vw && h == vh) return; vw = Math.Max(2, w); vh = Math.Max(2, h); dirty = true; } wake.Set(); }
        public void Redraw() { dirty = true; wake.Set(); }
        public void Seek(int f) { if (p == null) return; Frame = Math.Max(0, Math.Min(f, Math.Max(0, PastEnd ? p.Length : p.Length - 1))); if (playing != 0) { int r = playing; session++; Begin(r); } dirty = true; Moved?.Invoke(Frame); wake.Set(); }
        (int, int) Range() { int n = p.Length; return Loop is (int a, int b) && b > a && a < n ? (a, Math.Min(n, b)) : (0, n); }
        public void Play(int rate) { if (p == null || p.Length == 0) return; var (a, b) = Range(); if (Loop != null ? Frame < a || Frame >= b - 1 : rate > 0 && Frame >= b - 1) Frame = a; if (rate < 0 && Frame <= a) Frame = b - 1; Dropped = 0; Begin(rate); State?.Invoke(); }
        void Begin(int rate) { lock (gate) { f0 = Frame; playing = rate; session++; } wake.Set(); }
        public void Stop() { if (playing == 0) return; lock (gate) { playing = 0; session++; dirty = true; } wake.Set(); State?.Invoke(); Moved?.Invoke(Frame); }
        volatile bool remix;
        public void Close() { quit = true; playing = 0; session++; wake.Set(); if (Thread.CurrentThread != thread) thread.Join(3000); }

        double Now() { double t = sound ? Native.out_pos(dev) / devRate : watch.Elapsed.TotalSeconds; return f0 + t * p.Fps * playing; }
        Project Variant(Project q) { if (!(Compare is (string clip, string media)) || !q.Clips.TryGetValue(clip, out var c) || !q.Media.ContainsKey(media)) return null; double total = q.Frames(media), span = Math.Min(c.Span, total); var v = c.Copy(); v.Media = media; v.Span = span; v.In = double.IsInfinity(total) ? 0 : Math.Min(c.In, total - span); v.Trans = null; var r = q.Clone(); r.Clips[clip] = v; return r; }
        byte[] px; Composer comp; Scrubber scrub; readonly HashSet<string> told = new HashSet<string>();
        void Tell(string name, Exception e) { if (told.Add(name)) { Trouble?.Invoke(name); if (!(e is ServerError)) App.Log(e); } }
        void Work()
        {
            Native.CoInit(); comp = new Composer(); scrub = new Scrubber(lib);
            while (!quit) { try { if (playing != 0) { Run(); continue; } if (dirty && p != null) { dirty = false; Still(); continue; } } catch (Exception e) { App.Log(e); playing = 0; State?.Invoke(); } wake.WaitOne(500); }
            scrub.Dispose(); comp.Dispose(); if (dev != IntPtr.Zero) Native.out_close(dev);
        }
        void Output(Project q, List<Layer> layers, Func<Clip, int, IntPtr> pic, int f, Func<Clip, int, IntPtr> other, List<Layer> theirs)
        {
            int w, h; lock (gate) { w = vw; h = vh; } if (theirs != null) { comp.Draw(q, theirs, other, f, w, h); comp.Place(0, .25, .4975, .4975, true); comp.Draw(q, layers, pic, f, w, h); comp.Place(.5025, .25, .4975, .4975, false); } else { comp.Draw(q, layers, pic, f, w, h); comp.Place(0, 0, 1, 1, false); }
            if (px == null || px.Length != w * h * 4) px = new byte[w * h * 4]; comp.Read(px, w * 4); Show?.Invoke(px, w, h, f);
        }
        void Still()
        {
            Project q; int f; lock (gate) { q = p; f = Frame; } var held = new List<IntPtr>(); IntPtr Pic(Clip c, int k) { try { var t = scrub.At(q.MediaOf(c) ?? throw new EngineError(c.Media), M.SourceFrame(c, k) / q.Fps); held.Add(t); return t; } catch (Exception e) when (e is EngineError || e is ServerError) { Tell(q.MediaOf(c)?.Name ?? c.Media, e); return IntPtr.Zero; } }
            try { var v = Variant(q); Output(q, q.Layers(f), Pic, f, Pic, v?.Layers(f)); } finally { foreach (var t in held) Native.tex_release(t); }
        }
        static HashSet<string> Open(Project q, Feeds feeds, int f, int step) // clips on screen now or within the next second
        {
            var ids = new HashSet<string>(); int ahead = (int)Math.Round(q.Fps * Math.Max(1, step)); foreach (var t in q.Pictures) { if (t.Hidden || t.Kind != "video") continue; var L = q.On(t.Id); for (int i = 0; i < L.Count; i++) { var c = L[i]; if (c.Start >= f + ahead) break; int tail = i + 1 < L.Count && L[i + 1].Trans != null && L[i + 1].Start == c.End ? L[i + 1].TransDur : 0; if (q.MediaOf(c) == null || c.Disabled || c.End + tail <= f) continue; ids.Add(c.Id); feeds.Get(q, c, Math.Max(0, f - c.Start), step); } } return ids;
        }
        void Run()
        {
            Project q; int my, rate; lock (gate) { q = p; my = session; rate = playing; remix = false; } var feeds = new Feeds(lib); var cmp = new Feeds(lib); var mixer = new Mixer(lib); Thread mt = null; var meters = new ConcurrentQueue<(long At, float L, float R, Dictionary<string, float> T)>(); bool live = true;
            try
            {
                int start = (int)f0; if (rate > 0) { feeds.Keep(Open(q, feeds, start, rate)); var need = q.Layers(start).SelectMany(l => new[] { (l.C, l.K), (C: l.From, K: l.FromK) }).Where(x => x.C != null && !x.C.Disabled && q.MediaOf(x.C) != null).ToList(); var t = System.Diagnostics.Stopwatch.StartNew(); while (session == my && t.ElapsedMilliseconds < 2000 && need.Any(x => !feeds.Get(q, x.C, x.K, rate).Ready(x.K))) Thread.Sleep(4); }
                sound = false; if (rate == 1)
                {
                    if (dev != IntPtr.Zero && (Native.out_dead(dev) != 0 || devRate != q.Rate)) { Native.out_close(dev); dev = IntPtr.Zero; } if (dev == IntPtr.Zero) { devRate = q.Rate; dev = Native.out_open(devRate); if (dev != IntPtr.Zero) Volume = volume; }
                    if (dev != IntPtr.Zero)
                    {
                        Native.out_stop(dev); sound = true; int n = devRate / 10; long at = (long)Math.Round(start * devRate / q.Fps), first = at; float[] L = new float[n], R = new float[n]; Project now = q;
                        void Chunk() { var m = new Dictionary<string, float>(); mixer.Mix(now, at, n, devRate, L, R, m); Native.out_write(dev, L, R, n); float a = 0, b = 0; for (int i = 0; i < n; i++) { a = Math.Max(a, Math.Abs(L[i])); b = Math.Max(b, Math.Abs(R[i])); } meters.Enqueue((at - first, a, b, m)); at += n; }
                        for (int i = 0; i < 3 && session == my; i++) Chunk(); if (session != my) return; mt = new Thread(() => { try { while (live) { if (Native.out_queued(dev) < devRate * 2 / 5) Chunk(); else Thread.Sleep(10); } } catch (Exception e) { App.Log(e); } }) { IsBackground = true, Name = "mix", Priority = ThreadPriority.AboveNormal }; Native.out_start(dev); mt.Start();
                    }
                }
                watch.Restart(); int shown = -1; double lost = 0;
                while (session == my && !quit)
                {
                    if (remix) { lock (gate) { f0 = Frame; } return; } // the film changed while playing: start again from here with the new one
                    if (sound && Native.out_dead(dev) != 0) { f0 = Frame; return; }
                    int f = (int)Math.Floor(Now() + 1e-6); var (a, b) = Range(); if (rate > 0 && f >= b) { if (Loop != null) { Frame = a; f0 = a; return; } Frame = b - 1; Halt(my); return; } if (rate < 0 && f < a) { if (Loop != null) { Frame = b - 1; f0 = b - 1; return; } Frame = a; Halt(my); return; }
                    while (meters.TryPeek(out var mm) && sound && mm.At <= Native.out_pos(dev)) { meters.TryDequeue(out mm); MeterL = mm.L; MeterR = mm.R; MeterTracks = mm.T; }
                    if (f == shown) { Thread.Sleep(1); continue; } if (shown >= 0 && rate == 1 && f > shown + 1) { lost += f - shown - 1; Dropped = (int)lost; } shown = f; Frame = f; Moved?.Invoke(f);
                    if (rate > 0)
                    {
                        feeds.Keep(Open(q, feeds, f, rate)); bool ok = true; IntPtr Pic(Clip c, int k) { var m = q.MediaOf(c); if (m == null) return IntPtr.Zero; var fd = feeds.Get(q, c, k, rate); var t = fd.Take(k); if (t == IntPtr.Zero) { if (fd.Error != null) Tell(m.Name, fd.Error); else ok = false; } return t; }
                        var v = Variant(q); var layers = q.Layers(f); foreach (var l in layers) { if (l.C.Media != null && !l.C.Disabled) Pic(l.C, l.K); if (l.From?.Media != null && !l.From.Disabled) Pic(l.From, l.FromK); }
                        if (ok) Output(q, layers, Pic, f, (c, k) => q.MediaOf(c) == null ? IntPtr.Zero : cmp.Get(v, c, k, rate, c.Id == Compare?.Clip ? "cmp" : c.Id).Take(k), v?.Layers(f));
                    }
                    else { int keep = Frame; Still(); }
                }
            }
            finally { live = false; mt?.Join(); if (dev != IntPtr.Zero) Native.out_stop(dev); feeds.Clear(); cmp.Clear(); mixer.Dispose(); MeterL = MeterR = 0; MeterTracks = new Dictionary<string, float>(); }
        }
        void Halt(int my) { lock (gate) { if (session != my) return; playing = 0; session++; dirty = true; } State?.Invoke(); Moved?.Invoke(Frame); }
    }

    /// Finished frames without a window: pictures for Claude, covers, still export and the film file
    public static class Render
    {
        static byte[] Encode(BitmapSource s, bool png) { BitmapEncoder e = png ? (BitmapEncoder)new PngBitmapEncoder() : new JpegBitmapEncoder { QualityLevel = 88 }; e.Frames.Add(BitmapFrame.Create(s)); var m = new MemoryStream(); e.Save(m); return m.ToArray(); }
        /// Exact frames next to each other, four to a row
        public static byte[] Sheet(Project p, Library lib, int[] frames, int width, bool png = false)
        {
            int h = (int)Math.Round((double)width * p.H / p.W), cols = Math.Min(4, frames.Length), rows = (frames.Length + cols - 1) / cols, stride = cols * width * 4; var all = new byte[stride * rows * h]; var one = new byte[width * h * 4];
            using (var c = new Composer()) using (var s = new Scrubber(lib)) for (int i = 0; i < frames.Length; i++) { Frame(p, c, s, frames[i], width, h, one); for (int y = 0; y < h; y++) Buffer.BlockCopy(one, y * width * 4, all, (i / cols * h + y) * stride + i % cols * width * 4, width * 4); }
            return Encode(BitmapSource.Create(cols * width, rows * h, 96, 96, PixelFormats.Bgr32, null, all, stride), png);
        }
        static void Frame(Project p, Composer c, Scrubber s, int f, int w, int h, byte[] to) { var held = new List<IntPtr>(); try { c.Draw(p, p.Layers(f), (k, n) => { var m = p.MediaOf(k); if (m == null) return IntPtr.Zero; try { var t = s.At(m, M.SourceFrame(k, n) / p.Fps); held.Add(t); return t; } catch (Exception e) when (e is EngineError || e is ServerError) { return IntPtr.Zero; } }, f, w, h); c.Place(0, 0, 1, 1, false); c.Read(to, w * 4); } finally { foreach (var t in held) Native.tex_release(t); } }

        public class Options { public int From, To, Height, Codec; public double Quality = 0.14; public bool SoundOnly; }
        public static readonly Dictionary<string, double> Quality = new Dictionary<string, double> { ["draft"] = 0.045, ["high"] = 0.14, ["max"] = 0.3 };
        static (uint, uint) Ratio(double fps) { int r = (int)Math.Round(fps); return Math.Abs(fps - r) < 1e-3 ? ((uint)r, 1u) : Math.Abs(fps - r * 1000.0 / 1001) < 0.01 ? ((uint)(r * 1000), 1001u) : ((uint)Math.Round(fps * 1000), 1000u); }
        public static void Film(Project p, Library lib, Options o, string file, Action<double> progress, CancellationToken stop)
        {
            int to = Math.Min(o.To > 0 ? o.To : p.Length, p.Length), from = Math.Max(0, o.From); if (to <= from) throw new EngineError("There is nothing to export"); int rate = p.Rate == 44100 ? 44100 : 48000; double spf = rate / p.Fps; long snd = (long)Math.Round(from * spf), end = (long)Math.Round(to * spf);
            using (var mixer = new Mixer(lib))
            {
                float[] L = new float[rate], R = new float[rate]; if (o.SoundOnly) { Wav(file, end - snd, rate, w => { long total = end - snd, done = 0; while (snd < end) { stop.ThrowIfCancellationRequested(); int n = (int)Math.Min(rate, end - snd); mixer.Mix(p, snd, n, rate, L, R); for (int i = 0; i < n; i++) { w.Write(Pcm(L[i])); w.Write(Pcm(R[i])); } snd += n; done += n; progress((double)done / total); } }); return; }
                int H = (int)Math.Round((o.Height > 0 ? o.Height : p.H) / 2.0) * 2, W = (int)Math.Round((double)H * p.W / p.H / 2) * 2; var (fn, fd) = Ratio(p.Fps); var e = Native.Need(Native.enc_open(file, W, H, fn, fd, (uint)Math.Min(200e6, Math.Max(1e6, W * (double)H * p.Fps * o.Quality * (o.Codec == 1 ? .65 : 1))), rate, o.Codec)); var feeds = new Feeds(lib); bool good = false;
                try
                {
                    using (var c = new Composer()) for (int f = from; f < to; f++)
                        {
                            stop.ThrowIfCancellationRequested(); while (snd < Math.Min(end, (long)((f + p.Fps / 2) * spf))) { int n = (int)Math.Min(rate / 4, end - snd); mixer.Mix(p, snd, n, rate, L, R); Native.Need(Native.enc_audio(e, L, R, n)); snd += n; }
                            var layers = p.Layers(f); var ids = new HashSet<string>(); IntPtr Pic(Clip k, int n) { var m = p.MediaOf(k); if (m == null) throw new EngineError($"Cannot read \"{k.Media}\""); ids.Add(k.Id); var fd2 = feeds.Get(p, k, n); var t = fd2.Exact(n); if (t == IntPtr.Zero) throw new EngineError($"Cannot read \"{m.Name}\"" + (fd2.Error == null ? "" : ": " + fd2.Error.Message)); return t; }
                            c.Draw(p, layers, Pic, f, W, H); feeds.Keep(ids); Native.Need(Native.enc_video(e, c.H)); if (f % 6 == 0) progress((double)(f - from) / (to - from));
                        }
                    while (snd < end) { int n = (int)Math.Min(rate / 4, end - snd); mixer.Mix(p, snd, n, rate, L, R); Native.Need(Native.enc_audio(e, L, R, n)); snd += n; }
                    good = true;
                }
                finally { feeds.Clear(); int ok = Native.enc_close(e, good ? 1 : 0); if (good) Native.Need(ok); }
                progress(1);
            }
        }
        static short Pcm(float v) => (short)Math.Round(Math.Max(-1, Math.Min(1, v)) * 32767);
        static void Wav(string file, long n, int rate, Action<BinaryWriter> body) { using (var w = new BinaryWriter(new BufferedStream(File.Create(file), 1 << 16))) { uint d = (uint)(n * 4); w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + d); w.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(rate); w.Write(rate * 4); w.Write((short)4); w.Write((short)16); w.Write(Encoding.ASCII.GetBytes("data")); w.Write(d); body(w); } }
    }
}
