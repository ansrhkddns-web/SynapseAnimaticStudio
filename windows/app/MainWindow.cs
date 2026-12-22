using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SynapseAnimaticStudio
{
    /// The editing screen: menus, panels, timeline
    public class EditorView : Grid
    {
        readonly Editor E; public readonly TextBlock Save = Ui.Text("", "Mute"), Title = Ui.Text("", "Ink", 0, true), Stat = Ui.Text("", "Mute"), Hint = Ui.Text("", "Mute"), Who = Ui.Text("", "Rev"), Busy = Ui.Text("", "Acc"); readonly List<(string Id, Button B)> bars = new List<(string, Button)>(); readonly Dictionary<string, RadioButton> tabs = new Dictionary<string, RadioButton>(); readonly Grid body, right, left; readonly TextBlock badge = Ui.Text("", "Dark", 11, true); readonly Border badgeB; readonly DockPanel low; readonly FrameworkElement split; Bar vol; bool srcPlaying;
        public Button Tb(string id, bool label = false) { var c = E.Cmds[id]; var b = label ? Ui.Button(L.T(c.Label), () => E.Run(id), null, c.Icon) : Ui.IconButton(c.Icon, c.Tip, () => E.Run(id)); b.Focusable = false; b.ToolTip = c.Tip; b.Tag = id; ToolTipService.SetShowOnDisabled(b, true); bars.Add((id, b)); return b; }
        static FrameworkElement Line() => new Border { Width = 1, Height = 18, Background = Ui.B("Line"), Margin = new Thickness(5, 0, 5, 0) };
        RadioButton Tab(string group, string id, string label, Action go, string icon = null) { var r = new RadioButton { Style = Ui.S("Tab"), GroupName = group + E.Key, Content = icon == null ? (object)L.T(label) : Ui.Row(Pad(Icons.Make(icon, 15)), Ui.Text(L.T(label))), Focusable = false }; if (r.Content is StackPanel s) ((TextBlock)s.Children[1]).ClearValue(TextBlock.ForegroundProperty); r.Checked += (x, a) => go(); tabs[id] = r; return r; }
        static FrameworkElement Pad(FrameworkElement e) { e.Margin = new Thickness(0, 0, 6, 0); return e; }
        static GridSplitter Split(bool col) => new GridSplitter { Width = col ? 5 : double.NaN, Height = col ? double.NaN : 5, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch, Background = Ui.B("Bg"), Focusable = false, ResizeBehavior = GridResizeBehavior.PreviousAndNext };
        public EditorView(Editor e)
        {
            E = e; e.Shell = this; Background = Ui.B("Bg"); e.Tl = new Timeline(e); e.Bin = new Bin(e); e.Insp = new Inspector(e); e.Reqs = new Requests(e); e.Board = new Board(e); e.Hist = new History(e);
            vol = new Bar(0, 1, 1, () => E.Player.Volume, v => { E.Player.Volume = v; Bars(); }, v => { E.Player.Volume = v; Prefs.Set("mute", v == 0); Bars(); }) { Width = 74 }; vol.ToolTip = L.T("음량"); StackPanel Bar_(params UIElement[] k) { var s = Ui.Row(k); s.HorizontalAlignment = HorizontalAlignment.Center; return s; } FrameworkElement Strip(UIElement x) => new Border { Child = new Viewbox { Child = x, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly }, Height = 34 };
            e.Prg = new ProgramView(e, Strip(Bar_(Tb("markin"), Tb("markout"), Line(), Tb("first"), Tb("prev"), Tb("back"), Tb("play"), Tb("step"), Tb("next"), Tb("last"), Line(), Tb("loop"), Tb("pin"), Tb("safe"), Tb("still"), Tb("full"), Line(), Tb("mute"), vol))); FrameworkElement Gap(Button b) { b.Margin = new Thickness(0, 0, 4, 4); return b; } var use = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(8, 4, 4, 4) }.Add(Gap(Tb("insert", true)), Gap(Tb("over", true)), Gap(Tb("swap", true)), Gap(Tb("take", true)));
            e.Src = new SourceView(e, Strip(Bar_(Tb("markin"), Tb("markout"), Line(), Tb("back"), Tb("play"), Tb("step"))), use);
            // top
            Title.Cursor = Cursors.Hand; Title.MaxWidth = 340; Title.ToolTip = L.T("프로젝트 이름 바꾸기"); Title.MouseLeftButtonUp += (s, a) => E.Run("rename"); Save.Margin = new Thickness(10, 0, 14, 0); var ex = Ui.Button(L.T("내보내기"), () => E.Run("export"), "Go", "export"); ex.Focusable = false; ex.Margin = new Thickness(0, 4, 6, 4); ex.Padding = new Thickness(14, 0, 14, 0); var top = new DockPanel { Background = Ui.B("Hd") }; var home = Ui.IconButton("home", L.T("프로젝트 목록"), () => E.Run("projects")); home.Margin = new Thickness(4, 4, 2, 4);
            top.Add(home.Dock(System.Windows.Controls.Dock.Left), Menus.Bar(e).Dock(System.Windows.Controls.Dock.Left), ex.Dock(System.Windows.Controls.Dock.Right), Save.Dock(System.Windows.Controls.Dock.Right), Ui.Row(Tab("ws", "edit", "편집", () => Work("edit"), "edit"), Tab("ws", "board", "스토리보드", () => Work("board"), "board")).Dock(System.Windows.Controls.Dock.Right), Title); Title.HorizontalAlignment = HorizontalAlignment.Center;
            // panels
            Grid Stack(params UIElement[] k) => new Grid().Add(k); DockPanel Panel(UIElement tabs_, Grid content) => new DockPanel { Background = Ui.B("Pan") }.Add(new Border { Height = 30, Background = Ui.B("Hd"), Child = tabs_ }.Dock(System.Windows.Controls.Dock.Top), content); left = Stack(e.Bin, e.Src); right = Stack(e.Insp, e.Reqs, e.Hist); badgeB = new Border { Background = Ui.B("Req"), CornerRadius = new CornerRadius(7), Padding = new Thickness(5, 0, 5, 0), Margin = new Thickness(6, 0, 0, 0), Height = 15, MinWidth = 15, Child = badge, Visibility = Visibility.Collapsed }; badge.HorizontalAlignment = HorizontalAlignment.Center;
            var rq = Tab("r", "req", "요청", () => Right("req"), "request"); ((StackPanel)rq.Content).Children.Add(badgeB); body = Ui.Grid("*", "300 5 * 5 340"); body.ColumnDefinitions[0].MinWidth = 210; body.ColumnDefinitions[2].MinWidth = 320; body.ColumnDefinitions[4].MinWidth = 260;
            body.Add(Panel(Ui.Row(Tab("l", "bin", "미디어", () => Left("bin"), "film"), Tab("l", "src", "소스", () => Left("src"), "source")), left).At(0, 0), Split(true).At(0, 1), e.Prg.At(0, 2), Split(true).At(0, 3), Panel(Ui.Row(Tab("r", "prop", "속성", () => Right("prop"), "props"), rq, Tab("r", "hist", "기록", () => Right("hist"), "history")), right).At(0, 4));
            var tools = new DockPanel { Height = 32, Background = Ui.B("Hd") }.Add(Ui.Row(Line(), Tb("zout"), Tb("fit"), Tb("zin")).Dock(System.Windows.Controls.Dock.Right), Ui.Row(Tb("sel"), Tb("cut"), Tb("ripple"), Tb("roll"), Tb("slip"), Line(), Tb("snap"), Line(), Tb("undo"), Tb("redo"), Line(), Tb("split"), Tb("trimin"), Tb("trimout"), Tb("del"), Tb("rdel"), Line(), Tb("text"), Tb("addshot"), Tb("dissolve"), Tb("freeze"), Tb("marker"), Line(), Tb("req")));
            low = new DockPanel().Add(tools.Dock(System.Windows.Controls.Dock.Top), e.Tl); var foot = Ui.Grid("22", "* auto auto auto"); foot.Background = Ui.B("Hd"); Hint.Margin = new Thickness(10, 0, 10, 0); Who.Margin = new Thickness(0, 0, 18, 0); Who.Cursor = Cursors.Hand; Who.MouseLeftButtonUp += (s, a) => E.Run("export"); Stat.Margin = new Thickness(0, 0, 12, 0); Busy.Margin = new Thickness(0, 0, 18, 0); foot.Add(Hint.At(0, 0), Busy.At(0, 1), Who.At(0, 2), Stat.At(0, 3));
            foreach (var r in new[] { new GridLength(34), new GridLength(1, GridUnitType.Star), new GridLength(5), new GridLength(330), new GridLength(22) }) RowDefinitions.Add(new RowDefinition { Height = r }); RowDefinitions[1].MinHeight = 220; RowDefinitions[3].MinHeight = 130; split = Split(false); this.Add(top.At(0), body.At(1), split.At(2), low.At(3), e.Board.At(1, 0, 3), foot.At(4));
            foreach (var x in body.Children.OfType<GridSplitter>().Concat(new[] { (GridSplitter)split })) x.DragCompleted += (s, a) => Prefs.Set("layout", J.List(body.ColumnDefinitions[0].ActualWidth, body.ColumnDefinitions[4].ActualWidth, RowDefinitions[3].ActualHeight)); Place(Prefs.Get("layout")); Left("bin"); Right("prop"); Work("edit"); Bars();
        }
        void Place(J l) { body.ColumnDefinitions[0].Width = new GridLength(Math.Max(210, l[0].Num(300))); body.ColumnDefinitions[4].Width = new GridLength(Math.Max(260, l[1].Num(340))); RowDefinitions[3].Height = new GridLength(Math.Max(130, l[2].Num(330))); }
        public void ResetLayout() { Prefs.Set("layout", null); Place(J.Null); Work("edit"); }
        static void Only(Grid g, UIElement x) { foreach (UIElement c in g.Children) c.Visibility = c == x ? Visibility.Visible : Visibility.Collapsed; }
        public void Left(string v) { tabs[v].IsChecked = true; Only(left, v == "bin" ? (UIElement)E.Bin : E.Src); if (v == "bin") { E.Src?.Pause(); if (E.Focus == "src") E.Focus = "prg"; } } public void Right(string v) { tabs[v].IsChecked = true; Only(right, v == "prop" ? E.Insp : v == "req" ? (UIElement)E.Reqs : E.Hist); }
        public void Work(string v) { tabs[v].IsChecked = true; bool b = v == "board"; if (b) E.Player.Stop(); E.Board.Visibility = b ? Visibility.Visible : Visibility.Collapsed; body.Visibility = split.Visibility = low.Visibility = b ? Visibility.Collapsed : Visibility.Visible; if (b) E.Board.Update(); }
        public void Count(int n) { badge.Text = n.ToString(); badgeB.Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed; }
        /// Buttons show whether their command is possible and on
        public void Bars() { foreach (var (id, b) in bars) { var c = E.Cmds[id]; bool can = c.Can == null || c.Can(), on = c.On != null && c.On(); if (b.IsEnabled != can) b.IsEnabled = can; b.Foreground = id == "mute" ? Ui.B(on ? "Req" : "Ink") : Ui.B(on ? "Acc" : "Ink"); if (id == "mute") b.Content = Icons.Make(on ? "mute" : "vol"); if ((id == "sel" || id == "cut" || id == "ripple" || id == "roll" || id == "slip" || id == "snap") && c.On != null) b.Background = on ? Ui.B("Box") : Brushes.Transparent; } vol?.Refresh(); PlayIcon(true); }
        public void PlayIcon(bool force = false) { bool s = E.Src?.IsPlaying == true; if (s == srcPlaying && !force) return; srcPlaying = s; int i = 0; foreach (var (id, b) in bars) if (id == "play") b.Content = Icons.Make((i++ == 0 ? E.Playing : s) ? "pause" : "play"); }
        public bool Full; /// Only the picture, over everything
        public void FullScreen(bool on) { Full = on; var p = E.Prg; ((Panel)p.Parent).Children.Remove(p); if (on) { p.At(0, 0, 5); Panel.SetZIndex(p, 5); Children.Add(p); } else { Panel.SetZIndex(p, 0); body.Children.Add(p.At(0, 2)); } p.Bare(on); }
    }

    /// First screen: recent projects, artifacts, ways to begin
    class HomeView : Grid
    {
        readonly WrapPanel cards = new WrapPanel(), arts = new WrapPanel(); readonly StackPanel list = new StackPanel { Margin = new Thickness(28, 22, 20, 20) }; readonly TextBlock h2 = Head("클로드 아티팩트"); static TextBlock Head(string s) { var t = Ui.Text(L.T(s), "Ink", 15, true); t.Margin = new Thickness(6, 0, 0, 10); return t; } public J Data = J.Null;
        public HomeView()
        {
            Background = Ui.B("Bg"); ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(290) }); ColumnDefinitions.Add(new ColumnDefinition()); var t = Ui.Text(L.Lang == "ko" ? "시냅스\n애니메틱 스튜디오" : "Synapse\nAnimatic Studio", "Ink", 24, true, true); t.FontFamily = App.Brand; t.LineHeight = 31; t.Margin = new Thickness(0, 14, 0, 26); TextOptions.SetTextFormattingMode(t, TextFormattingMode.Ideal);
            Button B(string label, string icon, Action go, bool main = false) { var b = Ui.Button(L.T(label), go, main ? "Go" : null, icon); b.MinHeight = 34; b.Margin = new Thickness(0, 0, 0, 8); b.HorizontalContentAlignment = HorizontalAlignment.Left; b.Padding = new Thickness(12, 0, 12, 0); return b; }
            var side = Ui.Col(new Image { Source = new BitmapImage(new Uri("pack://application:,,,/icon.png")), Width = 52, Height = 52, HorizontalAlignment = HorizontalAlignment.Left }, t, B("애니메틱 불러오기", "animatic", () => Dialogs.Load(null), true), B("새 프로젝트", "plus", () => Dialogs.NewProject(Data)), B("폴더에서 열기", "folder", async () => { var d = Folder.Pick(L.T("폴더에서 열기"), Prefs.Get("projects").Str()); if (d != null) await App.Win.OpenFolder(d); })); side.Margin = new Thickness(24, 26, 24, 0);
            var foot = Ui.Row(Ui.Button(L.T("클로드 연결하기"), () => Dialogs.Connect(null), "Flat", "claude"), Ui.Button(L.T("설정"), Dialogs.Settings, "Flat", "settings"), Ui.IconButton("about", L.T("프로그램 정보"), Dialogs.About)); foot.Margin = new Thickness(16, 0, 0, 14); this.Add(new DockPanel { Background = Ui.B("Pan") }.Add(foot.Dock(Dock.Bottom), side).At(0, 0)); h2.Margin = new Thickness(6, 26, 0, 10); list.Add(Head("최근 프로젝트"), cards, h2, arts); this.Add(Ui.Scroll(list).At(0, 1));
        }
        public async void Show()
        {
            try { Data = await Server.Get("home"); } catch (ServerError e) { Editor.Bad(e); return; } cards.Children.Clear(); foreach (var r in Data["recents"]) cards.Children.Add(Project_(r)); if (cards.Children.Count == 0) { var t = Ui.Text(L.T("아직 연 프로젝트가 없습니다. 클로드가 만든 애니메틱을 불러오거나 새 프로젝트로 시작하세요."), "Mute", wrap: true); t.Margin = new Thickness(6, 0, 0, 0); cards.Children.Add(t); } arts.Children.Clear(); foreach (var a in Artifacts.Items.OrderByDescending(a => a.Opened)) arts.Children.Add(Art(a)); h2.Visibility = arts.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        static ImageSource Pic(byte[] b) { try { var i = new BitmapImage(); i.BeginInit(); i.CacheOption = BitmapCacheOption.OnLoad; i.DecodePixelWidth = 460; i.StreamSource = new MemoryStream(b); i.EndInit(); i.Freeze(); return i; } catch (Exception e) when (e is NotSupportedException || e is IOException || e is FileFormatException) { return null; } }
        Button Card(string title, string sub, Image img, Action go, string tip, Func<object[]> menu, bool bad = false)
        {
            img.Stretch = Stretch.UniformToFill; img.HorizontalAlignment = HorizontalAlignment.Center; img.VerticalAlignment = VerticalAlignment.Center; var none = Icons.Make("film", 30); none.Opacity = .25; var t = Ui.Text(title, "Ink", 13, true); t.Margin = new Thickness(10, 8, 10, 1); var s = Ui.Text(sub, bad ? "Req" : "Mute", 11); s.Margin = new Thickness(10, 0, 10, 9); var b = new Button { Style = Ui.S("Flat"), Background = Ui.B("Pan"), Padding = new Thickness(0), Margin = new Thickness(6), Width = 232, HorizontalContentAlignment = HorizontalAlignment.Stretch, ToolTip = tip, Content = Ui.Col(new Grid { Height = 130, Width = 230, ClipToBounds = true, Background = Ui.Hex("#101010") }.Add(none, img), t, s) }; System.Windows.Automation.AutomationProperties.SetName(b, title); b.Click += (x, a) => go(); b.MouseRightButtonUp += (x, a) => { a.Handled = true; Menus.Open(null, b, menu()); }; return b;
        }
        Button Project_(J r)
        {
            var key = r["key"].Str(); var dir = r["dir"].Str(); bool miss = r["missing"].True; var img = new Image(); if (!miss) _ = Load(); async Task Load() { try { img.Source = Pic(await Server.Bytes("p/" + key + "/cover")); } catch (ServerError) { } } var at = r["at"].V is double ms ? new DateTime(1970, 1, 1).AddMilliseconds(ms) : DateTime.TryParse(r["at"].Str(), null, System.Globalization.DateTimeStyles.AdjustToUniversal, out var d) ? d : (DateTime?)null;
            async void Forget() { try { await Server.Post("forget", J.Obj("key", key)); } catch (ServerError e) { Editor.Bad(e); } Show(); } return Card(r["name"].Str(Path.GetFileName(dir)), miss ? L.T("폴더를 찾을 수 없습니다") : at is DateTime x ? L.Ago(x) : "", img, async () => { if (miss) App.Win.Toast(L.T("폴더를 찾을 수 없습니다"), "bad"); else await App.Win.Open(key); }, dir, () => new object[] { new Act { Label = "열기", Icon = "play", Off = miss, Do = async () => await App.Win.Open(key) }, new Act { Label = "폴더 열기", Icon = "folder", Off = miss, Do = () => { if (!App.Test) System.Diagnostics.Process.Start("explorer.exe", "\"" + dir + "\""); } }, null, new Act { Label = "목록에서 빼기", Icon = "del", Do = Forget } }, miss);
        }
        Button Art(Artifact a) { var img = new Image(); var f = Artifacts.Picture(a); if (f != null) img.Source = Pic(File.ReadAllBytes(f)); return Card(a.Title == "" ? "Claude artifact" : a.Title, "claude.ai" + (a.Opened > 0 ? " · " + L.Ago(new DateTime(1970, 1, 1).AddMilliseconds(a.Opened)) : ""), img, () => App.Win.Watch(new Uri(a.Url)), a.Url, () => new object[] { new Act { Label = "열기", Icon = "animatic", Do = () => App.Win.Watch(new Uri(a.Url)) }, new Act { Label = "내 프로젝트로 복사", Icon = "copy", Do = () => Dialogs.CopyTo(new Uri(a.Url), null) }, new Act { Label = "브라우저에서 열기", Icon = "link", Do = () => Dialogs.Web(a.Url) }, new Act { Label = "주소 복사", Icon = "copy", Do = () => { try { Clipboard.SetText(a.Url); } catch (System.Runtime.InteropServices.COMException e) { Editor.Bad(e); } } }, new Act { Label = "이름 바꾸기", Icon = "rename", Do = () => Dialog.Ask(L.T("이름 바꾸기"), a.Title, n => { Artifacts.Rename(a, n); Show(); }) }, null, new Act { Label = "목록에서 빼기", Icon = "del", Do = () => { Artifacts.Remove(a); Show(); } } }); }
    }

    /// The company sign: two sheets of paper fold, 1.25 s, then hold and fade
    class Intro : Border
    {
        public double T; readonly BitmapImage im = new BitmapImage(new Uri("pack://application:,,,/synapse_ent_ci.png")); readonly Face face; readonly TaskCompletionSource<bool> done = new TaskCompletionSource<bool>();
        static readonly double[][] src = { new double[] { 158, 55, 158, 217, 275, 134 }, new double[] { 407, 55, 407, 217, 290, 134 } }, bas = { new double[] { 156, 52, 156, 222, 279, 137 }, new double[] { 409, 52, 409, 222, 286, 137 } };
        public Intro() { Background = Ui.Hex("#F7F1E4"); face = new Face { I = this, Width = 565, Height = 344 }; Child = new Viewbox { Child = face, MaxWidth = 360, Stretch = Stretch.Uniform, Margin = new Thickness(40) }; }
        class Face : FrameworkElement { public Intro I; protected override void OnRender(DrawingContext g) => I.Draw(g); }
        static Geometry Tri(double[] a) { var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(new Point(a[0], a[1]), true, true); c.LineTo(new Point(a[2], a[3]), false, false); c.LineTo(new Point(a[4], a[5]), false, false); } return g; }
        void Draw(DrawingContext g)
        {
            double Ease(double a, double b) { double v = Math.Max(0, Math.Min(1, (T - a) / (b - a))); return v * v * (3 - 2 * v); } double appear = Ease(0, .1); var all = new Rect(0, 0, 565, 350); var dark = Ui.Hex("#142139");
            void One(double[] s, double[] d, double shade) { double dx = s[2] - s[0], dy = s[3] - s[1], u = s[4] - s[0], v = s[5] - s[1], du = d[4] - d[0], dv = d[5] - d[1], tx = d[2] - d[0], ty = d[3] - d[1], det = dx * v - dy * u; if (Math.Abs(tx * dv - ty * du) < 1) return; double A = (tx * v - du * dy) / det, C = (du * dx - tx * u) / det, B = (ty * v - dv * dy) / det, D = (dv * dx - ty * u) / det; var tri = Tri(d); g.PushClip(tri); g.PushOpacity(appear); g.PushTransform(new MatrixTransform(A, B, C, D, d[0] - A * s[0] - C * s[1], d[1] - B * s[0] - D * s[1])); g.DrawImage(im, all); g.Pop(); g.PushOpacity(shade); g.DrawGeometry(dark, null, tri); g.Pop(); g.Pop(); g.Pop(); }
            for (int i = 0; i < 2; i++) { var b = bas[i]; double amount = i == 0 ? Ease(.08, .76) : Ease(.16, .84), angle = Math.PI - amount * (Math.PI - Math.PI / 10), over = Math.Max(0, Math.Cos(angle)); var up = (double[])b.Clone(); up[4] = b[0] + (b[4] - b[0]) * Math.Cos(angle); up[5] = 137 - 123 * Math.Sin(angle) * .36; One(src[i], b, over * .18); if (over > 0) { var sh = (double[])up.Clone(); sh[5] += 5; g.PushClip(Tri(b)); var soft = new Pen(Ui.Hex("#111B2A"), 4) { LineJoin = PenLineJoin.Round }; g.PushOpacity(appear * over * 30 / 255); g.DrawGeometry(soft.Brush, soft, Tri(sh)); g.DrawGeometry(soft.Brush, null, Tri(sh)); g.Pop(); g.Pop(); } One(src[i], up, Math.Max(0, Math.Sin(angle)) * .08); }
            g.PushClip(new RectangleGeometry(new Rect(0, 245, 565, 99))); g.PushOpacity(Ease(.7, .94)); g.DrawImage(im, all); g.Pop(); g.Pop();
        }
        public void At(double t) { T = t; face.InvalidateVisual(); }
        public Task Play()
        {
            var w = System.Diagnostics.Stopwatch.StartNew(); bool still = !SystemParameters.ClientAreaAnimation; EventHandler f = null; f = (s, e) => { double ms = w.ElapsedMilliseconds, end = still ? 700 : 1650; if (still) T = 1; else T = Math.Min(1, ms / 1250); face.InvalidateVisual(); if (ms > end) Opacity = Math.Max(0, 1 - (ms - end) / 180); if (ms > end + 180) { CompositionTarget.Rendering -= f; done.TrySetResult(true); } }; CompositionTarget.Rendering += f; return done.Task;
        }
    }

    public class MainWindow : Window
    {
        readonly Grid root = new Grid(), stage = new Grid(); readonly HomeView home; readonly Border toast; readonly TextBlock toastT = Ui.Text("", wrap: true); readonly Button toastB; Action toastDo; readonly DispatcherTimer toastEnd = new DispatcherTimer(); public Editor Editor; public string Card = ""; bool ready, closing, engine; string waiting; public string LastToast = "";
        public MainWindow()
        {
            Title = App.Title; Background = Ui.B("Bg"); Foreground = Ui.B("Ink"); FontFamily = App.Font; FontSize = 12; Width = 1500; Height = 900; MinWidth = 1080; MinHeight = 700; UseLayoutRounding = true; Focusable = true; FocusVisualStyle = null; TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display); InputMethod.SetIsInputMethodEnabled(this, false); TaskbarItemInfo = new System.Windows.Shell.TaskbarItemInfo(); Ui.DarkTitle(this); AllowDrop = true; Icon = BitmapFrame.Create(new Uri("pack://application:,,,/icon.png"));
            var w = Prefs.Get("win"); if (App.Test) { WindowStartupLocation = WindowStartupLocation.Manual; Left = -20000; Top = 0; ShowActivated = false; ShowInTaskbar = false; } else if (w.Count == 5 && w[2].Num() > 500) { double x = w[0].Num(), y = w[1].Num(), W = w[2].Num(), H = w[3].Num(); if (x + W > SystemParameters.VirtualScreenLeft + 100 && x < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 100 && y >= SystemParameters.VirtualScreenTop - 10 && y < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 80) { WindowStartupLocation = WindowStartupLocation.Manual; Left = x; Top = y; } Width = W; Height = H; if (w[4].True) WindowState = WindowState.Maximized; } else { WindowStartupLocation = WindowStartupLocation.CenterScreen; WindowState = WindowState.Maximized; }
            home = new HomeView(); toastB = Ui.Button("", () => { var f = toastDo; HideToast(); f?.Invoke(); }); toastB.Margin = new Thickness(14, 0, 0, 0); toastB.Focusable = false; var tx = Ui.IconButton("x", L.T("닫기"), HideToast); tx.Margin = new Thickness(6, 0, -6, 0); toastT.MaxWidth = 560; toast = new Border { Background = Ui.Hex("#2A2A2A"), BorderBrush = Ui.Hex("#4A4A4A"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(14, 8, 14, 8), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 40), Visibility = Visibility.Collapsed, Child = Ui.Row(toastT, toastB, tx) }; toastEnd.Tick += (s, e) => HideToast();
            root.Add(stage, toast); Content = root; stage.Children.Add(home); PreviewKeyDown += Keys_; Closing += Closing_; DragOver += (s, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent(DataFormats.UnicodeText) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; }; Drop += (s, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] f) { if (Editor != null && f.All(x => !x.EndsWith(".json", StringComparison.OrdinalIgnoreCase))) _ = Editor.Import(f); else OpenAny(f[0]); } else if (e.Data.GetData(DataFormats.UnicodeText) is string t) OpenAny(t); };
        }
        /* ---------- start and end ---------- */
        public async void Begin(string open)
        {
            waiting = open; if (App.Test) Check.Listen(); Task show = Task.CompletedTask; Intro intro = null; if (!App.Test) { intro = new Intro(); root.Children.Add(intro); show = intro.Play(); } Artifacts.Load();
            var font = Path.Combine(Server.Plugin ?? "", "studio", "ui", "WantedSansVariable.otf"); var eng = App.Work(() => { int k = Native.sas_init(Environment.GetEnvironmentVariable("SAS_SOFTWARE") == "1" ? 1 : 0, File.Exists(font) ? font : null); if (k == 0) throw new EngineError(Native.Error()); var b = new StringBuilder(200); Native.sas_card(b, 200); return b.ToString(); }); var srv = Start(); string bad = null; try { Card = await eng; engine = true; } catch (Exception e) { App.Log(e); bad = L.T("그래픽 엔진을 켜지 못했습니다.") + " " + e.Message; } bool ok = await srv; await show; if (intro != null) root.Children.Remove(intro); if (bad != null) Dialog.Tell(App.Title, bad); if (!ok) return; ready = true; home.Show(); if (waiting != null) OpenAny(waiting);
        }
        async Task<bool> Start() { try { await Server.Start(); return true; } catch (Exception e) { App.Log(e); Toast(e.Message, "bad", L.T("다시 시도"), async () => { if (await Start()) { ready = true; home.Show(); } }, 600000); return false; } }
        async void Closing_(object s, System.ComponentModel.CancelEventArgs e)
        {
            if (closing) return; if (Editor?.Exporting == true) { e.Cancel = true; Dialog d = null; d = new Dialog(App.Title, Ui.Text(L.T("영상을 내보내는 중입니다. 지금 끝내면 내보내기가 취소됩니다."), wrap: true)).With(L.T("계속 내보내기"), () => d.Close(), true).With(L.T("끝내기"), () => { d.Close(); Editor.CancelExport(); Dispatcher.BeginInvoke(new Action(async () => { while (Editor?.Exporting == true) await Task.Delay(100); Close(); })); }); d.Go(); return; }
            var b = RestoreBounds; if (!App.Test && !b.IsEmpty && (Editor == null || !Editor.Shell.Full)) Prefs.Set("win", J.List(b.X, b.Y, b.Width, b.Height, WindowState == WindowState.Maximized)); if (Editor == null) return; e.Cancel = true; closing = true; App.Win.Focus(); await Task.Delay(50); try { await Task.WhenAny(Leave(), Task.Delay(5000)); } catch (Exception x) { App.Log(x); } Close();
        }
        async Task Leave() { if (Page != null) { stage.Children.Remove(Page); Page.Close(); Page = null; } var e = Editor; if (e == null) return; if (e.Shell.Full) FullScreen(); Editor = null; e.Src.Close(); await e.Close(); stage.Children.Remove(e.Shell); }
        public async void Home() { Focus(); await Task.Delay(30); await Leave(); Title = App.Title; if (!stage.Children.Contains(home)) stage.Children.Add(home); home.Show(); }
        internal Page Page;
        /// Open an artifact as it is
        public async void Watch(Uri u) { if (opening) return; opening = true; try { Focus(); await Leave(); stage.Children.Remove(home); Title = App.Title; stage.Children.Add(Page = new Page(u)); } finally { opening = false; } }
        bool opening;
        public async Task Open(string key)
        {
            if (opening || !engine) return; opening = true; try { if (Editor?.Key == key) return; await Leave(); var e = new Editor(key); var v = new EditorView(e); Editor = e; stage.Children.Remove(home); stage.Children.Add(v); UpdateLayout(); Focus(); try { await e.Open(); } catch (ServerError x) { Editor.Bad(x); Home(); } } finally { opening = false; }
        }
        public async Task OpenFolder(string dir) { try { var r = await Server.Post("open", J.Obj("dir", dir)); await Open(r["key"].Str()); } catch (ServerError) { Toast(L.T("이 폴더에는 프로젝트가 없습니다"), "bad"); } }
        public async Task OpenAnimatic(string f) { try { Toast(L.T("애니메틱을 읽는 중"), ms: 600000); var r = await Server.Post("animatic-open", J.Obj("file", f, "label", L.T("애니메틱 불러오기"))); await Open(r["key"].Str()); Toast(Told(r["report"]), ms: 8000); } catch (ServerError e) { Editor.Bad(e); } }
        /// Read the animatic at an address into a project: dir, or a new one when it is empty
        public async Task LoadAddress(Uri u, string dir)
        {
            if (Dialog.Current != null) return; J done = null; async Task Lay(Reader x)
            {
                Task<J> go = Editor != null && string.Equals(Editor.Dir, dir, StringComparison.OrdinalIgnoreCase) ? Editor.TakeAnimatic(x.Result) : Server.Post("animatic-open", J.Obj("file", x.Result, "dir", dir, "label", L.T("내 프로젝트로 복사"))); x.Work("", 0, 0);
                while (await Task.WhenAny(go, Task.Delay(200)) != go) try { var p = await Server.Get("progress"); x.Work(p["what"].Str(), p["n"].Int(), p["of"].Int()); } catch (ServerError) { } done = await go;
            }
            bool made = dir == ""; var r = new Reader(u, doc => { if (!made) return dir; var root = Prefs.Get("projects").Str(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Animatic")); var n = System.Text.RegularExpressions.Regex.Replace(doc["name"].Str("animatic"), "[\\\\/:*?\"<>|\\x00-\\x1f]", "_").Trim(' ', '.'); if (n == "") n = "animatic"; if (n.Length > 80) n = n.Substring(0, 80); dir = Path.Combine(root, n); for (int i = 2; Directory.Exists(dir); i++) dir = Path.Combine(root, n + " " + i); return dir; }, Lay);
            var end = new TaskCompletionSource<bool>(); r.Closed += (s, e) => end.TrySetResult(true); r.Go(); await end.Task; if (r.Result == null && made && dir != "") try { Directory.Delete(dir, true); } catch (IOException e) { App.Log(e); } /* the folder this load made a moment ago */ if (r.Error is Reader.Empty) { Dialogs.NoData(u); return; } if (r.Error is ServerError se) { Editor.Bad(se); return; } if (r.Error != null) { App.Log(r.Error); Dialog.Tell(L.T("내 프로젝트로 복사"), r.Error is Microsoft.Web.WebView2.Core.WebView2RuntimeNotFoundException ? L.T("클로드 창을 열려면 마이크로소프트 WebView2 런타임이 필요합니다.") : L.T("주소를 읽지 못했습니다.") + " " + r.Error.Message); return; } if (r.Result == null || done == null) return;
            Artifacts.Linked(u, dir, r.Label); if (done["key"].Str() != "") { await Open(done["key"].Str()); done = done["report"]; } Toast(Told(done), ms: 8000);
        }
        /// A project folder, an animatic file, or the address of an artifact
        public async void OpenAny(string s) { if (!ready) { waiting = s; return; } if (Artifacts.Parse(s) is Uri u) Watch(u); else if (Directory.Exists(s)) await OpenFolder(s); else if (File.Exists(s) && Path.GetFileName(s).Equals("project.json", StringComparison.OrdinalIgnoreCase)) await OpenFolder(Path.GetDirectoryName(Path.GetFullPath(s))); else if (File.Exists(s) && s.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) { if (Editor != null) await Editor.LoadAnimatic(s); else await OpenAnimatic(s); } else Toast(L.T("열 수 없는 것입니다: {0}", s.Length > 80 ? s.Substring(0, 80) + "…" : s), "bad"); }
        public void Front() { if (App.Test) return; if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal; Activate(); }
        public static string PickAnimatic(string start) { var d = new Microsoft.Win32.OpenFileDialog { Title = L.T("애니메틱 불러오기"), Filter = L.T("애니메틱") + "|*.json", InitialDirectory = start ?? Prefs.Get("lastAni").Str() }; if (d.ShowDialog(App.Win) != true) return null; Prefs.Set("lastAni", Path.GetDirectoryName(d.FileName)); return d.FileName; }
        public static string Told(J r) { int n = r["added"].Count + r["changed"].Count + r["removed"].Count; var s = new List<string> { n > 0 ? L.T("바뀐 샷 {0}개를 반영했습니다", n) : L.T("바뀐 것이 없습니다") }; if (r["kept"].Count > 0) s.Add(L.T("직접 고친 {0}개는 그대로 두었습니다", r["kept"].Count)); if (r["missing"].Count > 0) s.Add(L.T("찾지 못한 파일 {0}개", r["missing"].Count)); return string.Join(". ", s); }
        public async Task Speak(string l) { L.Load(Path.Combine(Server.Plugin, "studio", "ui", "i18n.js"), l); var key = Editor?.Key; await Leave(); if (key != null) await Open(key); else { stage.Children.Clear(); stage.Children.Add(new HomeView()); ((HomeView)stage.Children[0]).Show(); } }

        /* ---------- messages, keys, full screen ---------- */
        public void Toast(string text, string kind = "", string label = null, Action action = null, int ms = 0) { LastToast = text; Page?.Note(text); /* the page covers messages */ toastT.Text = text; toast.BorderBrush = Ui.B(kind == "bad" ? "Req" : kind == "ai" ? "Rev" : "Line"); toastDo = action; toastB.Content = label; toastB.Visibility = label == null ? Visibility.Collapsed : Visibility.Visible; toast.Visibility = Visibility.Visible; toastEnd.Stop(); toastEnd.Interval = TimeSpan.FromMilliseconds(ms > 0 ? ms : kind == "bad" ? 7000 : label != null ? 8000 : 3000); toastEnd.Start(); }
        void HideToast() { toastEnd.Stop(); toast.Visibility = Visibility.Collapsed; }
        void Keys_(object s, KeyEventArgs e)
        {
            if (Editor == null || Dialog.Current != null) return; var at = Keyboard.FocusedElement as DependencyObject; if (at is TextBoxBase t && !t.IsReadOnly || at is ComboBox || at is ComboBoxItem || at is MenuItem) return; if (e.Key == Key.Escape) { e.Handled = true; Escape(); return; } if (e.Key == Key.Tab || e.Key == Key.Enter && at is ButtonBase) return; if (Editor.Press(e)) e.Handled = true;
        }
        public void Escape() { var e = Editor; if (e.Shell.Full) FullScreen(); else if (e.Prg.Pinning) e.Prg.PinMode(false); else if (e.Player.Compare != null) e.Compare(null); else if (e.Sel.Count > 0) e.Select(new string[0]); }
        WindowState was;
        public void FullScreen() { var v = Editor?.Shell; if (v == null) return; bool on = !v.Full; if (on) v.Work("edit"); v.FullScreen(on); if (App.Test) return; if (on) { was = WindowState; WindowState = WindowState.Normal; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; WindowState = WindowState.Maximized; } else { WindowStyle = WindowStyle.SingleBorderWindow; ResizeMode = ResizeMode.CanResize; WindowState = was; } }
    }
}
