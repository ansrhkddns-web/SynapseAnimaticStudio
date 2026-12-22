using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace SynapseAnimaticStudio
{
    static class Dialogs
    {
        static ComboBox Pick(params (string, string)[] items) => Ui.Combo(items, items[0].Item1, v => { });
        public static void Pack(Editor e)
        {
            var c = new CheckBox { Content = L.T("생성 프롬프트도 넣기"), Margin = new Thickness(0, 14, 0, 0) }; Dialog d = null;
            d = new Dialog(L.T("애니메틱 내보내기"), Ui.Col(Ui.Text(L.T("다른 사람이 열 수 있는 폴더를 만듭니다. 타임라인에 쓴 파일만 복사하고, 폴더 이름·기록·요청은 넣지 않습니다."), wrap: true), c)).With(L.T("취소"), () => d.Close()).With(L.T("내보내기"), async () => { d.Close(); App.Win.Toast(L.T("애니메틱을 만드는 중"), ms: 600000); try { var r = await Server.Post(e.P("animatic-pack"), J.Obj("prompts", c.IsChecked == true)); App.Win.Toast(L.T("애니메틱을 만들었습니다"), "", L.T("폴더 열기"), () => e.Reveal(Path.Combine(r["dir"].Str(), "animatic.json")), 15000); } catch (ServerError x) { Editor.Bad(x); } }, true); d.Go();
        }
        public static void Export(Editor e)
        {
            Dialog d = null; if (e.Exporting) { var b = new ProgressBar { Maximum = 1, Height = 8 }; void P(double v) { if (e.Exporting) b.Value = v; else d.Close(); } e.Progress += P; d = new Dialog(L.T("내보내기"), b, 400).With(L.T("내보내기 취소"), () => { e.CancelExport(); d.Close(); }).With(L.T("닫기"), () => d.Close(), true); d.Closed += (s, a) => e.Progress -= P; d.Go(); return; }
            var p = e.Doc; if (p.Length == 0) { App.Win.Toast(L.T("타임라인이 비어 있습니다"), "bad"); return; }
            var name = new TextBox { Text = p.Name }; var kind = Pick(("h264", "MP4 (H.264)"), ("hevc", "MP4 (H.265)"), ("wav", L.T("소리만 (WAV)"))); var range = e.Range == null ? Pick(("all", L.T("전체"))) : Pick(("all", L.T("전체")), ("io", L.T("시작점부터 끝점까지"))); var hs = new[] { p.H, 2160, 1440, 1080, 720, 540 }.Where(h => h <= p.H).Distinct().Select(h => (h.ToString(), $"{(int)Math.Round(h * (double)p.W / p.H / 2) * 2} × {h}")).ToArray(); var size = Pick(hs); var q = Pick(("high", L.T("납품용")), ("max", L.T("최고")), ("draft", L.T("확인용"))); var est = Ui.Text("", "Mute");
            void Guess() { bool wav = kind.Value() == "wav"; size.IsEnabled = q.IsEnabled = !wav; var (a, z) = range.Value() == "io" && e.Range is (int x, int y) ? (x, y) : (0, p.Length); double sec = (z - a) / p.Fps; int h = int.Parse(size.Value()); double bits = wav ? 48000 * 32 : h * (double)h * p.W / p.H * p.Fps * Render.Quality[q.Value()] * (kind.Value() == "hevc" ? .6 : 1) + 192000; est.Text = L.T("{0}, 약 {1}", M.Short(z - a, p.Fps), Size(sec * bits / 8)); } foreach (var c in new[] { kind, range, size, q }) c.SelectionChanged += (s, a) => Guess(); Guess();
            var g = new Grid(); Dialog.Form(g, L.T("파일 이름"), name); Dialog.Form(g, L.T("형식"), kind); Dialog.Form(g, L.T("내보내기 범위"), range); Dialog.Form(g, L.T("해상도"), size); Dialog.Form(g, L.T("화질"), q); Dialog.Form(g, L.T("크기 예상"), est);
            d = new Dialog(L.T("영상 내보내기"), g).With(L.T("취소"), () => d.Close()).With(L.T("내보내기"), async () =>
            {
                var (a, z) = range.Value() == "io" && e.Range is (int i0, int i1) ? (i0, i1) : (0, p.Length); var o = new Render.Options { From = a, To = z, Height = int.Parse(size.Value()), Codec = kind.Value() == "hevc" ? 1 : 0, Quality = Render.Quality[q.Value()], SoundOnly = kind.Value() == "wav" }; var n = name.Text.Trim(); d.Close(); try { var (_, done) = await e.Export(n == "" ? p.Name : n, o); _ = done.ContinueWith(t => t.Exception); } catch (Exception x) when (x is EngineError || x is ServerError) { Editor.Bad(x); }
            }, true); d.Go();
        }
        static string Size(double b) => b > 1e9 ? (b / 1e9).ToString("0.0") + " GB" : Math.Max(1, Math.Round(b / 1e6)) + " MB";
        public static async void Connect(string dir)
        {
            J h; try { h = await Server.Get("home"); } catch (ServerError e) { Editor.Bad(e); return; } var market = h["market"].Str(); FrameworkElement Code(string s) { var t = new TextBox { Text = s, IsReadOnly = true, FontFamily = new System.Windows.Media.FontFamily("Consolas, Malgun Gothic"), TextWrapping = TextWrapping.Wrap, Padding = new Thickness(6, 5, 6, 5) }; Button b = null; b = Ui.IconButton("copy", L.T("복사"), () => { try { Clipboard.SetText(s); b.Content = Icons.Make("check"); } catch (System.Runtime.InteropServices.COMException x) { Editor.Bad(x); } }); b.Margin = new Thickness(4, 0, 0, 0); return new DockPanel { Margin = new Thickness(0, 7, 0, 0) }.Add(b.Dock(Dock.Right), t); }
            var then = Ui.Text(L.T("그다음 클로드에게 이렇게 말하세요"), wrap: true); then.Margin = new Thickness(0, 16, 0, 0); Dialog d = null; d = new Dialog(L.T("클로드 연결하기"), Ui.Col(Ui.Text(L.T("클로드 코드에 플러그인을 한 번 설치하면, 클로드가 이 프로젝트를 읽고 편집하고 요청에 답할 수 있습니다."), wrap: true), Code("claude plugin marketplace add " + (market.Any(char.IsWhiteSpace) ? "\"" + market + "\"" : market)), Code("claude plugin install animatic-studio@synapse-ent"), then, Code(L.T("{0} 프로젝트를 열고 내가 남긴 요청을 반영해 줘", string.IsNullOrEmpty(dir) ? "…" : dir))), 580).With(L.T("닫기"), () => d.Close(), true); d.Go();
        }
        public static void Keys(Editor e)
        {
            var body = new StackPanel(); var find = new TextBox { Tag = L.T("이름 찾기"), Margin = new Thickness(0, 0, 0, 10) }; void Fill()
            {
                body.Children.Clear(); var q = find.Text.Trim().ToLowerInvariant(); var seen = new HashSet<string>(); foreach (var (name, items) in e.MainMenu().Concat(new[] { (L.T("클로드"), new object[] { "req", "pin" }), (L.T("소스"), new object[] { "insert", "over" }) }))
                {
                    var L_ = items.OfType<string>().Select(i => e.Cmds[i]).Where(c => c.Key != null && seen.Add(c.Id) && (q == "" || L.T(c.Label).ToLowerInvariant().Contains(q) || KeyNames.Pretty(c.Key).ToLowerInvariant().Contains(q))).ToList(); if (L_.Count == 0) continue; var h = Ui.Text(L.T(name), "Acc", 0, true); h.Margin = new Thickness(0, 8, 0, 4); body.Children.Add(h); var g = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
                    foreach (var c in L_) g.Children.Add(Ui.Grid("22", "24 * 118").Add((c.Icon == null ? new Border() : Icons.Make(c.Icon, 15)).At(0, 0), Ui.Text(L.T(c.Label)).At(0, 1), Ui.Text(KeyNames.Pretty(c.Key), "Mute").At(0, 2))); body.Children.Add(g);
                }
            }
            Fill(); find.TextChanged += (s, a) => Fill(); var sc = Ui.Scroll(body); sc.Height = 520; Dialog d = null; d = new Dialog(L.T("단축키"), new DockPanel().Add(find.Dock(Dock.Top), sc), 720).With(L.T("닫기"), () => d.Close(), true); d.Go();
        }
        public static async void Settings()
        {
            J h; try { h = await Server.Get("home"); } catch (ServerError e) { Editor.Bad(e); return; } var dir = new TextBox { Text = h["config"]["ffmpeg"].Str() }; var pick = Ui.Button(L.T("폴더 고르기"), () => { var f = Folder.Pick(L.T("ffmpeg 폴더"), dir.Text); if (f != null) dir.Text = f; }); pick.Margin = new Thickness(6, 0, 0, 0); var lang = Ui.Combo(new[] { ("ko", "한국어"), ("en", "English") }, L.Lang, v => { }); var g = new Grid(); Dialog.Form(g, L.T("ffmpeg 폴더"), new DockPanel().Add(pick.Dock(Dock.Right), dir)); Dialog.Form(g, "", Ui.Text(h["ffmpeg"].Str() != "" ? L.T("찾음: {0}", h["ffmpeg"].Str()) : L.T("ffmpeg를 찾지 못했습니다. 영상을 가져오려면 필요합니다."), "Mute", wrap: true)); Dialog.Form(g, L.T("언어"), lang); Dialog.Form(g, L.T("그래픽"), Ui.Text(App.Win.Card, "Mute", wrap: true));
            Dialog d = null; d = new Dialog(L.T("설정"), g, 520).With(L.T("취소"), () => d.Close()).With(L.T("저장"), async () => { try { await Server.Post("config", J.Obj("ffmpeg", dir.Text.Trim() == "" ? null : dir.Text.Trim()).With("lang", lang.Value())); } catch (ServerError e) { Editor.Bad(e); return; } d.Close(); if (lang.Value() != L.Lang) { Prefs.Set("lang", lang.Value()); await App.Win.Speak(lang.Value()); } }, true); d.Go();
        }
        public static void About() { Dialog d = null; var t = Ui.Text(App.Title, "Ink", 20, true); t.FontFamily = App.Brand; var rest = Ui.Text(L.T("버전 {0}", App.Version) + "\nSYNAPSE ENT\n\n" + L.T("그래픽") + ": " + App.Win.Card, "Mute", wrap: true); rest.Margin = new Thickness(0, 8, 0, 0); d = new Dialog(L.T("프로그램 정보"), Ui.Col(t, rest), 400).With(L.T("깃허브에서 보기"), () => Web("https://github.com/ansrhkddns-web/SynapseAnimaticStudio")).With(L.T("닫기"), () => d.Close(), true); d.Go(); }
        public static void Web(string url) { if (App.Test) { Check.Opened = url; return; } try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); } catch (System.ComponentModel.Win32Exception e) { Editor.Bad(e); } }
        /// Open the artifact at an address, or an animatic file
        public static void Load(Editor e, string address = null)
        {
            var url = new TextBox { Tag = "https://claude.ai/artifact/…", MinHeight = 28 }; string clip = ""; if (!App.Test) try { clip = Clipboard.GetText(); } catch (System.Runtime.InteropServices.COMException) { } url.Text = address ?? (Artifacts.Parse(clip) is Uri c && c.Host == "claude.ai" ? c.AbsoluteUri : e != null ? Artifacts.Of(e.Dir)?.Url ?? "" : "");
            var hint = Ui.Text(L.T("아티팩트를 그대로 엽니다. 여기서 고르고 고친 것은 아티팩트에 남고, 클로드가 바꾼 것도 이 화면에 나타납니다."), "Mute", wrap: true); var g = new Grid(); Dialog.Form(g, L.T("클로드 주소"), url); Dialog.Form(g, "", hint); Dialog d = null; void With(Action<Uri> go) { var u = Artifacts.Parse(url.Text); if (u == null) { hint.Text = L.T("클로드 아티팩트 주소를 넣어 주세요"); hint.Foreground = Ui.B("Req"); return; } d.Close(); go(u); }
            d = new Dialog(L.T("애니메틱 불러오기"), g, 600).With(L.T("파일에서 고르기"), async () => { d.Close(); var f = MainWindow.PickAnimatic(e?.Dir); if (f == null) return; if (e != null) await e.LoadAnimatic(f); else await App.Win.OpenAnimatic(f); }).With(L.T("내 프로젝트로 복사"), () => With(u => CopyTo(u, e))).With(L.T("취소"), () => d.Close()).With(L.T("불러오기"), () => With(App.Win.Watch), true); d.Loaded += (s, a) => { url.Focus(); url.SelectAll(); }; d.Go();
        }
        /// Copy the films and shots of an artifact into a project on this computer
        public static void CopyTo(Uri u, Editor e)
        {
            var where = new ComboBox { MinWidth = 260 }; var a = Artifacts.Find(u); var dir = a?.Dir != null && File.Exists(Path.Combine(a.Dir, "project.json")) ? a.Dir : null; void Add(string tag, string text) => where.Items.Add(new ComboBoxItem { Tag = tag, Content = text }); if (dir != null) Add(dir, L.T("이어서 반영: {0}", Path.GetFileName(dir))); if (e != null && !string.Equals(dir, e.Dir, StringComparison.OrdinalIgnoreCase)) Add(e.Dir, L.T("지금 프로젝트: {0}", e.Doc.Name)); Add("", L.T("새 프로젝트로")); where.SelectedIndex = dir == null && e != null && e.Doc.Clips.Count > 0 ? 1 : 0;
            var hint = Ui.Text("", "Mute", wrap: true); void Hint() => hint.Text = where.Value() == dir ? L.T("클로드가 바꾼 것만 반영하고, 직접 고친 것은 그대로 둡니다.") : L.T("영상과 컷을 이 컴퓨터로 받아 새 프로젝트로 편집합니다. 아티팩트는 그대로 둡니다."); where.SelectionChanged += (s, x) => Hint(); Hint(); var g = new Grid(); Dialog.Form(g, L.T("넣을 곳"), where); Dialog.Form(g, "", hint);
            Dialog d = null; d = new Dialog(L.T("내 프로젝트로 복사"), g, 520).With(L.T("취소"), () => d.Close()).With(L.T("복사"), async () => { var to = where.Value(); d.Close(); await App.Win.LoadAddress(u, to); }, true); d.Go();
        }
        /// The page has nothing for the studio. Claude can add it, so give the words to ask with.
        public static void NoData(Uri u) { var t = new TextBox { Text = L.T("이 아티팩트에 시냅스 애니메틱 스튜디오가 읽을 animatic.json을 넣어 줘. 샷 순서와 길이, 영상·그림·소리 파일을 담아 줘. 주소: {0} 형식: {1}", u.AbsoluteUri, "https://github.com/ansrhkddns-web/SynapseAnimaticStudio/blob/main/docs/ANIMATIC.md"), IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MinHeight = 80, Margin = new Thickness(0, 12, 0, 0) }; Dialog d = null; d = new Dialog(L.T("애니메틱 불러오기"), Ui.Col(Ui.Text(L.T("이 주소에는 스튜디오가 읽을 자료(animatic.json)가 없습니다. 클로드에게 아래 글을 보내면 넣어 줍니다."), wrap: true), t), 520).With(L.T("닫기"), () => d.Close()).With(L.T("복사"), () => { try { if (!App.Test) Clipboard.SetText(t.Text); App.Win.Toast(L.T("복사했습니다")); } catch (System.Runtime.InteropServices.COMException x) { Editor.Bad(x); } d.Close(); }, true); d.Go(); }
        public static void NewProject(J h)
        {
            var name = new TextBox { Text = L.T("새 프로젝트") }; var dir = new TextBox { Text = Prefs.Get("projects").Str(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Animatic")) }; var pick = Ui.Button(L.T("폴더 고르기"), () => { var f = Folder.Pick(L.T("저장 위치"), dir.Text); if (f != null) dir.Text = f; }); pick.Margin = new Thickness(6, 0, 0, 0); var size = Pick(("1920x1080", "1920 × 1080 (16:9)"), ("3840x2160", "3840 × 2160 (16:9)"), ("1080x1920", "1080 × 1920 (9:16)"), ("1080x1350", "1080 × 1350 (4:5)"), ("1080x1080", "1080 × 1080 (1:1)"), ("2048x858", "2048 × 858 (2.39:1)")); var fps = Pick(new[] { "24", "25", "30", "50", "60", "23.976", "29.97" }.Select(x => (x, x)).ToArray());
            var g = new Grid(); Dialog.Form(g, L.T("이름"), name); Dialog.Form(g, L.T("저장 위치"), new DockPanel().Add(pick.Dock(Dock.Right), dir)); Dialog.Form(g, L.T("화면 크기"), size); Dialog.Form(g, L.T("초당 프레임"), fps); Dialog d = null;
            d = new Dialog(L.T("새 프로젝트"), g, 520).With(L.T("취소"), () => d.Close()).With(L.T("만들기"), async () => { var n = name.Text.Trim(); if (n == "") return; var wh = size.Value().Split('x'); try { var r = await Server.Post("create", J.Obj("dir", Path.Combine(dir.Text.Trim(), Regex.Replace(n, "[\\\\/:*?\"<>|]", "_")), "options", J.Obj("name", n, "width", int.Parse(wh[0]), "height", int.Parse(wh[1]), "fps", double.Parse(fps.Value(), System.Globalization.CultureInfo.InvariantCulture)))); Prefs.Set("projects", dir.Text.Trim()); d.Close(); await App.Win.Open(r["key"].Str()); } catch (Exception e) when (e is ServerError || e is ArgumentException) { Editor.Bad(e); } }, true); d.Loaded += (s, e) => { name.Focus(); name.SelectAll(); }; d.Go();
        }
    }
}
