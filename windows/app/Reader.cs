using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace SynapseAnimaticStudio
{
    /// Reads the animatic out of a Claude artifact: animatic.json (or a script tag with the id "animatic") and the files it names.
    /// The page opens in a small browser of its own, because most artifacts need the user's sign-in. The user signs in there and nowhere else:
    /// the program never sees a password, and it only asks the artifact's own frame for files, never claude.ai itself.
    class Reader : Dialog
    {
        /// The page was read, but it holds nothing for the studio
        public class Empty : Exception { }
        class Frame { public Func<string, Task<string>> Eval; public string Host = "?"; public bool Gone, Asked; public DateTime Seen = DateTime.UtcNow; }
        const string Ext = "mp4|m4v|mov|mkv|webm|avi|wav|mp3|m4a|aac|flac|ogg|opus|png|jpg|jpeg|webp|gif|bmp|avif"; const long Most = 4L << 30;
        readonly Uri at; readonly Func<J, string> where; readonly Func<Reader, Task> then; readonly WebView2 web = new WebView2(); readonly Coming look = new Coming(170, "주소 열기", "영상 받기", "컷 나누기", "타임라인에 펼치기"); readonly RowDefinition row = new RowDefinition { Height = new GridLength(1) }; readonly List<Frame> frames = new List<Frame>(); bool shut, big, hold; int returns;
        public string Result, Label; public Exception Error; public readonly List<string> Failed = new List<string>();

        /// where: gets the animatic, answers the project folder the files go to
        /// then: puts what was read into the project, while the window still shows how far it is
        public Reader(Uri at, Func<J, string> where, Func<Reader, Task> then) : base(L.T("내 프로젝트로 복사"), new Grid(), 600)
        {
            this.at = at; this.where = where; this.then = then; look.Say.Text = L.T("주소를 여는 중"); look.Step(0); var g = (Grid)((DockPanel)Content).Children.OfType<Grid>().First(); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); g.RowDefinitions.Add(row); g.Children.Add(look.At(0, 0)); web.Margin = new Thickness(0, 12, 0, 0); g.Children.Add(web.At(1, 0)); With(L.T("취소"), Close);
            Loaded += async (s, e) => { try { await Go_(); if (!shut && Result != null) { hold = true; Foot.Visibility = Visibility.Hidden; try { await then(this); } finally { hold = false; } } } catch (Exception x) when (!shut) { Error = x; } catch (Exception x) { App.Log(x); } if (!shut) Close(); }; Closed += (s, e) => { shut = true; Browser.Close(web); }; Closing += (s, e) => { if (hold) e.Cancel = true; };
        }

        async Task Go_()
        {
            var c = await Browser.Open(web, () => shut); if (c == null) return; c.IsMuted = true; c.DownloadStarting += (s, e) => e.Cancel = true;
            c.FrameCreated += (s, e) => Take(e.Frame); c.SourceChanged += (s, e) => { if (Browser.Start(c.Source) && returns++ < 3) c.Navigate(at.AbsoluteUri); };
            if (at.Host != "claude.ai") frames.Add(new Frame { Eval = c.ExecuteScriptAsync, Host = "local" }); c.Navigate(at.AbsoluteUri);
            var began = DateTime.UtcNow; Frame f = null; J doc = null; var empty = new HashSet<Frame>();
            for (; ; )
            {
                await Task.Delay(250); if (shut) return; foreach (var x in frames.Where(x => !x.Gone && x.Host != "claude.ai").ToList())
                {
                    J r; try { r = await Ask(x, x.Asked ? Poll : Probe); x.Asked = true; } catch (Exception e) when (e is InvalidOperationException || e is System.Runtime.InteropServices.COMException || e is FormatException) { x.Asked = false; continue; }
                    var k = r["s"].Str(); if (k == "ok") { doc = J.Parse(r["t"].Str()); f = x; break; } if (k == "none") empty.Add(x); if (k != "wait") x.Asked = false;
                }
                if (f != null) break; var old = DateTime.UtcNow - began;
                if (old.TotalSeconds > 12 && frames.Any(x => !x.Gone && empty.Contains(x) && (x.Host == "local" && !big || x.Host.EndsWith("claudeusercontent.com")) && (DateTime.UtcNow - x.Seen).TotalSeconds > 8)) throw new Empty();
                if (!big && old.TotalSeconds > 7 && (at.Host == "claude.ai" || App.Test && at.Query == "?signin") && !frames.Any(x => !x.Gone && x.Host.EndsWith("claudeusercontent.com"))) Grow();
            }
            if (big) Shrink(); Label = doc["name"].Str(Browser.Name(c.DocumentTitle)); await Files(f, doc);
        }
        void Take(CoreWebView2Frame w)
        {
            var f = new Frame { Eval = w.ExecuteScriptAsync }; frames.Add(f); w.Destroyed += (s, e) => f.Gone = true; w.NavigationStarting += (s, e) => { f.Host = Uri.TryCreate(e.Uri, UriKind.Absolute, out var u) ? u.Host : ""; f.Asked = false; f.Seen = DateTime.UtcNow; }; try { w.FrameCreated += (s, e) => Take(e.Frame); } catch (NotImplementedException) { }
        }
        /// The page needs the user (a sign-in, usually): show it
        void Grow() { big = true; look.Say.Text = L.T("클로드에 로그인해 주세요. 처음 한 번만 하면 됩니다. 애니메틱이 열리면 나머지는 알아서 읽습니다."); SizeToContent = SizeToContent.Manual; ResizeMode = ResizeMode.CanResize; row.Height = new GridLength(1, GridUnitType.Star); MaxHeight = double.PositiveInfinity; Place(1080, 800); }
        void Shrink() { big = false; row.Height = new GridLength(1); Place(600, 380); }
        void Place(double w, double h) { Width = w; Height = h; if (App.Test) return; Left = Owner.WindowState == WindowState.Maximized ? (SystemParameters.WorkArea.Width - w) / 2 : Owner.Left + (Owner.ActualWidth - w) / 2; Top = Math.Max(0, Owner.WindowState == WindowState.Maximized ? (SystemParameters.WorkArea.Height - h) / 2 : Owner.Top + (Owner.ActualHeight - h) / 2); }

        static async Task<J> Ask(Frame f, string js) { var s = await f.Eval(js); var r = J.Parse(string.IsNullOrEmpty(s) ? "null" : s); return r.V is string t ? J.Parse(t) : r; }
        const string Poll = "JSON.stringify(window.__sas||{s:'lost'})", Probe = @"(()=>{window.__sas={s:'wait'};(async()=>{let t='';const ok=(x)=>{try{return !!JSON.parse(x).animatic}catch{return false}};
try{const r=await fetch('animatic.json',{cache:'no-store'});if(r.ok)t=await r.text()}catch{}
if(!ok(t))t=document.getElementById('animatic')?.textContent||'';window.__sas=ok(t)?{s:'ok',t}:{s:document.readyState==='complete'?'none':'soon'}})();return JSON.stringify(window.__sas)})()";
        /// One file, in pieces, so a long film never sits in memory
        const string Begin = @"((url,tag)=>{const o=window.__sasf={q:[],n:0,all:0,s:'wait',tag:''};(async()=>{try{const stop=new AbortController(),r=await fetch(url,{cache:'no-store',signal:stop.signal});if(!r.ok)throw new Error('HTTP '+r.status);
