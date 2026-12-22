using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace SynapseAnimaticStudio
{
    class MainForm : Form
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);
        const string LoginNote = "처음 한 번만 클로드에 로그인해 주세요. 로그인하면 바로 열립니다";
        const string Home = "https://studio.synapse/index.html";
        readonly WebView2 home = new WebView2(), work = new WebView2();
        readonly TopBar bar = new TopBar();
        readonly Projects projects = new Projects();
        readonly JavaScriptSerializer json = new JavaScriptSerializer();
        readonly string first; string folder;
        Uri target, waiting; bool ready; Project now; int returns; bool full, named, homeReady; Rectangle normal; FormWindowState before;

        public MainForm(string open)
        {
            first = open; folder = Program.Folder(open); Text = Program.Name; BackColor = Color.FromArgb(0x16, 0x16, 0x16);
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); KeyPreview = true;
            StartPosition = FormStartPosition.Manual; MinimumSize = new Size(900, 600); RestoreBounds_();
            bar.Buttons.Add(new TopBar.Btn { Glyph = "\uE72B", Text = "프로젝트", Tip = "프로젝트 목록으로 (Ctrl+O)", Click = GoHome });
            bar.Buttons.Add(new TopBar.Btn { Glyph = "\uE740", Tip = "전체 화면 (F11)", Right = true, Click = ToggleFull });
            bar.Buttons.Add(new TopBar.Btn { Glyph = "\uE72C", Tip = "새로고침 (F5)", Right = true, Click = () => work.CoreWebView2?.Reload() });
            bar.Buttons.Add(new TopBar.Btn { Glyph = "\uE774", Tip = "브라우저에서 열기", Right = true, Click = () => { if (target != null) External(target.AbsoluteUri); } });
            bar.Buttons.Add(new TopBar.Btn { Glyph = "\uE71B", Tip = "아티팩트 주소 복사", Right = true, Click = () => { if (target != null) try { Clipboard.SetText(target.AbsoluteUri); bar.Set(bar.Title, "주소를 복사했습니다"); } catch (ExternalException) { } } });
            foreach (var w in new[] { work, home }) { w.Dock = DockStyle.Fill; w.DefaultBackgroundColor = w == home ? Color.FromArgb(0xF7, 0xF1, 0xE4) : BackColor; w.KeyDown += (s, e) => { if (Shortcut(e.KeyData)) e.Handled = e.SuppressKeyPress = true; }; Controls.Add(w); }
            Controls.Add(bar); bar.Visible = false; bar.Fit(); work.Visible = false;
            DpiChanged += (s, e) => bar.Fit();
            Shown += (s, e) => System.Threading.ThreadPool.RegisterWaitForSingleObject(Program.Call, (o, x) => { try { BeginInvoke((Action)Called); } catch (InvalidOperationException) { } }, null, -1, false);
            Load += async (s, e) => { try { await Start(); } catch (Exception x) { Fail(x); } };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int on = 1, cap = 0x161616, txt = 0xe6e6e6;
            DwmSetWindowAttribute(Handle, 20, ref on, 4); DwmSetWindowAttribute(Handle, 35, ref cap, 4); DwmSetWindowAttribute(Handle, 36, ref txt, 4);
        }

        async Task Start()
        {
            var opt = new CoreWebView2EnvironmentOptions("--autoplay-policy=no-user-gesture-required") { Language = "ko-KR" };
            var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Program.DataDir, "web"), opt);
            await home.EnsureCoreWebView2Async(env);

            var h = home.CoreWebView2; Common(h);
            h.SetVirtualHostNameToFolderMapping("studio.synapse", Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ui"), CoreWebView2HostResourceAccessKind.DenyCors);
            h.SetVirtualHostNameToFolderMapping("thumbs.synapse", projects.ThumbDir, CoreWebView2HostResourceAccessKind.DenyCors);
            h.WebMessageReceived += OnMessage;
            h.NavigationStarting += (s, e) => { if (!e.Uri.StartsWith("https://studio.synapse/") && !Studio.Mine(e.Uri)) { e.Cancel = true; External(e.Uri); } };
            h.DocumentTitleChanged += (s, e) => { if (home.Visible) HomeTitle(); };
            h.ContainsFullScreenElementChanged += (s, e) => SetFull(h.ContainsFullScreenElement);
            h.ProcessFailed += (s, e) => { if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited) BeginInvoke((Action)(() => h.Reload())); };
            h.NewWindowRequested += (s, e) => { e.Handled = true; External(e.Uri); };
            var u = ArtifactUrl.Parse(first);
            var server = Studio.Start(folder);
            h.Navigate(Home + (u != null || folder != null ? "?nobi" : ""));
            var both = Task.WhenAll(server, u != null || folder != null ? Task.CompletedTask : Task.WhenAny(intro.Task, Task.Delay(6000)));
            try { await both; } catch (Exception x) { Fail(x); return; }
            h.Navigate(server.Result.AbsoluteUri); home.DefaultBackgroundColor = BackColor;

            await work.EnsureCoreWebView2Async(env);
            var c = work.CoreWebView2; Common(c);
            c.Settings.IsWebMessageEnabled = false; c.Settings.AreHostObjectsAllowed = false;
            c.NewWindowRequested += (s, e) => { if (!ArtifactUrl.KeepInside(e.Uri)) { e.Handled = true; External(e.Uri); } };
            c.SourceChanged += (s, e) => Where();
            c.DocumentTitleChanged += (s, e) => TitleFromPage();
            c.NavigationStarting += (s, e) => { if (target != null) bar.Set(bar.Title, "여는 중"); };
            c.NavigationCompleted += (s, e) => { if (e.IsSuccess) Where(); else if (e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled && target != null) bar.Set(bar.Title, "열지 못했습니다. 인터넷 연결을 확인하고 F5를 눌러 주세요"); };
            c.ContainsFullScreenElementChanged += (s, e) => SetFull(c.ContainsFullScreenElement);
            c.ProcessFailed += (s, e) => { if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited) BeginInvoke((Action)(() => c.Reload())); };
            ready = true; u = waiting ?? u; if (u != null) Open(u);
        }
        void Common(CoreWebView2 c)
        {
            c.Settings.IsStatusBarEnabled = false; c.Settings.IsZoomControlEnabled = false; c.Settings.IsPinchZoomEnabled = false;
            c.Settings.AreBrowserAcceleratorKeysEnabled = false; c.Settings.IsSwipeNavigationEnabled = false; c.Settings.IsGeneralAutofillEnabled = false;
        }

        /* 여는 곳 */
        void Open(Uri u)
        {
            if (!ready) { waiting = u; return; }   // 편집 화면이 준비되면 바로 연다
            bool same = target != null && ArtifactUrl.Key(target) == ArtifactUrl.Key(u);
            if (!same) named = false; target = u; returns = 0; now = projects.Touch(u);
            bar.Set(now.title == "" ? "새 프로젝트" : now.title, "여는 중");
            work.Visible = true; bar.Visible = !full; home.Visible = false; work.BringToFront(); bar.SendToBack(); work.Focus();
            if (same) Where(); else work.CoreWebView2.Navigate(u.AbsoluteUri);
        }
        async void GoHome()
        {
            Program.Trace("목록으로 " + home.Visible); if (home.Visible) return;
            if (full) SetFull(false);
            try { await Shoot(); } catch (Exception e) { Program.Log(e); }
            Program.Trace("찍기 끝");
            // 목록으로 나가면 음악이 계속 나오지 않게 멈춘다
            try { await work.CoreWebView2.ExecuteScriptAsync("document.querySelectorAll('audio,video').forEach(e=>e.pause())"); work.CoreWebView2.IsMuted = true; } catch (Exception e) { Program.Log(e); }
            home.Visible = true; work.Visible = false; bar.Visible = false; home.BringToFront(); home.Focus(); HomeTitle(); Push();
        }
        void Where()
        {
            string s = work.CoreWebView2.Source; if (target == null) return;
            work.CoreWebView2.IsMuted = home.Visible;
            if (ArtifactUrl.IsClaudeHome(s) && returns < 3) { returns++; work.CoreWebView2.Navigate(target.AbsoluteUri); return; }
            bar.Set(bar.Title, ArtifactUrl.IsLogin(s) ? LoginNote : "");
        }
        bool OnArtifact() => target != null && Uri.TryCreate(work.CoreWebView2.Source, UriKind.Absolute, out Uri u) && ArtifactUrl.Key(u) == ArtifactUrl.Key(target);
        async void TitleFromPage()
        {
            // 로그인 화면은 주소보다 제목이 먼저 바뀐다. 잠깐 기다려 아직 그 아티팩트일 때만 이름으로 쓴다.
            var was = now; await Task.Delay(1200);
            if (IsDisposed || now == null || now != was || !OnArtifact()) return;
            string t = Regex.Replace(work.CoreWebView2.DocumentTitle ?? "", @"\s*[|\-–—·]\s*Claude\s*$", "").Trim();
            t = Regex.Replace(t, @"\s*(애니메틱|[|\-–—·]\s*시냅스 애니메틱 스튜디오)\s*$", "").Trim();
            if (Regex.IsMatch(t, @"^(로그인|log ?in|sign ?in)\b", RegexOptions.IgnoreCase) || t == "Claude" && !named) bar.Set(bar.Title, LoginNote);
            if (t == "" || t == "Claude" || Regex.IsMatch(t, @"^(로그인|log ?in|sign ?in)\b", RegexOptions.IgnoreCase) || t.StartsWith("claude.ai") || t.StartsWith("http")) return;
            named = true; if (now.title != t) { now.title = t; projects.Save(); }
            Text = t + " - " + Program.Name; bar.Set(t, bar.Note == "여는 중" ? "" : bar.Note);
        }
        /// 목록에 보일 미리보기. 로그인 화면 같은 다른 쪽은 찍지 않는다.
        async Task Shoot()
        {
            if (now == null || !named || !OnArtifact() || !work.Visible) return;
            using (var ms = new MemoryStream())
            {
                var shot = work.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Jpeg, ms);
                if (await Task.WhenAny(shot, Task.Delay(2500)) != shot) return;
                await shot; ms.Position = 0;
                using (var src = Image.FromStream(ms)) using (var dst = new Bitmap(640, 360)) using (var g = Graphics.FromImage(dst))
                {
                    float k = Math.Max(640f / src.Width, 360f / src.Height); g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.DrawImage(src, (640 - src.Width * k) / 2, 0, src.Width * k, src.Height * k);
                    dst.Save(projects.ThumbPath(now), System.Drawing.Imaging.ImageFormat.Jpeg);
                }
            }
            projects.Save();
        }

        /* 목록 화면과 주고받기 */
        void OnMessage(object s, CoreWebView2WebMessageReceivedEventArgs e)
        {
            if (!e.Source.StartsWith("https://studio.synapse/") && !Studio.Mine(e.Source)) return;
            var m = json.Deserialize<Dictionary<string, string>>(e.WebMessageAsJson); m.TryGetValue("url", out string url);
            switch (m["do"])
            {
                case "intro": intro.TrySetResult(true); break;
                case "ready": homeReady = true; Push(); break;
                case "open": var u = ArtifactUrl.Parse(url); if (u != null) Open(u); else home.CoreWebView2.PostWebMessageAsJson("{\"bad\":true}"); break;
                case "remove": projects.Remove(url); Push(); break;
                case "clip": string c = ""; try { c = Clipboard.GetText(); } catch (ExternalException) { } var v = ArtifactUrl.Parse(c); home.CoreWebView2.PostWebMessageAsJson(json.Serialize(new { clip = v?.AbsoluteUri ?? "" })); break;
            }
        }
        readonly TaskCompletionSource<bool> intro = new TaskCompletionSource<bool>();
        /// 창 이름: 편집 중인 프로젝트 이름
        void HomeTitle() { string t = Regex.Replace(home.CoreWebView2?.DocumentTitle ?? "", @"\s*-\s*Synapse Animatic Studio$", ""); Text = t == "" || t == "프로젝트" || t == "Project" || t == Program.Name || t.StartsWith("Synapse") ? Program.Name : t + " - " + Program.Name; }
        void OpenFolder(string d)
        {
            Studio.Start(d).ContinueWith(t => { if (t.IsFaulted) { Program.Log(t.Exception); return; } BeginInvoke((Action)(() => { if (!home.Visible) GoHome(); home.CoreWebView2.Navigate(t.Result.AbsoluteUri); })); });
        }
        void Push()
        {
            if (!homeReady) return;
            home.CoreWebView2.PostWebMessageAsJson(json.Serialize(new
            {
                version = Application.ProductVersion.Split('+')[0],
                projects = projects.Items.OrderByDescending(p => p.opened).Select(p => new { p.url, p.title, opened = (p.opened.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds, thumb = p.thumb != null && File.Exists(Path.Combine(projects.ThumbDir, p.thumb)) ? "https://thumbs.synapse/" + p.thumb + "?" + File.GetLastWriteTimeUtc(Path.Combine(projects.ThumbDir, p.thumb)).Ticks : null })
            }));
        }

        /* 창 */
        static void External(string s) { if (Uri.TryCreate(s, UriKind.Absolute, out Uri u) && (u.Scheme == "https" || u.Scheme == "http")) try { Process.Start(new ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true }); } catch (Exception e) { Program.Log(e); } }
        void ToggleFull() => SetFull(!full);
        void SetFull(bool on)
        {
            if (on == full) return; full = on; SuspendLayout();
            if (on) { before = WindowState; WindowState = FormWindowState.Normal; normal = Bounds; FormBorderStyle = FormBorderStyle.None; Bounds = Program.Hidden ? new Rectangle(-6000, 0, 1920, 1080) : Screen.FromControl(this).Bounds; bar.Visible = false; }
            else { FormBorderStyle = FormBorderStyle.Sizable; Bounds = normal; WindowState = before; bar.Visible = !home.Visible; }
            ResumeLayout();
        }
        protected override bool ProcessCmdKey(ref Message m, Keys k) => Shortcut(k) || base.ProcessCmdKey(ref m, k);
        /// 글쇠는 창에 있든 웹 화면에 있든 같은 곳으로 모인다
        bool Shortcut(Keys k)
        {
            Program.Trace("글쇠 " + k);
            if (k == Keys.F11) { ToggleFull(); return true; }
            if (k == Keys.F5) { (home.Visible ? home : work).CoreWebView2?.Reload(); return true; }
            if (k == (Keys.Control | Keys.O)) { if (home.Visible && Studio.Url != null) home.CoreWebView2.Navigate(Studio.Url.GetLeftPart(UriPartial.Authority) + "/"); else GoHome(); return true; }
            return false;
        }
        void Called()
        {
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            if (!Program.Hidden) Activate();
            string f = Path.Combine(Program.DataDir, "열기.txt");
            try { if (File.Exists(f)) { string s = File.ReadAllText(f), d = Program.Folder(s); var u = ArtifactUrl.Parse(s); File.Delete(f); if (d != null) OpenFolder(d); else if (u != null) Open(u); } } catch (IOException e) { Program.Log(e); }
        }
        string BoundsFile => Path.Combine(Program.DataDir, "창.txt");
        void RestoreBounds_()
        {
            var a = Screen.PrimaryScreen.WorkingArea; Bounds = new Rectangle(a.X + a.Width / 20, a.Y + a.Height / 20, a.Width * 9 / 10, a.Height * 9 / 10); bool max = true;
            try { var v = File.ReadAllText(BoundsFile).Split(',').Select(int.Parse).ToArray(); var r = new Rectangle(v[0], v[1], v[2], v[3]); if (Screen.AllScreens.Any(x => { var i = Rectangle.Intersect(x.WorkingArea, r); return i.Width > 200 && i.Height > 200; })) Bounds = r; max = v[4] == 1; } catch { }
            if (max) WindowState = FormWindowState.Maximized;
            // 검수용: 화면 밖에 두고 앞으로 나서지 않는다
            if (Program.Hidden) { WindowState = FormWindowState.Normal; Bounds = new Rectangle(-6000, 0, 1500, 900); ShowInTaskbar = false; }
        }
        protected override bool ShowWithoutActivation => Program.Hidden;
        bool closing;
        protected override async void OnFormClosing(FormClosingEventArgs e)
        {
            if (closing) { Studio.Stop(); base.OnFormClosing(e); return; }
            if (full) SetFull(false);
            var r = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            try { File.WriteAllText(BoundsFile, $"{r.X},{r.Y},{r.Width},{r.Height},{(WindowState == FormWindowState.Maximized ? 1 : 0)}"); } catch { }
            if (e.CloseReason == CloseReason.UserClosing && work.CoreWebView2 != null && work.Visible) { e.Cancel = true; closing = true; try { await Shoot(); } catch (Exception x) { Program.Log(x); } Close(); return; }
            Studio.Stop(); base.OnFormClosing(e);
        }
        void Fail(Exception x)
        {
            Program.Log(x);
            MessageBox.Show(this, x is WebView2RuntimeNotFoundException ? "이 PC에 Microsoft Edge WebView2 런타임이 없습니다. 윈도우 업데이트를 한 뒤 다시 켜 주세요." : "프로그램을 시작하지 못했습니다.\n\n" + x.Message, Program.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
            Close();
        }
    }
}
