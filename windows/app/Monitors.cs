using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SynapseAnimaticStudio
{
    /// Shows the frames of a player
    class Screen : Image
    {
        byte[] buf; int w, h, due; WriteableBitmap bmp; readonly object gate = new object(); public int Shown = -1, Count;
        public Screen(Player p) { Stretch = Stretch.Fill; RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.Linear); SnapsToDevicePixels = true; p.Show = (px, W, H, f) => { lock (gate) { if (buf == null || buf.Length != px.Length) buf = new byte[px.Length]; Buffer.BlockCopy(px, 0, buf, 0, W * H * 4); w = W; h = H; Shown = f; Count++; } if (Interlocked.Exchange(ref due, 1) == 0) Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(Flush)); }; }
        void Flush() { due = 0; lock (gate) { if (buf == null) return; if (bmp == null || bmp.PixelWidth != w || bmp.PixelHeight != h) Source = bmp = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgr32, null); bmp.WritePixels(new Int32Rect(0, 0, w, h), buf, w * 4, 0); } }
    }

    /// The program monitor: the finished picture, handles to move the selected clip, pins of requests
    public class ProgramView : DockPanel
    {
        readonly Editor E; readonly Screen img; readonly Over over; readonly Canvas area = new Canvas { Background = Ui.Hex("#0B0B0B"), ClipToBounds = true }; readonly TextBox tc = new TextBox { Width = 92, FontSize = 14, FontWeight = FontWeights.SemiBold, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Foreground = Ui.B("Acc") }; readonly TextBlock info = Ui.Text("", "Mute"), len = Ui.Text("", "Mute"), zoomT = Ui.Text("", "Mute", 11); Rect stage; Vector pan;
        public int Zoom = Prefs.Get("zoom").Int(), Quality = Math.Max(1, Prefs.Get("quality").Int(1)); public bool Safe = Prefs.Get("safe").True, Pinning; public Int32 Drawn => img.Count; public int ShownFrame => img.Shown;
        public ProgramView(Editor e, FrameworkElement transport)
        {
            E = e; Background = Ui.B("Pan"); LastChildFill = true; PreviewMouseDown += (s, a) => E.Focus = "prg"; img = new Screen(e.Player); over = new Over(this); area.Children.Add(img); area.Children.Add(over); area.SizeChanged += (s, a) => Layout(); info.HorizontalAlignment = HorizontalAlignment.Center; info.Margin = new Thickness(8, 0, 8, 0); len.HorizontalAlignment = HorizontalAlignment.Right; len.Margin = new Thickness(0, 0, 10, 0);
            var line = Ui.Grid("28", "110 * auto auto"); tc.Margin = new Thickness(6, 2, 0, 2); zoomT.Margin = new Thickness(0, 0, 12, 0); zoomT.Cursor = Cursors.Hand; zoomT.MouseLeftButtonUp += (s, a) => Menus.Open(E, zoomT, new object[] { E.ZoomMenu(), E.QualityMenu(), "safe" }); line.Add(tc.At(0, 0), info.At(0, 1), zoomT.At(0, 2), len.At(0, 3)); this.Add(transport.Dock(Dock.Bottom), line.Dock(Dock.Bottom), area);
            tc.GotKeyboardFocus += (s, a) => tc.Dispatcher.BeginInvoke(new Action(tc.SelectAll)); tc.KeyDown += (s, a) => { if (a.Key == Key.Escape) { a.Handled = true; Leave(); } if (a.Key != Key.Enter) return; a.Handled = true; Go(tc.Text); Leave(); }; tc.LostKeyboardFocus += (s, a) => Frame(E.Fr); tc.ToolTip = L.T("시간을 적고 Enter. +12, -1s처럼 옮길 만큼만 적어도 됩니다");
        }
        /// Full screen: the bars show only while the mouse is near the bottom
        public void Bare(bool on) { foreach (var i in new[] { 0, 1 }) Children[i].Visibility = on ? Visibility.Collapsed : Visibility.Visible; MouseMove -= Near; if (on) MouseMove += Near; Layout(); }
        void Near(object s, MouseEventArgs e) { bool near = e.GetPosition(this).Y > ActualHeight - 90; foreach (var i in new[] { 0, 1 }) Children[i].Visibility = near ? Visibility.Visible : Visibility.Collapsed; }
        void Leave() { Frame(E.Fr); E.Tl.Focus(); Keyboard.ClearFocus(); App.Win.Focus(); }
        public void Go(string v) { v = v.Trim(); bool rel = v.StartsWith("+") || v.StartsWith("-"); if (M.ParseTimecode(rel ? v.Substring(1) : v, E.Fps) is int f) E.Jump(rel ? E.Fr + (v[0] == '-' ? -f : f) : f); }
        double Dpi => PresentationSource.FromVisual(this)?.CompositionTarget.TransformToDevice.M11 ?? 1;
        public void Layout()
        {
            double w = area.ActualWidth, h = area.ActualHeight; over.Width = w; over.Height = h; if (w < 10 || h < 10) return; double a = (double)E.View.W / E.View.H, sw, sh; if (Zoom == 0) { sw = Math.Min(w - 16, (h - 16) * a); sh = sw / a; pan = new Vector(); } else { sw = E.View.W * Zoom / 100.0 / Dpi; sh = sw / a; pan = new Vector(Math.Max(-Math.Max(0, sw - w) / 2 - 40, Math.Min(Math.Max(0, sw - w) / 2 + 40, pan.X)), Math.Max(-Math.Max(0, sh - h) / 2 - 40, Math.Min(Math.Max(0, sh - h) / 2 + 40, pan.Y))); }
            stage = new Rect(Math.Round((w - sw) / 2 + pan.X), Math.Round((h - sh) / 2 + pan.Y), Math.Max(2, Math.Round(sw)), Math.Max(2, Math.Round(sh))); Canvas.SetLeft(img, stage.X); Canvas.SetTop(img, stage.Y); img.Width = stage.Width; img.Height = stage.Height;
            double pw = Math.Min(stage.Width * Dpi, E.View.W) / Quality; E.Player.Size((int)Math.Round(pw), (int)Math.Round(pw / a)); zoomT.Text = (Zoom == 0 ? Math.Round(stage.Width * Dpi / E.View.W * 100) : Zoom) + "%" + (Quality > 1 ? " · 1/" + Quality : ""); Redraw();
        }
        public void SetZoom(int z) { Zoom = z; Prefs.Set("zoom", z); Layout(); } public void SetQuality(int q) { Quality = q; Prefs.Set("quality", q); Layout(); }
        public void Redraw() => over.InvalidateVisual();
        public void Frame(int f) { if (!tc.IsKeyboardFocused) tc.Text = M.Timecode(f, E.Fps); len.Text = M.Timecode(E.View.Length, E.Fps); var c = E.Top(f); info.Text = c == null ? "" : E.NameOf(c); if (E.Playing && (c == null || c.Media == null) != over.Blank) Redraw(); }
        public void State() { E.Shell.Bars(); Redraw(); }
        public void PinMode(bool on) { E.Player.Stop(); Pinning = on; over.Cursor = on ? Cursors.Cross : Cursors.Arrow; E.Shell.Bars(); E.Shell.Hint.Text = on ? L.T("화면에서 가리킬 곳을 누르세요. Esc: 그만두기") : ""; }

        (Clip C, int K)? One() { if (E.Sel.Count != 1) return null; if (!E.View.Clips.TryGetValue(E.Sel.First(), out var c)) return null; int f = E.Fr; return E.TrackOf(c).Kind != "audio" && (c.Media != null || c.Text != null) && f >= c.Start && f < c.End ? (c, f - c.Start) : ((Clip, int)?)null; }
        /// Where a clip is, in parts of the frame: middle, size, angle
        (double X, double Y, double W, double H, double R) Box(Clip c, int k) { double W = E.View.W, H = E.View.H; double V(string n) => M.Prop(c, n, k); var m = E.View.MediaOf(c); double w = m?.W > 0 ? m.W : W, h = m?.H > 0 ? m.H : H, f = c.Text != null || c.Fit == "fill" ? 0 : c.Fit == "cover" ? Math.Max(W / w, H / h) : Math.Min(W / w, H / h); return (.5 + V("x") / 100, .5 + V("y") / 100, (f > 0 ? w * f : W) * V("scale") / 100 / W, (f > 0 ? h * f : H) * V("scale") / 100 / H, V("rot")); }
        Point S(double x, double y) => new Point(stage.X + x * stage.Width, stage.Y + y * stage.Height);

        class Over : FrameworkElement
        {
            readonly ProgramView v; Editor E => v.E; public bool Blank; Action<Point> move; Action up; public Over(ProgramView x) { v = x; ClipToBounds = true; AllowDrop = true; }
            Point[] Corners() { if (!(v.One() is (Clip c, int k))) return null; var b = v.Box(c, k); var m = v.S(b.X, b.Y); double a = b.R * Math.PI / 180, hw = b.W * v.stage.Width / 2, hh = b.H * v.stage.Height / 2, cs = Math.Cos(a), sn = Math.Sin(a); Point P(double x, double y) => new Point(m.X + x * cs - y * sn, m.Y + x * sn + y * cs); return new[] { P(-hw, -hh), P(hw, -hh), P(hw, hh), P(-hw, hh), P(0, -hh - 26), m }; }
            protected override void OnRender(DrawingContext g)
            {
                g.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight)); var st = v.stage; int f = E.Fr; var top = E.Top(f); Blank = top == null || top.Media == null; if (st.Width < 4) return; bool cmp = E.Player.Compare != null;
                if (top != null && top.Media == null && top.Text == null && !cmp) { g.DrawRectangle(null, new Pen(Ui.Hex("#555555"), 1) { DashStyle = DashStyles.Dash }, Rect.Inflate(st, -12, -12)); var t = Timeline.Txt(this, top.Label == "" ? L.T("빈 샷") : top.Label, Ui.B("Ink"), 18, st.Width - 60, true); var n = Timeline.Txt(this, top.Note, Ui.B("Mute"), 13); n.MaxTextWidth = Math.Max(40, st.Width * .7); n.MaxTextHeight = Math.Max(20, st.Height * .5); n.TextAlignment = TextAlignment.Center; double y = st.Y + (st.Height - t.Height - n.Height - 8) / 2; g.DrawText(t, new Point(st.X + (st.Width - t.Width) / 2, y)); g.DrawText(n, new Point(st.X + st.Width * .15, y + t.Height + 8)); }
                if (cmp) { g.DrawText(Timeline.Txt(this, L.T("비교하는 것"), Brushes.White, 12, 0, true), new Point(st.X + 10, st.Y + 8)); g.DrawText(Timeline.Txt(this, L.T("지금"), Brushes.White, 12, 0, true), new Point(st.X + st.Width / 2 + 10, st.Y + 8)); }
                if (v.Safe) foreach (var s in new[] { .05, .1 }) g.DrawRectangle(null, new Pen(Ui.Hex("#80FFFFFF"), 1), new Rect(Math.Round(st.X + st.Width * s) + .5, Math.Round(st.Y + st.Height * s) + .5, Math.Round(st.Width * (1 - 2 * s)), Math.Round(st.Height * (1 - 2 * s))));
                if (E.Playing) return; if (!cmp && Corners() is Point[] c) { var p = new Pen(Ui.B("Acc"), 1.5); for (int i = 0; i < 4; i++) g.DrawLine(p, c[i], c[(i + 1) % 4]); g.DrawLine(p, new Point((c[0].X + c[1].X) / 2, (c[0].Y + c[1].Y) / 2), c[4]); for (int i = 0; i < 5; i++) g.DrawEllipse(i < 4 ? Brushes.White : Ui.B("Acc"), new Pen(Ui.B("Dark"), 1), c[i], 5, 5); }
                foreach (var r in E.View.Requests.Values) if (r.Pin && r.State != "done" && (r.Clips.Length > 0 ? r.Clips.Any(i => E.View.Clips.TryGetValue(i, out var k) && f >= k.Start && f < k.End) : Math.Abs((r.At ?? 0) - f) < 12)) Pin(g, v.S(r.PinX, r.PinY), Timeline.StateBrush(r.State)); if (E.Reqs.Pin is Point q) Pin(g, v.S(q.X, q.Y), Ui.B("Req"));
            }
            static void Pin(DrawingContext g, Point p, Brush b) { g.DrawEllipse(null, new Pen(Ui.B("Dark"), 5), p, 11, 11); g.DrawEllipse(null, new Pen(b, 2.5), p, 11, 11); g.DrawEllipse(b, null, p, 3, 3); }
            void PickAt(Point p) { double x = (p.X - v.stage.X) / v.stage.Width, y = (p.Y - v.stage.Y) / v.stage.Height; var l = E.View.Layers(E.Fr).AsEnumerable().Reverse().FirstOrDefault(k => { if (E.TrackOf(k.C).Locked) return false; var b = v.Box(k.C, k.K); return Math.Abs(x - b.X) <= b.W / 2 && Math.Abs(y - b.Y) <= (k.C.Text != null ? .12 : b.H / 2); }); E.Select(l == null ? new string[0] : new[] { l.C.Id }); }
            public void Down(Point p, MouseButton b, int clicks)
            {
                var st = v.stage; if (b == MouseButton.Middle) { var p0 = v.pan; move = q => { if (v.Zoom == 0) return; v.pan = p0 + (q - p); v.Layout(); }; up = () => { }; return; } if (b != MouseButton.Left) return;
                if (v.Pinning) { E.Reqs.Pin = new Point(Math.Round(Math.Max(0, Math.Min(1, (p.X - st.X) / st.Width)), 4), Math.Round(Math.Max(0, Math.Min(1, (p.Y - st.Y) / st.Height)), 4)); v.PinMode(false); E.Shell.Right("req"); E.Reqs.Write(); v.Redraw(); return; }
                var c = Corners(); if (c == null || E.Playing || E.Player.Compare != null || !(v.One() is (Clip k, int kf))) { PickAt(p); return; } int h = -1; for (int i = 0; i < 5; i++) if ((c[i] - p).Length < 10) h = i; if (clicks == 2 && k.Text != null) { E.Shell.Right("prop"); E.Insp.FocusText(); return; }
                double V(string n) => M.Prop(k, n, kf); double x0 = V("x"), y0 = V("y"), s0 = V("scale"), r0 = V("rot"), d0 = Math.Max(1, (p - c[5]).Length), a0 = Math.Atan2(p.Y - c[5].Y, p.X - c[5].X); List<J> ops = null; double Q(double n) => Math.Round(n, 2);
                move = q =>
                {
                    var d = q - p; if (ops == null && d.Length < 4) return; if (h == 4) { double a = r0 + (Math.Atan2(q.Y - c[5].Y, q.X - c[5].X) - a0) * 180 / Math.PI; if (Ui.Shift) a = Math.Round(a / 15) * 15; ops = E.Insp.PropOps("rot", Q(a)).ToList(); } else if (h >= 0) ops = E.Insp.PropOps("scale", Q(Math.Max(1, s0 * (q - c[5]).Length / d0))).ToList();
                    else { double x = x0 + d.X / st.Width * 100, y = y0 + d.Y / st.Height * 100; if (Ui.Shift) { if (Math.Abs(d.X) > Math.Abs(d.Y)) y = y0; else x = x0; } if (!Ui.Alt) { if (Math.Abs(x) < 1) x = 0; if (Math.Abs(y) < 1) y = 0; } ops = E.Insp.PropOps("x", Q(x)).Concat(E.Insp.PropOps("y", Q(y))).ToList(); } E.Preview(ops);
                }; up = () => { if (ops != null) E.Commit(L.T("화면"), ops); else PickAt(p); };
            }
            public void Go(Point p) => move?.Invoke(p); public void Up() { var u = up; move = null; up = null; u?.Invoke(); }
            protected override void OnMouseDown(MouseButtonEventArgs e) { E.Focus = "prg"; App.Win.Focus(); if (e.ChangedButton == MouseButton.Right) return; Down(e.GetPosition(this), e.ChangedButton, e.ClickCount); if (move != null) Ui.Drag(this, e, m => Go(m.GetPosition(this)), Up); e.Handled = true; }
            protected override void OnMouseRightButtonUp(MouseButtonEventArgs e) { Menus.Open(E, this, E.ScreenMenu()); e.Handled = true; }
            protected override void OnMouseMove(MouseEventArgs e) { if (move != null || v.Pinning) return; var c = Corners(); var p = e.GetPosition(this); int h = -1; if (c != null && !E.Playing) for (int i = 0; i < 5; i++) if ((c[i] - p).Length < 10) h = i; Cursor = h == 4 ? Cursors.Hand : h == 0 || h == 2 ? Cursors.SizeNWSE : h > 0 ? Cursors.SizeNESW : Cursors.Arrow; }
            protected override void OnMouseWheel(MouseWheelEventArgs e) { if (Ui.Ctrl) { var z = new[] { 0, 25, 50, 100, 200, 400 }; int now = v.Zoom == 0 ? (int)Math.Round(v.stage.Width * v.Dpi / E.View.W * 100) : v.Zoom; int n = e.Delta > 0 ? z.Where(x => x > now).DefaultIfEmpty(400).Min() : z.Where(x => x < now).DefaultIfEmpty(0).Max(); v.SetZoom(n); } else if (v.Zoom != 0) { v.pan += Ui.Shift ? new Vector(e.Delta / 2.0, 0) : new Vector(0, e.Delta / 2.0); v.Layout(); } else E.Jump(E.Fr - Math.Sign(e.Delta)); e.Handled = true; }
            protected override void OnDragOver(DragEventArgs e) { e.Effects = Bin.Dragged(e.Data).Count > 0 ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; }
            protected override async void OnDrop(DragEventArgs e) { e.Handled = true; var ids = Bin.Dragged(e.Data); if (e.Data.GetData(DataFormats.FileDrop) is string[] f) ids = await E.Import(f); if (ids.Count > 0) await E.Place(ids, E.Fr, Ui.Ctrl ? "insert" : "overwrite"); }
        }
        public void Press(double x, double y, double x2, double y2, int clicks = 1) { Point P(double a, double b) => S(a, b); over.Down(P(x, y), MouseButton.Left, clicks); over.Go(P(x2, y2)); over.Up(); }
        public Point Handle(int i) { var b = Box(One().Value.C, One().Value.K); return new Point(b.X + (i == 1 || i == 2 ? b.W / 2 : -b.W / 2), b.Y + (i > 1 ? b.H / 2 : -b.H / 2)); }
    }

    /// The source viewer: one file, with in and out points to put on the timeline
    public class SourceView : DockPanel
    {
        readonly Editor E; Player P; Screen img; readonly Border box = new Border { Background = Ui.Hex("#0B0B0B") }; readonly TextBlock name = Ui.Text("", "Mute"), tc = Ui.Text("", "Ink", 13, true), none = Ui.Text(L.T("미디어에서 골라 두 번 누르세요"), "Mute", wrap: true); readonly Strip strip; public string Id; public int A, B, N; Media m;
        public bool Ready => Id != null && E.View.Media.ContainsKey(Id); public int Frame => P?.Frame ?? 0;
        public SourceView(Editor e, FrameworkElement buttons, FrameworkElement use)
        {
            E = e; Background = Ui.B("Pan"); strip = new Strip(this) { Height = 46, Margin = new Thickness(6, 0, 6, 2) }; none.HorizontalAlignment = HorizontalAlignment.Center; none.Margin = new Thickness(16); box.Child = none; name.Margin = new Thickness(10, 0, 8, 0); name.HorizontalAlignment = HorizontalAlignment.Right; tc.Margin = new Thickness(8, 0, 0, 0); var line = Ui.Grid("28", "auto *").Add(tc.At(0, 0), name.At(0, 1)); this.Add(use.Dock(Dock.Bottom), buttons.Dock(Dock.Bottom), strip.Dock(Dock.Bottom), line.Dock(Dock.Bottom), box);
            box.SizeChanged += (s, a) => Layout(); box.MouseRightButtonUp += (s, a) => { Menus.Open(E, box, E.SourceMenu()); a.Handled = true; }; PreviewMouseDown += (s, a) => { E.Focus = "src"; App.Win.Focus(); }; box.MouseLeftButtonDown += (s, a) => { if (a.ClickCount == 2) Toggle(); else if (Ready) Dragging(a); };
        }
        void Dragging(MouseButtonEventArgs a) { var p = a.GetPosition(box); var from = a; bool gone = false; MouseEventHandler mv = null; MouseButtonEventHandler up = null; mv = (s, m) => { if (gone || (m.GetPosition(box) - p).Length < 6) return; gone = true; box.MouseMove -= mv; Bin.Start(box, new[] { Id }); }; up = (s, m) => { box.MouseMove -= mv; box.MouseUp -= up; }; box.MouseMove += mv; box.MouseUp += up; }
        public void Open(string id, Clip clip = null, int? k = null)
        {
            E.Shell.Left("src"); m = E.View.Media[id]; if (id != Id)
            {
                Pause(); Id = id; N = m.Kind == "image" ? (int)Math.Round(E.Fps * 3) : Math.Max(1, (int)Math.Floor(m.Duration * E.Fps + 1e-6)); A = 0; B = N; if (P == null) { P = new Player(E.Lib); int due = 0; void Later() { if (Interlocked.Exchange(ref due, 1) == 0) Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(() => { due = 0; Show(); })); } P.Moved = f => Later(); P.State = Later; P.Trouble = n => Dispatcher.BeginInvoke(new Action(() => App.Win.Toast(L.T("읽지 못한 파일: {0}", n), "bad"))); img = new Screen(P); }
                bool snd = m.Kind == "audio"; int W = m.W > 0 ? m.W : 1280, H = m.H > 0 ? m.H : 720; P.Set(new Project(J.Obj("name", m.Name, "settings", J.Obj("width", W, "height", H, "fps", E.Fps, "sampleRate", E.View.Rate), "media", J.Obj(id, m.D), "tracks", J.Obj("t", J.Obj("kind", snd ? "audio" : "video", "order", 0)), "clips", J.Obj("c", J.Obj("track", "t", "media", id, "start", 0, "dur", N, "in", 0, "span", N))))); box.Child = snd ? (UIElement)Centre(m.Name) : img; Layout();
            }
            if (clip != null) { A = Math.Max(0, Math.Min(N - 1, (int)Math.Round(clip.In))); B = Math.Max(A + 1, Math.Min(N, (int)Math.Round(clip.In + clip.Span))); P.Seek(k == null ? A : (int)Math.Round(M.SourceFrame(clip, k.Value))); } name.Text = m.Name; name.ToolTip = m.Path; E.Focus = "src"; Show(); E.Shell.Bars();
        }
        static TextBlock Centre(string s) { var t = Ui.Text(s, "Mute", wrap: true); t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(16); return t; }
        void Layout() { if (P == null || m == null || m.Kind == "audio" || box.ActualWidth < 20) return; double a = m.W > 0 && m.H > 0 ? (double)m.W / m.H : 16 / 9.0, w = Math.Min(box.ActualWidth - 12, (box.ActualHeight - 12) * a); if (w < 4) return; img.Width = Math.Round(w); img.Height = Math.Round(w / a); double d = PresentationSource.FromVisual(this)?.CompositionTarget.TransformToDevice.M11 ?? 1; P.Size((int)(img.Width * d), (int)(img.Height * d)); }
        void Show() { if (!Ready) return; if (stopAt is int s && P.Playing > 0 && P.Frame >= s) { stopAt = null; P.Stop(); } tc.Text = M.Timecode(P.Frame, E.Fps) + "   [" + M.Short(B - A, E.Fps) + "]"; strip.InvalidateVisual(); E.Shell.PlayIcon(); }
        int? stopAt; public bool IsPlaying => P != null && P.Playing != 0;
        public bool Toggle() { if (!Ready) return false; if (IsPlaying) P.Stop(); else { E.Player.Stop(); P.Volume = E.Player.Volume; stopAt = P.Frame >= A && P.Frame < B - 1 && B < N ? B : (int?)null; P.Play(1); } return true; }
        public void Pause() { P?.Stop(); } public bool Step(int d) { if (!Ready) return false; P.Stop(); P.Seek(P.Frame + d); return true; }
        public void MarkIn() { A = Math.Min(P.Frame, B - 1); Show(); } public void MarkOut() { B = Math.Max(P.Frame + 1, A + 1); Show(); } public void ClearMarks() { A = 0; B = N; Show(); }
        public void Redraw() => strip.InvalidateVisual(); public void Close() => P?.Close(); public Player Playing => P;
        public async void Use(string mode) { if (!Ready) return; int dur = B - A; var kind = m.Kind == "audio" ? "audio" : "video"; var tr = E.Selected.FirstOrDefault(c => E.TrackOf(c).Kind == kind)?.Track; int at = E.Fr; if (await E.Place(new[] { Id }, at, mode, tr, m.Kind == "image" ? J.Obj("dur", dur) : J.Obj("in", A, "dur", dur, "span", dur)) != null) E.Player.Seek(at + dur); }
        class Strip : FrameworkElement
        {
            readonly SourceView v; public Strip(SourceView x) { v = x; ClipToBounds = true; }
            protected override void OnRender(DrawingContext g)
            {
                double w = ActualWidth, h = ActualHeight; g.DrawRectangle(Ui.Hex("#121212"), null, new Rect(0, 0, w, h)); if (!v.Ready || w < 10) return; double k = w / v.N; var lib = v.E.Lib;
                if (v.m.Kind != "audio") { double tw = h * 16 / 9; for (double x = 0; x < w; x += tw) { var p = lib.Cell(v.m, x / w * v.m.Duration); if (p != null) g.DrawImage(p, new Rect(x, 0, tw, h)); } } else if (lib.Wave(v.m) is byte[] d) { var b = Ui.Hex("#58B795"); for (int x = 0; x < w; x++) { int a = (int)(x / w * d.Length), z = Math.Min(d.Length, Math.Max(a + 1, (int)((x + 1) / w * d.Length))), q = Math.Max(1, (z - a) / 30), t = 0; for (; a < z; a += q) t = Math.Max(t, d[a]); double y = Math.Max(1, t / 255.0 * h * .95); g.DrawRectangle(b, null, new Rect(x, (h - y) / 2, 1, y)); } }
                g.DrawRectangle(Ui.Hex("#B0000000"), null, new Rect(0, 0, v.A * k, h)); g.DrawRectangle(Ui.Hex("#B0000000"), null, new Rect(v.B * k, 0, Math.Max(0, w - v.B * k), h)); g.DrawRectangle(null, new Pen(Ui.B("Acc"), 2), new Rect(v.A * k + 1, 1, Math.Max(2, (v.B - v.A) * k - 2), h - 2)); g.DrawRectangle(Brushes.White, null, new Rect(Math.Round(v.Frame * k), 0, 1.5, h));
            }
            protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { if (!v.Ready) return; double k = ActualWidth / v.N, x0 = e.GetPosition(this).X; int on = Math.Abs(x0 - v.A * k) < 7 ? 1 : Math.Abs(x0 - v.B * k) < 7 ? 2 : 0; void Go(MouseEventArgs m) { int f = Math.Max(0, Math.Min(v.N, (int)Math.Round(m.GetPosition(this).X / k))); if (on == 1) v.A = Math.Min(f, v.B - 1); if (on == 2) v.B = Math.Max(f, v.A + 1); v.P.Seek(on == 2 ? v.B - 1 : f); } Go(e); Ui.Drag(this, e, Go); }
            protected override void OnMouseRightButtonUp(MouseButtonEventArgs e) { Menus.Open(v.E, this, v.E.SourceMenu()); e.Handled = true; }
        }
    }
}
