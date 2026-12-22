using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace SynapseAnimaticStudio
{
    /// The timeline with its track headers, overview strip and level meter
    public class Timeline : Grid
    {
        const double RULER = 24, EDGE = 7, HEAD = 148; class Row { public Track T; public double Y, H; }
        class Hit { public double X, Y; public Row R; public Clip C; public string Edge, Fade; public bool Ruler, Trans; public Marker Mark; }
        readonly Editor E; readonly Lane lane; readonly Heads heads; readonly Mini mini; readonly Rectangle head = new Rectangle { Width = 1, Fill = Ui.B("Acc"), HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false }; readonly Polygon cap = new Polygon { Points = new PointCollection { new Point(0, 0), new Point(11, 0), new Point(11, 7), new Point(5.5, 13), new Point(0, 7) }, Fill = Ui.B("Acc"), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false };
        public readonly Vu Vu; public double Z = 4; double sx, sy, total; public string Tool = "sel"; public bool Snap = !(Prefs.Get("snap").V is bool b) || b; List<Row> rows = new List<Row>(); readonly HashSet<string> flash = new HashSet<string>(); Rect? box; int? snapAt; (int F, int N, Row R)? drop; bool busy, noSnap;
        public Timeline(Editor e)
        {
            E = e; Background = Ui.B("Pan"); ClipToBounds = true; ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(HEAD) }); ColumnDefinitions.Add(new ColumnDefinition()); ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) }); RowDefinitions.Add(new RowDefinition()); RowDefinitions.Add(new RowDefinition { Height = new GridLength(20) });
            lane = new Lane(this); heads = new Heads(this); mini = new Mini(this); Vu = new Vu(e); var over = new Grid { ClipToBounds = true, IsHitTestVisible = false }.Add(head, cap); this.Add(heads.At(0, 0), lane.At(0, 1), over.At(0, 1), Vu.At(0, 2, 2), mini.At(1, 0, 1, 2)); lane.SizeChanged += (s, a) => Redraw();
        }
        Project P => E.View; double W => lane.ActualWidth; double Len => Math.Max(P.Length, 1) * 1.05 + 24; double X(double f) => (f - sx) * Z; double F(double x) => x / Z + sx;
        public void Redraw() { Rows(); lane.InvalidateVisual(); heads.InvalidateVisual(); mini.InvalidateVisual(); Place(E.Player.Frame); }
        void Rows() { double y = RULER; rows = P.Pictures.AsEnumerable().Reverse().Concat(P.Sounds).Select(t => { double h = t.Height > 0 ? Math.Max(24, t.Height) : t.Kind == "video" ? 62 : t.Kind == "text" ? 30 : 48; var r = new Row { T = t, Y = y - sy, H = h }; y += h; return r; }).ToList(); total = y; if (sy > 0 && sy > Math.Max(0, total - lane.ActualHeight + 20)) { sy = Math.Max(0, total - lane.ActualHeight + 20); Rows(); } }
        void Scroll(double d) { sx = Math.Max(0, Math.Min(Math.Max(0, Len - 60 / Z), sx + d)); Redraw(); }
        public void Zoom(double z, double? at = null) { double x = at ?? X(E.Player.Frame); if (x < 0 || x > W) x = W / 2; double f = F(x); Z = Math.Max(.02, Math.Min(60, z)); sx = Math.Max(0, f - x / Z); Redraw(); }
        public void Fit() { Z = Math.Max(.02, Math.Min(30, Math.Max(40, W - 30) / Math.Max(24, P.Length))); sx = 0; Redraw(); }
        void Place(int f) { double x = Math.Round(X(f)); head.Margin = new Thickness(x, 0, -1, 0); cap.Margin = new Thickness(x - 5, 10, -20, 0); head.Visibility = cap.Visibility = x < -1 || x > W + 1 ? Visibility.Hidden : Visibility.Visible; }
        public void Follow(int f) { double x = X(f); if (E.Playing && !busy && (x > W - 20 || x < 0)) { sx = Math.Max(0, f - (E.Player.Playing > 0 ? 40 : W - 60) / Z); Redraw(); return; } Place(f); mini.InvalidateVisual(); }
        public void Reveal(int f) { double x = X(f); if (x < 0 || x > W - 40) { sx = Math.Max(0, f - W / Z / 3); Redraw(); } }
        public void Flash(List<string> ids) { if (ids.Count == 0) return; flash.UnionWith(ids); Redraw(); var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) }; t.Tick += (s, e) => { t.Stop(); flash.ExceptWith(ids); Redraw(); }; t.Start(); }

        /* ---------- drawing ---------- */
        static readonly Typeface face = new Typeface(App.Font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), bold = new Typeface(App.Font, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        internal static FormattedText Txt(Visual v, string s, Brush b, double size = 12, double max = 0, bool strong = false) { var t = new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, strong ? bold : face, size, b, null, TextFormattingMode.Display, VisualTreeHelper.GetDpi(v).PixelsPerDip); if (max > 0) { t.MaxTextWidth = max; t.MaxLineCount = 1; t.Trimming = TextTrimming.CharacterEllipsis; } return t; }
        static readonly Brush light = Ui.Hex("#EEEEEE"), shade = Ui.Hex("#66000000"), wipe = Ui.Hex("#30FFFFFF"), dark = Ui.Hex("#70000000"), waveB = Ui.Hex("#58B795"), waveS = Ui.Hex("#7FAE9E"); static readonly Pen white = Pen("#A0FFFFFF", 1), dash = new Pen(Ui.Hex("#5E5E5E"), 1) { DashStyle = new DashStyle(new double[] { 4, 4 }, 0) }, selPen = Pen("#FF8A1F", 2), flashPen = Pen("#5DB4FF", 2), tick = Pen("#5A5A5A", 1); static Pen Pen(string c, double w) { var p = new Pen(Ui.Hex(c), w); p.Freeze(); return p; }
        static Geometry Poly(params Point[] p) { var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(p[0], true, true); c.PolyLineTo(p.Skip(1).ToArray(), false, false); } g.Freeze(); return g; }
        static readonly Dictionary<string, string> stateColor = new Dictionary<string, string> { ["open"] = "#FF5B45", ["doing"] = "#D9A441", ["review"] = "#5DB4FF", ["done"] = "#6CC391" }; public static Brush StateBrush(string s) => Ui.Hex(stateColor.TryGetValue(s, out var c) ? c : "#888888");

        void Draw(DrawingContext g)
        {
            double w = W, h = lane.ActualHeight; if (w < 1) return; double fps = P.Fps; g.DrawRectangle(Ui.B("Pan"), null, new Rect(0, 0, w, h)); foreach (var r in rows) g.DrawRectangle(Ui.Hex(r.T.Locked ? "#141414" : r.T.Kind == "audio" ? "#151716" : "#171717"), null, new Rect(0, r.Y, w, Math.Max(0, r.H - 1)));
            if (E.Range is (int a, int b)) g.DrawRectangle(Ui.Hex("#16FF8A1F"), null, R(X(a), RULER, (b - a) * Z, h)); if (Z > 1.2) foreach (var m in P.Markers.Values) if (m.Kind == "beat" && X(m.At) is double bx && bx >= 0 && bx < w) g.DrawRectangle(Ui.Hex("#186CC391"), null, new Rect(Math.Round(bx), RULER, 1, h));
            var open = new Dictionary<string, string>(); foreach (var r in P.Requests.Values) if (r.State != "done") foreach (var c in r.Clips) open[c] = open.TryGetValue(c, out var o) && o == "open" ? "open" : r.State;
            foreach (var r in rows) if (r.Y + r.H > RULER && r.Y < h) foreach (var c in P.On(r.T.Id)) { double x = X(c.Start), cw = c.Dur * Z; if (x > w) break; if (x + cw < 0) continue; One(g, r, c, x, cw, w, fps, open); }
            Rule(g, w, h, fps); if (box is Rect q) g.DrawRectangle(Ui.Hex("#20FF8A1F"), Pen("#FF8A1F", 1), q); if (snapAt is int s) g.DrawRectangle(Brushes.White, null, new Rect(Math.Round(X(s)), RULER, 1, h)); if (drop is (int df, int dn, Row dr)) g.DrawRectangle(Ui.Hex("#50FF8A1F"), Pen("#FF8A1F", 1), R(X(df), dr.Y, Math.Max(3, dn * Z), dr.H - 1));
        }
        static Rect R(double x, double y, double w, double h) { double a = Math.Round(x), b = Math.Round(x + w); return new Rect(a, y, Math.Max(0, b - a), Math.Max(0, h)); }
        void One(DrawingContext g, Row r, Clip c, double x, double w, double W_, double fps, Dictionary<string, string> open)
        {
            double y = r.Y + 1, h = r.H - 3; var all = R(x, y, Math.Max(1, w - 1), h); x = all.X; bool sel = E.Sel.Contains(c.Id), txt = r.T.Kind == "text"; var m = P.MediaOf(c); double left = Math.Max(all.X, 0), right = Math.Min(all.Right, W_);
            g.PushClip(new RectangleGeometry(new Rect(left, y, Math.Max(1, right - left), h))); bool dim = c.Disabled || r.T.Hidden || r.T.Muted && r.T.Kind == "audio"; if (dim) g.PushOpacity(.35);
            g.DrawRectangle(c.Color != null ? Ui.Hex(c.Color) : Ui.Hex(r.T.Kind == "audio" ? "#1F3A33" : txt ? "#3F3558" : m != null ? "#2C3642" : "#383838"), null, all); double top = txt ? h : 17; if (c.Color != null && !txt) g.DrawRectangle(Ui.Hex("#28000000"), null, new Rect(all.X, y + top, all.Width, Math.Max(0, h - top)));
            if (m != null && r.T.Kind == "video" && w > 6) { double wv = m.HasAudio && !c.Silent && h > 50 ? 14 : 0; Thumbs(g, c, m, x, y + top, w, h - top - wv, W_, fps); if (wv > 0) Wave(g, c, m, x, y + h - wv, w, wv, W_, fps, waveS); }
            if (r.T.Kind == "audio") Wave(g, c, m, x, y + top, w, h - top, W_, fps, waveB); if (m == null && c.Text == null && r.T.Kind == "video" && w > 8 && h > top + 6) g.DrawRectangle(null, dash, new Rect(x + 2.5, y + top + 1.5, w - 6, h - top - 4)); if (m == null && c.Media != null) g.DrawRectangle(Ui.Hex("#80802020"), null, all);
            if (c.Trans != null) { double tw = c.TransDur * Z; g.DrawGeometry(wipe, null, Poly(new Point(x, y + h), new Point(x + tw, y + top), new Point(x + tw, y + h))); g.DrawLine(white, new Point(x, y + h), new Point(x + tw, y + top)); }
            if (c.FadeIn > 0) g.DrawGeometry(dark, null, Poly(new Point(x, y + top), new Point(x + c.FadeIn * Z, y + top), new Point(x, y + h))); if (c.FadeOut > 0) g.DrawGeometry(dark, null, Poly(new Point(all.Right, y + top), new Point(all.Right - c.FadeOut * Z, y + top), new Point(all.Right, y + h)));
            bool req = open.TryGetValue(c.Id, out var st); if (right - left > 14)
            {
                if (!txt) g.DrawRectangle(shade, null, new Rect(x, y, all.Width, 17)); var name = c.Text != null ? c.Text.Text.Replace("\n", " ") : E.NameOf(c); if (m != null && m.Kind != "image" && Math.Abs(c.Speed - 1) > .001) name += $"  {Math.Round(c.Speed * 100)}%"; if (c.Reverse) name += " ◀"; double tx = left + 5 + (req ? 12 : 0), room = right - tx - 3;
                if (room > 26) { var t = Txt(lane, name, light, 12, room); g.DrawText(t, new Point(Math.Round(tx), Math.Round(txt ? y + (h - t.Height) / 2 : y + (17 - t.Height) / 2))); }
            }
            if (req) g.DrawEllipse(StateBrush(st), null, new Point(left + 9, y + 8.5), 4, 4);
            if (sel && c.Keys != null) foreach (var k in c.Keys.Values.SelectMany(v => v).Select(k => k.F).Distinct()) { double kx = x + k * Z; g.DrawGeometry(Ui.B("Acc"), null, Poly(new Point(kx, y + h - 10), new Point(kx + 4.5, y + h - 5.5), new Point(kx, y + h - 1), new Point(kx - 4.5, y + h - 5.5))); }
            if (sel && w > 40 && !txt) foreach (var fx in new[] { x + c.FadeIn * Z, all.Right - c.FadeOut * Z }) g.DrawRectangle(Brushes.White, null, new Rect(Math.Max(x + 1, Math.Min(all.Right - 8, fx - 3)), y + top + 1, 7, 7));
            if (dim) g.Pop(); g.Pop(); bool fl = flash.Contains(c.Id); if (sel || fl) g.DrawRectangle(null, sel ? selPen : flashPen, new Rect(all.X + 1, y + 1, Math.Max(1, all.Width - 2), Math.Max(1, h - 2)));
        }
        static void Shine(DrawingContext g, double x, double y, double w, double h, double W_) { double a = Math.Max(0, x), b = Math.Min(W_, x + w); if (b > a) g.DrawRectangle(Ui.Shine(W_), null, new Rect(a, y, b - a, h)); }
        public void Beat() => lane.InvalidateVisual();
        void Thumbs(DrawingContext g, Clip c, Media m, double x, double y, double w, double h, double W_, double fps)
        {
            if (h < 6) return; if (E.Lib.Thumbs(m) == null) { if (E.Lib.Coming(m, 't')) Shine(g, x, y, w, h, W_); return; } double tw = h * 16 / 9; for (int i = Math.Max(0, (int)Math.Floor(-x / tw)); i * tw < w && x + i * tw < W_; i++) { var p = E.Lib.Cell(m, M.SourceFrame(c, Math.Min(c.Dur - 1, i * tw / Z)) / fps); if (p != null) g.DrawImage(p, new Rect(x + i * tw, y, tw, h)); }
        }
        void Wave(DrawingContext g, Clip c, Media m, double x, double y, double w, double h, double W_, double fps, Brush b)
        {
            var d = E.Lib.Wave(m); if (d == null && h > 3 && E.Lib.Coming(m, 'w')) Shine(g, x, y, w, h, W_); if (d == null || h < 4) return; int a = (int)Math.Max(0, Math.Floor(-x)), z = (int)Math.Min(w, W_ - x); double amp = Math.Pow(10, M.Prop(c, "gain", 0) / 20) * h / 255, s0 = M.SourceFrame(c, a / Z) / fps * 100; var geo = new StreamGeometry();
            using (var s = geo.Open()) for (int i = a; i < z; i++) { double s1 = M.SourceFrame(c, (i + 1) / Z) / fps * 100, lo = Math.Min(s0, s1), hi = Math.Max(s0, s1); s0 = s1; int j = Math.Max(0, (int)lo), e = Math.Min(d.Length, Math.Max(j + 1, (int)Math.Ceiling(hi))), q = Math.Max(1, (e - j) / 40), v = 0; for (; j < e; j += q) if (d[j] > v) v = d[j]; double k = Math.Max(1, Math.Min(h, v * amp)), y0 = y + (h - k) / 2, x0 = x + i; s.BeginFigure(new Point(x0, y0), true, true); s.LineTo(new Point(x0 + 1, y0), false, false); s.LineTo(new Point(x0 + 1, y0 + k), false, false); s.LineTo(new Point(x0, y0 + k), false, false); }
            geo.Freeze(); g.DrawGeometry(b, null, geo);
        }
        void Rule(DrawingContext g, double w, double h, double fps)
        {
            g.DrawRectangle(Ui.B("Hd"), null, new Rect(0, 0, w, RULER)); var steps = new[] { 1, 2, 5, 10, fps, fps * 2, fps * 5, fps * 10, fps * 30, fps * 60, fps * 120, fps * 300, fps * 600, fps * 1800 }.Select(v => (int)Math.Round(v)).ToArray(); int st = steps.FirstOrDefault(s => s * Z >= 84), sub; if (st == 0) st = steps[steps.Length - 1]; sub = steps.FirstOrDefault(s => st % s == 0 && s * Z >= 7); if (sub == 0) sub = st;
            for (int f = (int)Math.Floor(sx / sub) * sub; X(f) < w; f += sub) { double x = Math.Round(X(f)) + .5; bool big = f % st == 0; g.DrawLine(tick, new Point(x, big ? 14 : 19), new Point(x, RULER)); if (big) g.DrawText(Txt(lane, M.Short(f, fps), Ui.Hex("#B5B5B5"), 11), new Point(x + 4, 1)); }
            if (E.Range is (int a, int b)) g.DrawRectangle(Ui.B("Acc"), null, R(X(a), RULER - 4, (b - a) * Z, 3));
            foreach (var m in P.Markers.Values) { double x = X(m.At); if (x < -8 || x > w + 8) continue; if (m.Kind == "beat") { g.DrawRectangle(Ui.Hex("#806CC391"), null, new Rect(Math.Round(x), RULER - 5, 1, 5)); continue; } var br = Ui.Hex(m.Color ?? "#6cc391"); g.DrawGeometry(br, null, Poly(new Point(x - 5, 11), new Point(x + 5, 11), new Point(x + 5, 17), new Point(x, 23), new Point(x - 5, 17))); if (m.Label != "") g.DrawText(Txt(lane, m.Label, br, 11, 160), new Point(x + 8, 9)); }
        }

        /* ---------- pointing ---------- */
        Row At(double y) => rows.FirstOrDefault(r => y >= r.Y && y < r.Y + r.H);
        Hit Find(Point p)
        {
            double x = p.X, y = p.Y; if (y < RULER) return new Hit { X = x, Y = y, Ruler = true, Mark = P.Markers.Values.Where(m => m.Kind != "beat" && Math.Abs(X(m.At) - x) < 7).OrderBy(m => Math.Abs(X(m.At) - x)).FirstOrDefault() }; var r = At(y); var o = new Hit { X = x, Y = y, R = r }; if (r == null) return o; var L = P.On(r.T.Id); double f = F(x); int i = L.FindIndex(k => f >= k.Start && f < k.End);
            if (i < 0) { var n = L.FirstOrDefault(k => Math.Abs(X(k.Start) - x) < EDGE || Math.Abs(X(k.End) - x) < EDGE); if (n != null) { o.C = n; o.Edge = Math.Abs(X(n.Start) - x) < EDGE ? "in" : "out"; } return o; }
            var c = o.C = L[i]; double a = X(c.Start), b = X(c.End), edge = Math.Min(EDGE, (b - a) / 4), top = r.Y + 18; if (E.Sel.Contains(c.Id) && b - a > 40 && r.T.Kind != "text" && y >= top && y < top + 10) { if (Math.Abs(x - a - c.FadeIn * Z) < 6 && (c.FadeIn > 0 || x - a > 1)) { o.Fade = "fadeIn"; return o; } if (Math.Abs(b - c.FadeOut * Z - x) < 6) { o.Fade = "fadeOut"; return o; } }
            if (c.Trans != null && y > top + 10 && x >= a && x <= a + c.TransDur * Z + 5) { o.Trans = true; if (Math.Abs(x - a - c.TransDur * Z) < 5) return o; } if (x - a < edge) o.Edge = "in"; else if (b - x < edge) o.Edge = "out"; return o;
        }
        void Hover(Point p) { var h = Find(p); lane.Cursor = h.Ruler ? Cursors.Arrow : Tool == "cut" ? Cursors.Cross : Tool == "slip" ? (h.C != null ? Cursors.SizeWE : Cursors.Arrow) : h.Fade != null ? Cursors.Hand : h.Trans && h.Edge == null && Math.Abs(h.X - X(h.C.Start + h.C.TransDur)) < 5 ? Cursors.SizeWE : h.Edge != null ? Cursors.SizeWE : Cursors.Arrow; }
        int SnapTo(double f, HashSet<string> skip = null) { snapAt = null; if (!Snap || noSnap) return (int)Math.Round(f); double best = 9 / Z; int? at = null; void See(int v) { double d = Math.Abs(v - f); if (d < best) { best = d; at = v; } } See(E.Player.Frame); See(0); foreach (var c in E.Doc.Clips.Values) if (skip == null || !skip.Contains(c.Id)) { See(c.Start); See(c.End); } foreach (var m in P.Markers.Values) See(m.At); if (E.Range is (int a, int b)) { See(a); See(b); } if (at is int r) { snapAt = r; return r; } return (int)Math.Round(f); }
        /// Snap whichever of several edges is closest; gives the frame offset to use.
        int SnapDelta(double d, IEnumerable<int> edges, HashSet<string> skip) { int? best = null, mark = null; foreach (var e in edges) { int s = SnapTo(e + d, skip); if (snapAt != null && (best == null || Math.Abs(s - e - d) < Math.Abs(best.Value - d))) { best = s - e; mark = snapAt; } } snapAt = mark; return best ?? (int)Math.Round(d); }

        /// Everything that starts with a press. move and up get the pointer; tests drive the same path.
        Action<Point> move; Action up;
        void Begin(Action<Point> m, Action u = null) { busy = true; move = p => { if (p.X < 0) Scroll(-12 / Z); else if (p.X > W) Scroll(12 / Z); m(p); }; up = () => { move = null; up = null; busy = false; u?.Invoke(); Redraw(); }; }
        public void Down(Point p, MouseButton button = MouseButton.Left, int clicks = 1)
        {
            var h = Find(p); var doc = E.Doc; if (button == MouseButton.Right) { Menu(h); return; } if (button == MouseButton.Middle) { double s0 = sx, v0 = sy; Begin(q => { sx = Math.Max(0, s0 - (q.X - p.X) / Z); sy = Math.Max(0, Math.Min(Math.Max(0, total - lane.ActualHeight + 20), v0 - (q.Y - p.Y))); Redraw(); }); return; } if (button != MouseButton.Left) return;
            if (clicks == 2 && h.C != null) { if (h.C.Text != null) { E.Shell.Right("prop"); E.Insp.FocusText(); } else if (h.C.Media != null) E.Src.Open(h.C.Media, h.C); return; }
            if (h.Mark != null) { int? to = null; Begin(q => { if (to == null && Math.Abs(q.X - p.X) < 3) return; noSnap = Ui.Alt; to = Math.Max(0, SnapTo(F(q.X))); E.Preview(new[] { Editor.Op("setMarker", "id", h.Mark.Id, "at", to) }); }, () => { snapAt = null; if (to is int t) E.Commit(L.T("표시"), Editor.Op("setMarker", "id", h.Mark.Id, "at", t)); else E.Jump(h.Mark.At); }); return; }
            if (h.Ruler) { void Go(Point q) { noSnap = !Ui.Shift; E.Player.Seek(SnapTo(F(q.X))); snapAt = null; } Go(p); Begin(Go); return; }
            if (Tool == "cut") { noSnap = Ui.Alt; int at = SnapTo(F(h.X)); snapAt = null; if (h.C != null) E.Commit(L.T("자르기"), Ui.Shift ? Editor.Op("split", "at", at) : Editor.Op("split", "at", at, "id", h.C.Id)); return; }
            if (h.C == null) { if (!Ui.Shift) E.Select(new string[0]); var had = new HashSet<string>(E.Sel); Begin(q => { var b = new Rect(p, q); box = b; var ids = new HashSet<string>(had); foreach (var r in rows) if (r.Y < b.Bottom && r.Y + r.H > b.Y && !r.T.Locked) foreach (var k in P.On(r.T.Id)) if (X(k.Start) < b.Right && X(k.End) > b.X) ids.Add(k.Id); E.Select(ids, false, true); }, () => { box = null; E.Select(E.Sel.ToList()); }); return; }
            bool many = Ui.Shift || Ui.Ctrl && h.Edge == null; List<string> Flip() { var s = new HashSet<string>(E.Sel); if (!s.Remove(h.C.Id)) s.Add(h.C.Id); return s.ToList(); } if (Ui.Shift) { E.Select(Flip()); return; } if (!many && !E.Sel.Contains(h.C.Id)) E.Select(new[] { h.C.Id });
            if (!doc.Clips.TryGetValue(h.C.Id, out var c) || doc.Tracks[c.Track].Locked) { App.Win.Toast(L.Err("Track \"" + doc.Tracks[h.C.Track].Name + "\" is locked"), "bad"); return; }
            List<J> ops = null; string label = ""; void Show(IEnumerable<J> o, string l) { ops = o.ToList(); label = l; E.Preview(ops); lane.InvalidateVisual(); } void End() { snapAt = null; if (ops != null) E.Commit(L.T(label), ops); else E.Preview(null); } double Df(Point q) => (q.X - p.X) / Z; bool Moved(Point q) => Math.Abs(q.X - p.X) > 3 || Math.Abs(q.Y - p.Y) > 6; J Set(string k, object v) => Editor.Op("setClip", "id", c.Id, k, v);
            if (h.Fade != null) { bool fin = h.Fade == "fadeIn"; Begin(q => { int v = Math.Max(0, Math.Min(c.Dur, (int)Math.Round((fin ? c.FadeIn : c.FadeOut) + Df(q) * (fin ? 1 : -1)))); Show(new[] { Set(h.Fade, v == 0 ? null : (object)v) }, fin ? "점점 나타남" : "점점 사라짐"); }, End); return; }
            if (h.Trans && Math.Abs(h.X - X(c.Start + c.TransDur)) < 5) { Begin(q => Show(new[] { Set("transition", J.Obj("type", c.Trans, "dur", Math.Max(1, Math.Min(c.Dur, (int)Math.Round(c.TransDur + Df(q)))))) }, "전환"), End); return; }
            if (Tool == "slip") { if (c.Media != null) Begin(q => Show(new[] { Editor.Op("slip", "id", c.Id, "by", -Math.Round(Df(q)) * (c.Reverse ? -1 : 1) * c.Speed) }, "속 옮기기"), End); return; }
            if (h.Edge != null)
            {
                bool inn = h.Edge == "in"; var L_ = doc.On(c.Track); var other = inn ? L_.FirstOrDefault(k => k.End == c.Start) : L_.FirstOrDefault(k => k.Start == c.End); bool ripple = Tool == "ripple"; var skip = new HashSet<string> { c.Id };
                Begin(q => { if (!Moved(q) && ops == null) return; noSnap = Ui.Alt; int to = SnapTo((inn ? c.Start : c.End) + Df(q), skip); if ((Tool == "roll" || Ui.Ctrl) && other != null) Show(new[] { Editor.Op("roll", "left", inn ? other.Id : c.Id, "right", inn ? c.Id : other.Id, "to", to) }, "경계 옮기기"); else Show(new[] { Editor.Op("trim", "id", c.Id, "edge", h.Edge, "to", to, "ripple", ripple) }, ripple ? "당겨 다듬기" : "길이"); E.Shell.Hint.Text = M.Timecode(Math.Abs(to - (inn ? c.End : c.Start)), doc.Fps); }, End); return;
            }
            var cs = E.Sel.Where(i => doc.Clips.ContainsKey(i) && !doc.Tracks[doc.Clips[i].Track].Locked).Select(i => doc.Clips[i]).ToList(); if (!cs.Contains(c)) cs.Add(c); var idset = new HashSet<string>(cs.Select(k => k.Id)); var edges = cs.SelectMany(k => new[] { k.Start, k.End }).Distinct().ToList(); var lanes = doc.Pictures.AsEnumerable().Reverse().Concat(doc.Sounds).ToList(); int first = cs.Min(k => k.Start);
            Begin(q =>
            {
                if (ops == null && !Moved(q)) return; noSnap = false; bool alt = Ui.Alt; int delta = Math.Max(-first, SnapDelta(Df(q), edges, alt ? null : idset)); var over = At(q.Y); var map = new Dictionary<string, J>();
                if (over != null && over.T.Id != c.Track) { int i = lanes.FindIndex(k => k.Id == c.Track), j = lanes.FindIndex(k => k.Id == over.T.Id); foreach (var k in cs.Select(v => v.Track).Distinct()) { int n = lanes.FindIndex(v => v.Id == k) + j - i; if (n >= 0 && n < lanes.Count && lanes[n].Kind == doc.Tracks[k].Kind && !lanes[n].Locked) map[k] = J.Of(lanes[n].Id); else { map.Clear(); break; } } }
                var mode = Ui.Ctrl ? "insert" : "overwrite"; if (alt) Show(cs.Select(k => Editor.CopyOp(k, map.TryGetValue(k.Track, out var t) ? t.Str() : k.Track, k.Start + delta, mode)), "복제"); else if (delta == 0 && map.Count == 0) { ops = null; E.Preview(null); lane.InvalidateVisual(); } else Show(new[] { Editor.Op("move", "ids", idset.ToList(), "delta", delta, "trackMap", new J(map), "mode", mode) }, "배치");
            }, () => { if (ops == null && many) E.Select(Flip()); else if (ops == null && E.Sel.Count > 1) E.Select(new[] { h.C.Id }); End(); });
        }
        public void Move(Point p) { if (move != null) move(p); else Hover(p); }
        public void Up() => up?.Invoke();
        void Menu(Hit h)
        {
            int f = Math.Max(0, (int)Math.Floor(F(h.X))); if (h.Mark != null) { Menus.Open(E, lane, E.MarkerMenu(h.Mark)); return; } if (h.Ruler) { Menus.Open(E, lane, E.RulerMenu(f)); return; }
            if (h.C != null) { if (!E.Sel.Contains(h.C.Id)) E.Select(new[] { h.C.Id }); Menus.Open(E, lane, h.Trans && h.Edge == null ? E.TransitionMenu(h.C) : E.ClipMenu(h.C, f)); return; } Menus.Open(E, lane, E.LaneMenu(h.R?.T.Id, f));
        }
        public void Wheel(Point p, int d) { if (Ui.Ctrl || Ui.Alt) Zoom(Z * Math.Exp(d * .0022), p.X); else if (Ui.Shift || total <= lane.ActualHeight) Scroll(-d / Z); else { sy = Math.Max(0, Math.Min(total - lane.ActualHeight + 20, sy - d * .5)); Redraw(); } }
        public Point Where(string clip) { var c = P.Clips[clip]; var r = rows.First(k => k.T.Id == c.Track); return new Point(X(c.Start + c.Dur / 2.0), r.Y + r.H - 8); } public Point Spot(double frame, double y) => new Point(X(frame), y);

        /* ---------- dropping media ---------- */
        void Aim(DragEventArgs e) { var ids = Bin.Dragged(e.Data); var p = e.GetPosition(lane); var m = ids.Count > 0 && E.Doc.Media.TryGetValue(ids[0], out var x) ? x : null; var kind = m?.Kind == "audio" ? "audio" : "video"; var r = At(p.Y); if (r == null || r.T.Kind != kind || r.T.Locked) { var R_ = rows.Where(k => k.T.Kind == kind && !k.T.Locked).ToList(); r = kind == "audio" ? R_.FirstOrDefault() : R_.LastOrDefault(); } if (r == null) { drop = null; return; } int n = ids.Where(E.Doc.Media.ContainsKey).Sum(i => { double v = E.Doc.Frames(i); return double.IsInfinity(v) ? (int)(P.Fps * 3) : (int)v; }); noSnap = false; drop = (Math.Max(0, SnapDelta(F(p.X), n > 0 ? new[] { 0, n } : new[] { 0 }, null)), n, r); }
        class Lane : FrameworkElement
        {
            readonly Timeline t; public Lane(Timeline x) { t = x; ClipToBounds = true; Focusable = true; FocusVisualStyle = null; AllowDrop = true; }
            protected override void OnRender(DrawingContext g) => t.Draw(g);
            protected override void OnMouseDown(MouseButtonEventArgs e) { Focus(); t.E.Focus = "prg"; if (e.ChangedButton == MouseButton.Right) return; t.Down(e.GetPosition(this), e.ChangedButton, e.ClickCount); if (t.move != null) Ui.Drag(this, e, m => t.Move(m.GetPosition(this)), t.Up); e.Handled = true; }
            protected override void OnMouseRightButtonUp(MouseButtonEventArgs e) { t.Down(e.GetPosition(this), MouseButton.Right); e.Handled = true; }
            protected override void OnMouseMove(MouseEventArgs e) { if (t.move == null) t.Hover(e.GetPosition(this)); }
            protected override void OnMouseWheel(MouseWheelEventArgs e) { t.Wheel(e.GetPosition(this), e.Delta); e.Handled = true; }
            protected override void OnDragOver(DragEventArgs e) { t.Aim(e); e.Effects = t.drop == null ? DragDropEffects.None : DragDropEffects.Copy; e.Handled = true; InvalidateVisual(); }
            protected override void OnDragLeave(DragEventArgs e) { t.drop = null; t.snapAt = null; InvalidateVisual(); }
            protected override async void OnDrop(DragEventArgs e) { t.Aim(e); var d = t.drop; t.drop = null; t.snapAt = null; InvalidateVisual(); e.Handled = true; if (d == null) return; var mode = Ui.Ctrl ? "insert" : "overwrite"; var ids = Bin.Dragged(e.Data); if (e.Data.GetData(DataFormats.FileDrop) is string[] files) ids = await t.E.Import(files); if (ids.Count > 0) await t.E.Place(ids, d.Value.F, mode, d.Value.R.T.Id); }
        }
        class Mini : FrameworkElement
        {
            readonly Timeline t; public Mini(Timeline x) { t = x; ClipToBounds = true; }
            protected override void OnRender(DrawingContext g) { double w = ActualWidth, h = ActualHeight; g.DrawRectangle(Ui.Hex("#121212"), null, new Rect(0, 0, w, h)); double k = w / t.Len, q = (h - 2) / Math.Max(1, t.rows.Count); for (int i = 0; i < t.rows.Count; i++) { var b = Ui.Hex(t.rows[i].T.Kind == "audio" ? "#2F6B58" : t.rows[i].T.Kind == "text" ? "#6A5A96" : "#5B6B7D"); foreach (var c in t.P.On(t.rows[i].T.Id)) g.DrawRectangle(b, null, new Rect(c.Start * k, 1 + i * q, Math.Max(1, c.Dur * k - .5), Math.Max(1, q - .5))); } g.DrawRectangle(Ui.Hex("#14FFFFFF"), Pen("#FF8A1F", 1), new Rect(Math.Min(w - 4, t.sx * k) + .5, .5, Math.Max(3, Math.Min(w - 1 - t.sx * k, t.W / t.Z * k)), h - 1)); g.DrawRectangle(Ui.B("Acc"), null, new Rect(t.E.Player.Frame * k, 0, 1, h)); }
            protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { void Go(MouseEventArgs m) { t.sx = Math.Max(0, m.GetPosition(this).X / ActualWidth * t.Len - t.W / t.Z / 2); t.Redraw(); } Go(e); Ui.Drag(this, e, Go); }
        }
        class Heads : FrameworkElement
        {
            readonly Timeline t; public Heads(Timeline x) { t = x; ClipToBounds = true; ToolTipService.SetInitialShowDelay(this, 500); }
            static readonly double S = 22; List<(string Icon, string Tip, bool On, string Key)> Marks(Track k) { var o = new List<(string, string, bool, string)>(); if (k.Kind != "audio") o.Add((k.Hidden ? "eyeoff" : "eye", "숨기기", k.Hidden, "hidden")); if (k.Kind != "text") { o.Add((k.Muted ? "mute" : "vol", "소리 끄기", k.Muted, "muted")); o.Add(("S", "이 트랙만 듣기", k.Solo, "solo")); } o.Add((k.Locked ? "lock" : "unlock", "잠그기", k.Locked, "locked")); return o; }
            protected override void OnRender(DrawingContext g)
            {
                double w = ActualWidth; g.DrawRectangle(Ui.B("Pan"), null, new Rect(0, 0, w, ActualHeight)); foreach (var r in t.rows) { g.DrawRectangle(Ui.Hex("#202020"), null, new Rect(0, r.Y, w - 1, Math.Max(0, r.H - 1))); g.DrawRectangle(Ui.Hex(r.T.Kind == "audio" ? "#3C8C73" : r.T.Kind == "text" ? "#7E6BB5" : "#6D8197"), null, new Rect(0, r.Y, 3, Math.Max(0, r.H - 1))); double cy = r.Y + Math.Min(15, (r.H - 1) / 2); var ms = Marks(r.T); double x = w - 5 - ms.Count * S; var n = Txt(this, r.T.Name, Ui.B(r.T.Locked ? "Mute" : "Ink"), 12, Math.Max(10, x - 12), true); g.DrawText(n, new Point(10, Math.Round(cy - n.Height / 2))); foreach (var m in ms) { var b = m.On ? (m.Key == "muted" || m.Key == "hidden" ? Ui.B("Req") : Ui.B("Acc")) : Ui.Hex("#8A8A8A"); if (m.Icon == "S") { var s = Txt(this, "S", b, 12, 0, true); g.DrawText(s, new Point(Math.Round(x + (S - s.Width) / 2), Math.Round(cy - s.Height / 2))); } else Icons.Draw(g, m.Icon, x + 3.5, cy - 7.5, 15, b); x += S; } if (r.T.Gain != 0 && r.H > 40) g.DrawText(Txt(this, (r.T.Gain > 0 ? "+" : "") + r.T.Gain.ToString("0.#") + " dB", Ui.B("Mute"), 11), new Point(10, r.Y + 26)); }
                g.DrawRectangle(Ui.B("Hd"), null, new Rect(0, 0, w, RULER)); Icons.Draw(g, "vtrack", w - 5 - S * 2 + 3, 4, 16, Ui.B("Ink")); Icons.Draw(g, "atrack", w - 5 - S + 3, 4, 16, Ui.B("Ink"));
            }
            (Row R, int I, bool Grip) Hit(Point p) { if (p.Y < RULER) return (null, p.X > ActualWidth - 5 - S ? 1 : p.X > ActualWidth - 5 - S * 2 ? 0 : -1, false); foreach (var q in t.rows) if (Math.Abs(q.Y + q.H - 1 - p.Y) < 4) return (q, -1, true); var r = t.At(p.Y); if (r == null) return (null, -1, false); int n = Marks(r.T).Count; double x = p.X - (ActualWidth - 5 - n * S); bool line = Math.Abs(p.Y - r.Y - Math.Min(15, r.H / 2)) < 12; return (r, line && x >= 0 && x < n * S ? (int)(x / S) : -1, false); }
            protected override void OnMouseMove(MouseEventArgs e) { var (r, i, g) = Hit(e.GetPosition(this)); Cursor = g ? Cursors.SizeNS : Cursors.Arrow; var tip = r == null ? (i == 0 ? L.T("영상 트랙 추가") : i == 1 ? L.T("소리 트랙 추가") : null) : i >= 0 ? L.T(Marks(r.T)[i].Tip) : null; if (!Equals(ToolTip, tip)) ToolTip = tip; }
            protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
            {
                var p = e.GetPosition(this); var (r, i, g) = Hit(p); if (r == null) { if (i >= 0) t.E.Run(i == 0 ? "vtrack" : "atrack"); return; } if (g) { int h = 0; Ui.Drag(this, e, m => { h = (int)Math.Max(24, Math.Min(220, r.H + m.GetPosition(this).Y - p.Y)); t.E.Preview(new[] { Editor.Op("setTrack", "id", r.T.Id, "height", h) }); }, () => { if (h > 0) t.E.Commit(L.T("높이"), Editor.Op("setTrack", "id", r.T.Id, "height", h)); }); return; }
                if (i >= 0) { var m = Marks(r.T)[i]; t.E.Commit(L.T(m.Tip), Editor.Op("setTrack", "id", r.T.Id, m.Key, !m.On)); } else if (e.ClickCount == 2) t.E.RenameTrack(r.T.Id);
            }
            protected override void OnMouseRightButtonUp(MouseButtonEventArgs e) { var (r, _, _) = Hit(e.GetPosition(this)); if (r != null) Menus.Open(t.E, this, t.E.TrackMenu(r.T.Id)); else Menus.Open(t.E, this, new object[] { "vtrack", "ttrack", "atrack", "cleantr" }); e.Handled = true; }
            protected override void OnMouseWheel(MouseWheelEventArgs e) { t.Wheel(new Point(0, 0), e.Delta); }
        }
    }

    /// Sound level while playing
    public class Vu : FrameworkElement
    {
        readonly Editor E; readonly DispatcherTimer t = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) }; double l, r, pl, pr; public Vu(Editor e) { E = e; t.Tick += (s, a) => { l = Math.Max(Db(E.Player.MeterL), l - .03); r = Math.Max(Db(E.Player.MeterR), r - .03); pl = Math.Max(l, pl - .006); pr = Math.Max(r, pr - .006); InvalidateVisual(); if (!E.Playing && l + r + pl + pr <= 0) t.Stop(); }; }
        static double Db(float v) => Math.Max(0, Math.Min(1, (20 * Math.Log10(Math.Max(1e-6, v)) + 48) / 51)); public void Run(bool on) { if (on) t.Start(); }
        protected override void OnRender(DrawingContext g)
        {
            double h = ActualHeight - 8; g.DrawRectangle(Ui.B("Pan"), null, new Rect(0, 0, ActualWidth, ActualHeight)); if (h < 10) return; for (int i = 0; i < 2; i++) { double v = i == 0 ? l : r, p = i == 0 ? pl : pr, x = 5 + i * 10; g.DrawRectangle(Ui.Hex("#262626"), null, new Rect(x, 4, 8, h)); foreach (var (a, b, c) in new[] { (0, .7, "#6CC391"), (.7, .94, "#D9A441"), (.94, 1, "#FF5B45") }) if (v > a) { double y = Math.Min(v, b); g.DrawRectangle(Ui.Hex(c), null, new Rect(x, 4 + h - y * h, 8, (y - a) * h)); } if (p > 0) g.DrawRectangle(Brushes.White, null, new Rect(x, 4 + h - p * h, 8, 1)); }
        }
    }
}
