using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace SynapseAnimaticStudio
{
    /// The one browser behind Page and Reader. Both keep the same sign-in.
    static class Browser
    {
        static CoreWebView2Environment env; static Task gone = Task.CompletedTask; static int users;
        /// Get a view ready. Call Close with it when done.
        public static async Task<CoreWebView2> Open(WebView2 web, Func<bool> shut)
        {
            if (users == 0) { env = null; await Task.WhenAny(gone, Task.Delay(4000)); if (shut()) return null; } // a page opened while the old browser shuts down never loads
            if (env == null)
            {
                // The page must not be slowed down when another window covers it
                var o = new CoreWebView2EnvironmentOptions("--disable-background-timer-throttling --disable-renderer-backgrounding --disable-backgrounding-occluded-windows --disable-features=CalculateNativeWinOcclusion") { Language = L.Lang == "ko" ? "ko-KR" : "en-US" }; var e = await CoreWebView2Environment.CreateAsync(null, Path.Combine(App.Data, "web"), o);
                if (env == null) { var t = new TaskCompletionSource<bool>(); e.BrowserProcessExited += (s, a) => t.TrySetResult(true); gone = t.Task; env = e; }
            }
            if (shut()) return null; users++; web.Tag = true; await web.EnsureCoreWebView2Async(env); if (shut()) return null; var c = web.CoreWebView2; c.Settings.AreDevToolsEnabled = false; c.Settings.IsStatusBarEnabled = false; c.Settings.AreHostObjectsAllowed = false;
            c.NewWindowRequested += (s, a) => { if (!Inside(a.Uri)) { a.Handled = true; Dialogs.Web(a.Uri); } }; c.NavigationStarting += (s, a) => { if (a.Uri.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) a.Cancel = true; }; return c;
        }
        public static void Close(WebView2 web) { if (web.Tag is bool) { web.Tag = null; users--; } web.Dispose(); }
        static bool Inside(string s) => !Uri.TryCreate(s, UriKind.Absolute, out var u) || u.Scheme == "about" || new[] { "claude.ai", "accounts.google.com", "appleid.apple.com", "login.microsoftonline.com" }.Contains(u.Host);
        /// After signing in, Claude shows its start page
        public static bool Start(string s) => Uri.TryCreate(s, UriKind.Absolute, out var u) && u.Host == "claude.ai" && Regex.IsMatch(u.AbsolutePath, "^/(new|chats|recents|home)?/?$");
        public static string Name(string title) => Regex.Replace(title ?? "", @"\s*[|\-–—·]\s*Claude\s*$", "");
    }

    /// What is loading: the steps, how far, and the shape of the film that is coming
    class Coming : Grid
    {
        class Shape : FrameworkElement { public Coming C; protected override void OnRender(DrawingContext g) => C.Draw(g, ActualWidth, ActualHeight); }
        readonly Shape shape; readonly StackPanel steps = Ui.Row(); readonly string[] names; readonly DispatcherTimer beat = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        public readonly TextBlock Say = Ui.Text("", "Mute", wrap: true); public readonly ProgressBar Bar = new ProgressBar { Maximum = 1, Height = 6, Margin = new Thickness(0, 12, 0, 8) }; public int Now { get; private set; } = -1;
        /// Shots of the film (start, length), and which of them have arrived. Without shots a plain pattern is drawn.
        public List<(double A, double N)> Shots; public Func<int, bool> Here = i => false; public double Done;
        public Coming(double height, params string[] steps_)
        {
            names = steps_; shape = new Shape { C = this, Height = height }; var c = Ui.Col(shape, Bar, steps, Say); steps.Margin = new Thickness(0, 4, 0, 6); Children.Add(c); beat.Tick += (s, e) => shape.InvalidateVisual(); IsVisibleChanged += (s, e) => { if (IsVisible) beat.Start(); else beat.Stop(); }; Unloaded += (s, e) => beat.Stop(); Step(0);
        }
        /// Start a step. part: how far it is, or null when nobody can know
        public void Step(int n, string say = null, double? part = null)
        {
            if (n != Now) { Now = n; steps.Children.Clear(); for (int i = 0; i < names.Length; i++) { if (i > 0) steps.Children.Add(new Border { Width = 18, Height = 1, Background = Ui.B("Line"), Margin = new Thickness(8, 0, 8, 0) }); if (i < n) { var k = Icons.Make("check", 13); k.Margin = new Thickness(0, 0, 4, 0); steps.Children.Add(k); } steps.Children.Add(Ui.Text(L.T(names[i]), i == n ? "Acc" : i < n ? "Ink" : "Mute", 0, i == n)); } }
            if (say != null) Say.Text = say; Bar.IsIndeterminate = part == null; if (part is double v) Bar.Value = v;
        }
        static readonly Brush[] tone = { Ui.Hex("#262626"), Ui.Hex("#5A4128"), Ui.Hex("#D9782A") };
        void Draw(DrawingContext g, double w, double h)
        {
            if (w < 40) return; var shine = Ui.Shine(w); void Box(double x, double y, double a, double b, int t = 0) { var r = new Rect(Math.Round(x), Math.Round(y), Math.Max(1, Math.Round(a)), Math.Max(1, Math.Round(b))); g.DrawRoundedRectangle(tone[t], null, r, 2, 2); if (t < 2) g.DrawRoundedRectangle(shine, null, r, 2, 2); }
            double low = Math.Round(h * .34), up = h - low - 8, side = Math.Round(w * .2); Box(0, 0, side, up); Box(side + 6, 0, w - side * 2 - 12, up); Box(w - side, 0, side, up); double y = up + 8, row = (low - 6) / 2;
            var L_ = Shots; if (L_ == null || L_.Count == 0) { double x = 0; for (int i = 0; x < w; i++) { double a = 18 + (i * 37 % 46); Box(x, y, Math.Min(a, w - x), row); x += a + 2; } } else { double all = Math.Max(.001, L_.Max(s => s.A + s.N)); for (int i = 0; i < L_.Count; i++) Box(L_[i].A / all * w, y, Math.Max(1, L_[i].N / all * w - 1), row, i < Done * L_.Count ? 2 : Here(i) ? 1 : 0); }
            Box(0, y + row + 5, w, row);
        }
    }

    /// A Claude artifact, opened as it is: its own screen, its own data. What is changed here is changed in the artifact.
    class Page : DockPanel
    {
        public readonly Uri At; readonly WebView2 web = new WebView2(); readonly Coming wait = new Coming(300, "클로드에 연결", "아티팩트 여는 중", "화면 그리는 중") { Width = 640, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center }; readonly Grid body = Ui.Grid("* 1", "*"); readonly TextBlock title, note = Ui.Text("", "Mute"); readonly Button again; readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) }; readonly Stopwatch clock = Stopwatch.StartNew(); double? ready; bool shut, content; int returns; public bool Shown { get; private set; } public string Url => web.CoreWebView2?.Source;
        public Page(Uri at)
        {
            At = at; Background = Ui.B("Bg"); title = Ui.Text(Artifacts.Find(at)?.Title is string t && t != "" ? t : L.T("클로드 아티팩트"), "Ink", 0, true); title.HorizontalAlignment = HorizontalAlignment.Center; note.Margin = new Thickness(0, 0, 12, 0); var home = Ui.IconButton("home", L.T("프로젝트 목록"), () => App.Win.Home()); home.Margin = new Thickness(4, 4, 2, 4);
            var copy = Ui.Button(L.T("내 프로젝트로 복사"), () => Dialogs.CopyTo(At, null), null, "copy"); copy.Margin = new Thickness(0, 4, 6, 4); copy.ToolTip = L.T("영상과 컷을 이 컴퓨터로 받아 새 프로젝트로 편집합니다. 아티팩트는 그대로 둡니다."); var top = new DockPanel { Background = Ui.B("Hd"), Height = 34 }; top.Add(home.Dock(Dock.Left), Ui.IconButton("redo", L.T("새로 고침"), Reload).Dock(Dock.Left), copy.Dock(Dock.Right), Ui.IconButton("link", L.T("브라우저에서 열기"), () => Dialogs.Web(At.AbsoluteUri)).Dock(Dock.Right), note.Dock(Dock.Right), title);
            again = Ui.Button(L.T("다시 시도"), Reload); again.HorizontalAlignment = HorizontalAlignment.Left; again.Margin = new Thickness(0, 10, 0, 0); again.Visibility = Visibility.Collapsed; ((StackPanel)wait.Children[0]).Children.Add(again); this.Add(top.Dock(Dock.Top), body.Add(wait.At(0), web.At(1))); tick.Tick += (s, e) => Look(); Loaded += async (s, e) => { if (web.CoreWebView2 != null || shut) return; try { await Begin(); } catch (Exception x) when (!shut) { App.Log(x); Bad(x is WebView2RuntimeNotFoundException ? L.T("클로드 창을 열려면 마이크로소프트 WebView2 런타임이 필요합니다.") : x.Message); } catch (Exception) { } /* closed while opening */ };
        }
        async Task Begin()
        {
            wait.Step(0, L.T("주소를 여는 중")); var c = await Browser.Open(web, () => shut); if (c == null) return; c.IsMuted = App.Test; web.DefaultBackgroundColor = System.Drawing.Color.FromArgb(27, 27, 27);
            c.FrameCreated += (s, e) => Take(e.Frame); c.NavigationStarting += (s, e) => { if (!Shown) wait.Step(1, L.T("주소를 여는 중")); }; c.SourceChanged += (s, e) => { if (Browser.Start(c.Source) && returns++ < 3) c.Navigate(At.AbsoluteUri); };
            c.NavigationCompleted += (s, e) => { if (!e.IsSuccess && !Shown && e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled) Bad(L.T("주소를 읽지 못했습니다.") + " " + e.WebErrorStatus); else if (At.Host != "claude.ai" && !content && ready == null) ready = clock.Elapsed.TotalSeconds + 1.5; };
            c.DocumentTitleChanged += (s, e) => Named(); c.ProcessFailed += (s, e) => { if (!shut && e.ProcessFailedKind != CoreWebView2ProcessFailedKind.FrameRenderProcessExited) Bad(L.T("화면이 멈췄습니다.")); }; Go();
        }
        void Go() { content = false; ready = null; returns = 0; clock.Restart(); again.Visibility = Visibility.Collapsed; tick.Start(); web.CoreWebView2.Navigate(At.AbsoluteUri); }
        void Take(CoreWebView2Frame f)
        {
            string host = ""; f.NavigationStarting += (s, e) => { host = Uri.TryCreate(e.Uri, UriKind.Absolute, out var u) ? u.Host : ""; if (Mine(host) && !Shown) { content = true; wait.Step(2, L.T("화면 그리는 중")); } }; f.DOMContentLoaded += (s, e) => { if (Mine(host)) ready = clock.Elapsed.TotalSeconds + .6; }; try { f.FrameCreated += (s, e) => Take(e.Frame); } catch (NotImplementedException) { }
        }
        bool Mine(string host) => host.EndsWith("claudeusercontent.com") || At.Host != "claude.ai" && host == At.Host;
        void Look()
        {
            if (shut || Shown) { tick.Stop(); return; } double s = clock.Elapsed.TotalSeconds; if (ready is double t && s > t) { Show(true); Named(); return; } if (content ? s > 25 : s > 7) Show(true); // a sign-in, or a page of another kind: the user has to see it
        }
        void Show(bool on) { Shown = on; body.RowDefinitions[0].Height = on ? new GridLength(0) : new GridLength(1, GridUnitType.Star); body.RowDefinitions[1].Height = on ? new GridLength(1, GridUnitType.Star) : new GridLength(1); wait.Visibility = on ? Visibility.Collapsed : Visibility.Visible; if (on) { tick.Stop(); if (!App.Test) web.Focus(); } }
        void Bad(string why) { tick.Stop(); Show(false); wait.Step(wait.Now, why, 0); again.Visibility = Visibility.Visible; }
        void Named() { var n = Browser.Name(web.CoreWebView2?.DocumentTitle); if (ready == null || n == "" || n == "Claude") return; var a = Artifacts.Linked(At, null, n); title.Text = a.Title; App.Win.Title = a.Title + " - " + App.Title; }
        async void Reload() { if (shut) return; Show(false); wait.Step(0, L.T("주소를 여는 중")); if (web.CoreWebView2 != null) Go(); else try { await Begin(); } catch (Exception e) { App.Log(e); Bad(e.Message); } }
        public void Note(string s) => note.Text = s;
        public void Close() { shut = true; tick.Stop(); Browser.Close(web); }
        public async Task Snap(string file) { using (var f = File.Create(file)) await web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, f); }
        public async Task<string> Ask(string js) => web.CoreWebView2 == null ? "" : await web.CoreWebView2.ExecuteScriptAsync(js); // tests only, on their own local page
    }
}
