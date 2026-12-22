using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SynapseAnimaticStudio
{
    /// Notes for Claude, and what Claude answered
    public class Requests : DockPanel
    {
        static readonly string[] TAGS = { "다른 장면으로", "더 길게", "더 짧게", "움직임 줄이기", "움직임 키우기", "색 바꾸기", "싱크 맞추기" }; static readonly Dictionary<string, string> state = new Dictionary<string, string> { ["open"] = "보냄", ["doing"] = "작업 중", ["review"] = "확인해 주세요", ["done"] = "완료" }; static readonly string[] order = { "review", "open", "doing", "done" };
        readonly Editor E; readonly TextBlock target = Ui.Text("", "Ink", 0, true); readonly TextBox txt = new TextBox { Tag = L.T("무엇을 바꿀까요?"), AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 64, MaxHeight = 200, VerticalContentAlignment = VerticalAlignment.Top, Padding = new Thickness(4, 3, 4, 3), Margin = new Thickness(0, 6, 0, 6) }; readonly List<System.Windows.Controls.Primitives.ToggleButton> tags; readonly Button pinB; readonly StackPanel list = new StackPanel(); readonly ScrollViewer scroll; Point? pin; string sig; bool showDone;
        public Point? Pin { get => pin; set { pin = value; Update(); } } public int Open { get; private set; }
        public Requests(Editor e)
        {
            E = e; Background = Ui.B("Pan"); var wrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) }; tags = TAGS.Select(t => new System.Windows.Controls.Primitives.ToggleButton { Content = L.T(t), Tag = t, Margin = new Thickness(0, 0, 4, 4), Focusable = false }).ToList(); foreach (var t in tags) wrap.Children.Add(t);
            pinB = Ui.Button("", () => { if (pin != null) { Pin = null; E.Prg.Redraw(); } else E.Run("pin"); }); var send = Ui.Button(L.T("요청 남기기"), Send, "Go"); var row = Ui.Grid("26", "auto 6 *").Add(pinB.At(0, 0), send.At(0, 2)); var top = Ui.Col(target, txt, wrap, row); top.Margin = new Thickness(10, 10, 10, 12); scroll = Ui.Scroll(list); this.Add(new Border { Child = top, BorderBrush = Ui.B("Bg"), BorderThickness = new Thickness(0, 0, 0, 1) }.Dock(System.Windows.Controls.Dock.Top), scroll);
            txt.PreviewKeyDown += (s, a) => { if (a.Key == Key.Enter && !Ui.Shift) { a.Handled = true; Send(); } else if (a.Key == Key.Escape) { a.Handled = true; App.Win.Focus(); } };
        }
        List<string> Targets() { var s = E.Sel.Where(E.View.Clips.ContainsKey).ToList(); if (s.Count > 0) return s; var c = E.Top(E.Fr); return c == null ? s : new List<string> { c.Id }; }
        public void Write() => txt.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, new Action(() => txt.Focus()));
        async void Send() { var r = await E.Commit(L.T("요청"), Editor.Op("addRequest", "clips", Targets(), "text", txt.Text.Replace("\r\n", "\n").Trim(), "tags", tags.Where(t => t.IsChecked == true).Select(t => L.T((string)t.Tag)).ToList(), "pin", pin is Point p ? J.Obj("x", p.X, "y", p.Y) : null, "at", E.Fr)); if (r == null) return; txt.Text = ""; foreach (var t in tags) t.IsChecked = false; pin = null; Update(); E.Prg.Redraw(); }
        public void Update()
        {
            var ids = Targets(); var name = ids.Count == 0 ? L.T("전체 영상") : string.Join(", ", ids.Take(4).Select(E.NameOf)) + (ids.Count > 4 ? " +" + (ids.Count - 4) : ""); if (target.Text != name) target.Text = name; pinB.Content = L.T(pin != null ? "위치 지우기" : "위치 찍기");
            var p = E.View; var s = string.Join("|", p.Requests.Values.Select(r => r.D.ToString() + string.Join(",", r.Clips.Select(E.NameOf)))) + showDone; if (s == sig || list.IsKeyboardFocusWithin) return; sig = s; int At(Request r) => r.Clips.Length > 0 && p.Clips.TryGetValue(r.Clips[0], out var c) ? c.Start : r.At ?? 0;
            var all = p.Requests.Values.OrderBy(r => Array.IndexOf(order, r.State)).ThenBy(At).ToList(); Open = all.Count(r => r.State != "done"); E.Shell.Count(Open); list.Children.Clear(); if (all.Count == 0) { var t = Ui.Text(L.T("아직 요청이 없습니다. 클립을 고르고 바꿀 점을 적으면 클로드가 읽습니다."), "Mute", wrap: true); t.Margin = new Thickness(10); list.Children.Add(t); }
            foreach (var r in all.Where(r => r.State != "done")) list.Children.Add(Card(r)); int done = all.Count - Open; if (done == 0) return; var b = Ui.Button(L.T("완료한 요청 {0}개", done), () => { showDone = !showDone; Update(); }, "Flat"); b.HorizontalContentAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(5, 6, 5, 6); list.Children.Add(b); if (showDone) foreach (var r in all.Where(r => r.State == "done")) list.Children.Add(Card(r));
        }
        void Set(Request r, params object[] kv) { sig = null; E.Commit(L.T("요청"), J.Obj(kv).With("op", "setRequest").With("id", r.Id)); }
        void Go(Request r) { var c = r.Clips.Where(E.View.Clips.ContainsKey).ToList(); if (c.Count > 0) E.Select(c); var first = c.Count > 0 ? E.View.Clips[c[0]] : null; E.Jump(r.At is int a && (first == null || a >= first.Start && a < first.End) ? a : first?.Start ?? 0); }
        public object[] CardMenu(Request r) => new object[] { new Act { Label = "여기로 가기", Icon = "next", Do = () => Go(r) }, null, new Act { Label = "완료", Icon = "check", Off = r.State == "done", Do = () => Set(r, "state", "done") }, new Act { Label = "다시 요청", Icon = "undo", Off = r.State == "open", Do = () => Set(r, "state", "open") }, new Act { Label = "복사", Icon = "copy", Do = () => { try { Clipboard.SetText(r.Text); } catch (System.Runtime.InteropServices.COMException x) { Editor.Bad(x); } } }, null, new Act { Label = "지우기", Icon = "del", Do = () => { sig = null; E.Commit(L.T("요청"), Editor.Op("removeRequest", "id", r.Id)); } } };
        FrameworkElement Card(Request r)
        {
            var head = Ui.Grid("22", "14 * auto"); head.Cursor = Cursors.Hand; head.Background = Brushes.Transparent; head.Add(new Ellipse { Width = 8, Height = 8, Fill = Timeline.StateBrush(r.State), HorizontalAlignment = HorizontalAlignment.Left }.At(0, 0), Ui.Text(r.Clips.Length > 0 ? string.Join(", ", r.Clips.Select(E.NameOf)) : L.T("전체 영상"), bold: true).At(0, 1), Ui.Text(L.T(state.TryGetValue(r.State, out var n) ? n : r.State), "Mute").At(0, 2)); head.MouseLeftButtonUp += (s, e) => Go(r); var b = new StackPanel { Margin = new Thickness(10, 7, 10, 10) }.Add(head);
            FrameworkElement Line(string t, string color) { var x = Ui.Text(t, color, wrap: true); x.Margin = new Thickness(14, 2, 0, 2); return x; } if (r.Tags.Length > 0) b.Add(Line(string.Join(", ", r.Tags), "Mute")); if (r.Text != "") b.Add(Line(r.Text, "Ink")); foreach (var (by, t) in r.Thread) b.Add(Line(L.T(by == "claude" ? "클로드" : "나") + ": " + t, by == "claude" ? "Rev" : "Ink"));
            var row = Ui.Grid("26", "auto * auto"); row.Margin = new Thickness(14, 6, 0, 0); if (r.State == "done") row.Add(Ui.Button(L.T("다시 요청"), () => Set(r, "state", "open")).At(0, 0)); else { if (r.State == "review") { var ok = Ui.Button(L.T("완료"), () => Set(r, "state", "done")); ok.Margin = new Thickness(0, 0, 6, 0); row.Add(ok.At(0, 0)); } var reply = new TextBox { Tag = L.T("다시 요청할 내용") }; reply.PreviewKeyDown += (s, e) => { if (e.Key == Key.Enter && reply.Text.Trim() != "") { e.Handled = true; var v = reply.Text.Trim(); App.Win.Focus(); Set(r, "state", "open", "reply", v); } else if (e.Key == Key.Escape) { e.Handled = true; reply.Text = ""; App.Win.Focus(); } }; var rm = Ui.IconButton("del", L.T("지우기"), () => { sig = null; E.Commit(L.T("요청"), Editor.Op("removeRequest", "id", r.Id)); }); rm.Margin = new Thickness(4, 0, -4, 0); row.Add(reply.At(0, 1), rm.At(0, 2)); } b.Add(row);
            var o = new Border { Child = b, BorderBrush = Ui.B("Bg"), BorderThickness = new Thickness(0, 0, 0, 1), Background = Brushes.Transparent }; o.MouseRightButtonUp += (s, e) => { e.Handled = true; Menus.Open(E, o, CardMenu(r)); }; return o;
        }
    }

    /// The main track as a storyboard: picture, title, what happens, words. Cards can be dragged into another order.
    public class Board : DockPanel
    {
        const string FMT = "SynapseAnimaticStudio.Card"; readonly Editor E; readonly WrapPanel wrap = new WrapPanel { Margin = new Thickness(10) }; string sig; double size = Prefs.Get("card").Num(236); readonly List<Action> pics = new List<Action>(); readonly Dictionary<string, Border> cards = new Dictionary<string, Border>();
        public Board(Editor e)
        {
            E = e; Background = Ui.B("Bg"); Visibility = Visibility.Collapsed; var bar = new DockPanel { Height = 32, Background = Ui.B("Hd") }; var z = new Bar(150, 460, 236, () => size, v => Size(v), v => { Size(v); Prefs.Set("card", v); }) { Width = 130, Margin = new Thickness(6, 0, 12, 0) }; var add = Ui.Button(L.T("빈 샷 추가"), () => E.Run("addshot"), "Flat", "shot"); add.Margin = new Thickness(6, 3, 0, 3); bar.Add(add.Dock(System.Windows.Controls.Dock.Left), z.Dock(System.Windows.Controls.Dock.Right), Ui.Text(L.T("카드 크기"), "Mute").Dock(System.Windows.Controls.Dock.Right), new Border()); this.Add(bar.Dock(System.Windows.Controls.Dock.Top), Ui.Scroll(wrap));
        }
        void Size(double v) { size = v; foreach (var c in cards.Values) Fit(c); } void Fit(Border c) { c.Width = size; ((FrameworkElement)((StackPanel)c.Child).Children[0]).Height = Math.Round((size - 2) * E.View.H / E.View.W); }
        public void Pictures() { if (IsVisible) foreach (var p in pics) p(); } public Border CardOf(string id) => cards[id];
        public void Move(Clip a, Clip to) { if (a.Id != to.Id) E.Commit(L.T("배치"), Editor.Op("move", "id", a.Id, "start", to.Start > a.Start ? to.Start - a.Dur : to.Start, "mode", "insert")); }
        public object[] CardMenu(Clip c) => new object[] { new Act { Label = "타임라인에서 보기", Icon = "edit", Do = () => { E.Shell.Work("edit"); E.Select(new[] { c.Id }); E.Jump(c.Start); } }, "req", null, "dup", "toggle", E.ColorMenu(), null, "addshot", "rdel" };
        public void Update(bool force = false)
        {
            var main = E.Main(); var L_ = main == null ? new List<Clip>() : E.View.On(main.Id); var s = string.Join("|", L_.Select(c => c.D.ToString())) + E.View.W + "x" + E.View.H + string.Join("|", E.View.Requests.Values.Select(r => r.Id + r.State)); if (!force && (s == sig || wrap.IsKeyboardFocusWithin)) { Mark(); return; }
            sig = s; wrap.Children.Clear(); pics.Clear(); cards.Clear(); int n = 0; if (L_.Count == 0) wrap.Children.Add(Ui.Text(L.T("아직 샷이 없습니다. 애니메틱을 불러오거나 빈 샷을 추가하세요."), "Mute")); foreach (var c in L_) { var b = Card(c, ++n); cards[c.Id] = b; Fit(b); wrap.Children.Add(b); } Mark();
        }
        void Mark() { foreach (var c in cards) c.Value.BorderBrush = Ui.B(E.Sel.Contains(c.Key) ? "Acc" : "Line"); }
        Border Card(Clip c, int n)
        {
            var img = new Image { Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; var m = E.View.MediaOf(c); void Pic() { if (m != null) img.Source = E.Lib.Cell(m, M.SourceFrame(c, c.Dur / 2.0) / E.Fps); } pics.Add(Pic); Pic(); var pic = new Grid { Background = Ui.Hex("#101010"), ClipToBounds = true, Cursor = Cursors.Hand }.Add(img); if (m == null) { var t = Ui.Text(c.Text?.Text ?? L.T("빈 샷"), "Mute"); t.HorizontalAlignment = HorizontalAlignment.Center; pic.Add(t); }
            var req = E.View.Requests.Values.Where(r => r.State != "done" && r.Clips.Contains(c.Id)).OrderBy(r => r.State == "open" ? 0 : 1).FirstOrDefault(); var head = Ui.Grid("22", "auto * auto auto"); head.Margin = new Thickness(7, 2, 7, 0); var num = Ui.Text(n.ToString(), bold: true); num.Margin = new Thickness(0, 0, 8, 0); head.Add(num.At(0, 0), Ui.Text(M.Short(c.Start, E.Fps), "Mute", 11).At(0, 1), Ui.Text((c.Dur / E.Fps).ToString("0.0", CultureInfo.InvariantCulture) + L.T("초"), "Mute", 11).At(0, 3)); if (req != null) head.Add(new Ellipse { Width = 8, Height = 8, Fill = Timeline.StateBrush(req.State), Margin = new Thickness(0, 0, 7, 0) }.At(0, 2));
            TextBox F(string key, string label, string value, double h) { var t = new TextBox { Text = value, Tag = L.T(label), BorderThickness = new Thickness(0), Background = Brushes.Transparent, MinHeight = h, Margin = new Thickness(2, 0, 2, 0) }; if (h > 26) { t.AcceptsReturn = true; t.TextWrapping = TextWrapping.Wrap; t.VerticalContentAlignment = VerticalAlignment.Top; t.MaxHeight = 120; t.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; t.Padding = new Thickness(4, 2, 4, 2); } else t.FontWeight = FontWeights.SemiBold; t.LostKeyboardFocus += (s, e) => { var v = t.Text.Replace("\r\n", "\n").Trim(); if (v != value) { value = v; E.Commit(L.T(label), Editor.Op("setClip", "id", c.Id, key, v == "" ? null : v)); } }; t.PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape || e.Key == Key.Enter && (h <= 26 || Ui.Ctrl)) { e.Handled = true; App.Win.Focus(); } }; return t; }
            var words = F("words", "가사·대사", c.Words, 38); words.Foreground = Ui.Hex("#C9C2B4"); var b = new Border { Background = Ui.B("Pan"), BorderThickness = new Thickness(1), Margin = new Thickness(5), AllowDrop = true, Child = Ui.Col(pic, head, F("label", "제목", c.Label, 26), F("note", "내용", c.Note, 52), words), Opacity = c.Disabled ? .5 : 1 };
            pic.MouseLeftButtonDown += (s, e) => { App.Win.Focus(); if (e.ClickCount == 2) { E.Shell.Work("edit"); return; } E.Jump(c.Start); E.Select(new[] { c.Id }); var p = e.GetPosition(pic); bool gone = false; Ui.Drag(pic, e, q => { if (gone || (q.GetPosition(pic) - p).Length < 6) return; gone = true; pic.ReleaseMouseCapture(); DragDrop.DoDragDrop(pic, new DataObject(FMT, c.Id), DragDropEffects.Move); }); };
            b.MouseRightButtonUp += (s, e) => { if (e.OriginalSource is DependencyObject o && Inside<TextBox>(o)) return; e.Handled = true; E.Select(new[] { c.Id }); Menus.Open(E, b, CardMenu(c)); }; b.DragOver += (s, e) => { bool ok = e.Data.GetDataPresent(FMT); e.Effects = ok ? DragDropEffects.Move : DragDropEffects.None; e.Handled = true; if (ok) b.BorderBrush = Brushes.White; }; b.DragLeave += (s, e) => Mark(); b.Drop += (s, e) => { Mark(); e.Handled = true; if (e.Data.GetData(FMT) is string id && E.Doc.Clips.TryGetValue(id, out var a)) Move(a, c); }; return b;
        }
        static bool Inside<T>(DependencyObject o) { while (o != null) { if (o is T) return true; o = o is Visual ? VisualTreeHelper.GetParent(o) : LogicalTreeHelper.GetParent(o); } return false; }
    }

    /// Every change, newest first, with a way back to any of them
    public class History : ScrollViewer
    {
        readonly Editor E; readonly StackPanel list = new StackPanel(); int last = -1; public History(Editor e) { E = e; Content = list; VerticalScrollBarVisibility = ScrollBarVisibility.Auto; Focusable = false; Background = Ui.B("Pan"); IsVisibleChanged += (s, a) => { if (IsVisible) Update(); }; }
        public object[] RowMenu(J h) { int n = h["steps"].Int(-1); return new object[] { new Act { Label = "여기까지 되돌리기", Icon = "undo", Off = n < 1, Do = () => E.Step("undo", n) }, new Act { Label = "이것까지 되돌리기", Icon = "undo", Off = n < 0, Do = () => E.Step("undo", n + 1) }, null, "undo", "redo" }; }
        public List<J> Rows = new List<J>();
        public async void Update()
        {
            if (last == E.Doc.Rev) return; last = E.Doc.Rev; try { Rows = (await Server.Get(E.P("history"))).ToList(); } catch (ServerError e) { Editor.Bad(e); return; } list.Children.Clear();
            foreach (var h in Rows) { bool ai = h["by"].Str() == "claude"; int n = h["steps"].Int(-1); var name = Ui.Text((h["undoes"].Is ? L.T("되돌림") + ": " : h["redoes"].Is ? L.T("다시 함") + ": " : "") + h["label"].Str(), n < 0 ? "Mute" : "Ink", bold: n == 0); var at = DateTime.TryParse(h["at"].Str(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var d) ? L.Ago(d) : ""; var g = Ui.Grid("18 16", "12 *").Add(new Ellipse { Width = 7, Height = 7, HorizontalAlignment = HorizontalAlignment.Left, Fill = n == 0 ? Ui.B("Acc") : ai ? Ui.B("Rev") : Ui.Hex("#5A5A5A") }.At(0, 0), name.At(0, 1), Ui.Text(L.T(ai ? "클로드" : "사용자") + " · " + at, ai ? "Rev" : "Mute", 11).At(1, 1)); g.Margin = new Thickness(10, 5, 10, 5); var b = new Border { Child = g, BorderBrush = Ui.B("Bg"), BorderThickness = new Thickness(0, 0, 0, 1), Background = Brushes.Transparent, ToolTip = n > 0 ? L.T("두 번 누르면 여기까지 되돌립니다") : null }; b.MouseEnter += (s, e) => b.Background = Ui.B("Hover"); b.MouseLeave += (s, e) => b.Background = Brushes.Transparent; b.MouseRightButtonUp += (s, e) => { e.Handled = true; Menus.Open(E, b, RowMenu(h)); }; b.MouseLeftButtonDown += (s, e) => { if (e.ClickCount == 2 && n > 0) E.Step("undo", n); }; list.Children.Add(b); }
        }
    }
}