const h=(k)=>r.headers.get(k)||'',size=+h('content-length')||0,t=h('etag')||(h('last-modified')&&h('last-modified')+'/'+size);o.tag=t;o.all=size;if(t&&t===tag){o.s='same';stop.abort();return}if(/text\/html/.test(h('content-type')))throw new Error('not found');
const b=r.body.getReader();for(;;){while(o.q.length>64)await new Promise(k=>setTimeout(k,20));const x=await b.read();if(x.done)break;o.q.push(x.value);o.n+=x.value.length}o.s='done'}catch(e){o.s='bad';o.m=String(e.message||e)}})();return '1'})",
            Next = @"(()=>{const o=window.__sasf;if(!o)return JSON.stringify({s:'bad',m:'lost'});let s='',n=0;while(o.q.length&&n<3e6){const a=o.q.shift();n+=a.length;for(let i=0;i<a.length;i+=32768)s+=String.fromCharCode.apply(null,a.subarray(i,i+32768))}return JSON.stringify({s:o.q.length?'wait':o.s,m:o.m,n:o.n,all:o.all,tag:o.tag,d:btoa(s)})})()";

        async Task Files(Frame f, J doc)
        {
            var home = Path.Combine(where(doc), "animatic"); Directory.CreateDirectory(home); var note = Path.Combine(home, "source.json"); var old = J.Null; try { if (File.Exists(note)) old = J.Parse(File.ReadAllText(note)); } catch (Exception e) when (e is IOException || e is FormatException || e is IndexOutOfRangeException) { App.Log(e); }
            if (old["url"].Str() != at.AbsoluteUri) old = J.Null; var kept = old["files"].Map ?? new Dictionary<string, J>(); var got = new Dictionary<string, J>();
            var refs = new[] { "shots", "sound" }.SelectMany(k => doc[k]).SelectMany(x => new[] { x["file"] }.Concat(x["takes"])).Select(x => Bare(x.Str())).Where(x => x != "").Distinct().ToList(); look.Shots = Shape_(doc); var file_ = doc["shots"].Select(x => Bare(x["file"].Str())).ToList(); var came = new HashSet<string>(); look.Here = i => came.Contains(file_[i]);
            for (int i = 0; i < refs.Count; i++)
            {
                int no = i + 1; void Tell(double part, long n) { look.Step(1, L.T("파일 받는 중 {0} / {1}", no, refs.Count) + (n > 1 << 20 ? "  ·  " + (n >> 20) + " MB" : ""), (no - 1 + part) / refs.Count); } Tell(0, 0);
                var r = refs[i]; var tmp = Path.Combine(home, "part.tmp"); try { got[r] = await One(f, r, home, tmp, kept.TryGetValue(r, out var k) ? k : J.Null, Tell); } catch (Exception e) when (!shut && (e is IOException || e is FormatException || e is InvalidOperationException || e is System.Runtime.InteropServices.COMException)) { App.Log(e); Failed.Add(r.Length > 60 ? r.Substring(0, 60) + "…" : r); if (kept.TryGetValue(r, out var b) && File.Exists(Path.Combine(home, b["name"].Str()))) got[r] = b; } if (shut) return; came.Add(r);
            }
            // Only files that came from the page are named, so an animatic can never point at something else on this computer
            J Name_(J x) { var s = x.Str(); var b = Bare(s); return J.Of((got.TryGetValue(b, out var n) ? n["name"].Str() : "missing/" + Regex.Replace(b.Length > 80 ? b.Substring(0, 80) : b, @"[^\w.-]", "_")) + s.Substring(b.Length)); }
            var o = doc.Without("rev", "requests"); foreach (var k in new[] { "shots", "sound" }) if (o[k].Count > 0) o = o.With(k, o[k].Select(x => { if (x["file"].Str() != "") x = x.With("file", Name_(x["file"])); if (x["takes"].Count > 0) x = x.With("takes", x["takes"].Select(Name_).ToList()); return x; }).ToList());
            if (o["name"].Str() == "" && Label != "") o = o.With("name", Label); File.WriteAllText(note, J.Obj("url", at.AbsoluteUri, "files", got).ToString()); var file = Path.Combine(home, "animatic.json"); File.WriteAllText(file, o.ToString()); Result = file;
        }
        /// Where the shots will lie, before anything of them is here
        static List<(double, double)> Shape_(J doc)
        {
            double at = 0, one = doc["units"].Str() == "frames" ? doc["fps"].Num(24) : 1; return doc["shots"].Select(x => { var t = Regex.Match(x["file"].Str(), @"#t=([\d.]+),([\d.]+)$"); double a = x["start"].Num(at), n = x["dur"].Num(t.Success ? (double.Parse(t.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture) - double.Parse(t.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)) * one : 3 * one); at = a + n; return (a, n); }).ToList();
        }
        /// How far the server is
        public void Work(string what, int n, int of) { double p = of > 0 ? (double)n / of : 0; if (what == "cut") { look.Step(2, L.T("컷 나누는 중 {0} / {1}", n, of), p); look.Done = p * .6; } else if (what == "read") { look.Step(3, L.T("영상 읽는 중 {0} / {1}", n, of), p); look.Done = .6 + p * .4; } else if (look.Now < 2) look.Step(2, L.T("준비하는 중")); else look.Step(3, L.T("타임라인에 놓는 중")); }
        static string Bare(string s) { if (s.StartsWith("data:")) return s; int i = s.IndexOf('#'); return i < 0 ? s : s.Substring(0, i); }
        async Task<J> One(Frame f, string r, string home, string tmp, J had, Action<double, long> tell)
        {
            var data = Regex.Match(r.Length > 100 ? r.Substring(0, 100) : r, @"^data:(video|audio|image)/([a-z0-9]+)[^,]*;base64,"); string name = Regex.Replace(r, @"[^\w.-]", "_"), tag = "";
            if (data.Success) { File.WriteAllBytes(tmp, Convert.FromBase64String(r.Substring(data.Length))); var t = data.Groups[2].Value; name = data.Groups[1].Value + "." + (t == "mpeg" ? "mp3" : t == "quicktime" ? "mov" : t); if (!Regex.IsMatch(name, @"\.(" + Ext + ")$")) throw new FormatException(name); }
            else
            {
                if (Regex.IsMatch(r, @"^/|:|\\|(^|/)\.\.(/|$)") || !Regex.IsMatch(r, @"\.(" + Ext + ")$", RegexOptions.IgnoreCase)) throw new FormatException("not a file of the artifact: " + r); var url = string.Join("/", r.Split('/').Select(Uri.EscapeDataString)); var had_ = had["name"].Str() != "" && File.Exists(Path.Combine(home, had["name"].Str())) ? had["tag"].Str() : "";
                await f.Eval(Begin + "(" + J.Of(url) + "," + J.Of(had_) + ")"); long n = 0; using (var w = File.Create(tmp)) for (; ; ) { var a = await Ask(f, Next); if (shut) throw new OperationCanceledException(); var b = Convert.FromBase64String(a["d"].Str()); await w.WriteAsync(b, 0, b.Length); n += b.Length; if (n > Most) throw new IOException("too large: " + r); var s = a["s"].Str(); tag = a["tag"].Str(); if (s == "same") return had; if (s == "bad") throw new IOException(r + ": " + a["m"].Str()); if (s == "done") break; tell(a["all"].Num() > 0 ? Math.Min(1, n / a["all"].Num()) : 0, n); if (b.Length == 0) await Task.Delay(40); }
                if (n == 0) throw new IOException("empty: " + r);
            }
            // A file that changed gets a new name, so the shot sees a new picture and the old one stays as it was
            string Sum(string p) { using (var h = SHA1.Create()) using (var s = File.OpenRead(p)) return string.Concat(h.ComputeHash(s).Select(b => b.ToString("x2"))); } string sum = Sum(tmp), e = Path.GetExtension(name).ToLowerInvariant(), stem = Path.GetFileNameWithoutExtension(name); if (stem.Length > 60) stem = stem.Substring(0, 60); name = stem + e; var to = Path.Combine(home, name); if (File.Exists(to) && Sum(to) != sum) { name = stem + "-" + sum.Substring(0, 8) + e; to = Path.Combine(home, name); }
            if (File.Exists(to)) File.Delete(tmp); else File.Move(tmp, to); return J.Obj("name", name, "tag", tag);
        }
    }
}
