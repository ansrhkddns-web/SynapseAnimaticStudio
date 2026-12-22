using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace SynapseAnimaticStudio
{
    /// One open project: what is shown, what is selected, and the way to the server that makes every change.
    public partial class Editor
    {
        public readonly string Key; public string Dir = ""; public Project Doc, View; public J UndoInfo = J.Null, RedoInfo = J.Null; public Library Lib; public Player Player; public readonly HashSet<string> Sel = new HashSet<string>(); public (int A, int B)? Range; public string Focus = "prg"; public bool Looping;
        public Timeline Tl; public ProgramView Prg; public SourceView Src; public Bin Bin; public Inspector Insp; public Requests Reqs; public Board Board; public History Hist; public EditorView Shell;
        readonly string client = Guid.NewGuid().ToString("N").Substring(0, 10); readonly SemaphoreSlim gate = new SemaphoreSlim(1); readonly CancellationTokenSource stop = new CancellationTokenSource(); readonly Dispatcher disp = Dispatcher.CurrentDispatcher; bool closed;
        public string P(string n) => "p/" + Key + "/" + n; public double Fps => View.Fps; public int Fr => Player.Frame; public bool Playing => Player.Playing != 0;
        public static J Op(string op, params object[] kv) { var d = J.Obj(kv); return d.With("op", op); }

        public Editor(string key)
        {
            Key = key; Lib = new Library(key); Player = new Player(Lib) { PastEnd = true, Volume = Prefs.Get("mute").True ? 0 : 1 }; View = Doc = new Project(J.Obj("name", "", "settings", J.Obj())); Commands();
            int moving = 0, loading = 0; Player.Moved = f => { if (disp.CheckAccess()) Frame(); else if (Interlocked.Exchange(ref moving, 1) == 0) disp.BeginInvoke(DispatcherPriority.Render, new Action(() => { moving = 0; Frame(); })); };
            Player.State = () => disp.BeginInvoke(new Action(StateChanged)); Player.Trouble = n => disp.BeginInvoke(new Action(() => App.Win.Toast(L.T("읽지 못한 파일: {0}", n), "bad")));
            Lib.Loaded += () => { if (Interlocked.Exchange(ref loading, 1) == 0) disp.BeginInvoke(DispatcherPriority.Background, new Action(() => { loading = 0; if (closed) return; Tl.Redraw(); Bin.Pictures(); Src.Redraw(); Board.Pictures(); Insp.Pictures(); })); };
        }
        public async Task Open()
        {
            await Load(true); Tl.Fit(); Frame(); Pulse(); _ = Server.Events(Key, (n, d) => disp.BeginInvoke(new Action(() => On(n, d))), on => disp.BeginInvoke(new Action(() => { if (closed) return; if (!on) Status("연결 끊김"); else _ = Queue(async () => { await Load(); Status("저장됨"); }); })), stop.Token);
            await Task.Delay(4000); if (!closed) await Cover();
        }
        /// While pictures and sounds are still being read, show it: the empty places shimmer and the foot line counts
        void Pulse()
        {
            int most = 0; var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(70) }; t.Tick += (s, e) => { if (closed) { t.Stop(); return; } int n = Lib.Left; if (n == 0) { if (most > 0) { most = 0; Shell.Busy.Text = ""; Tl.Beat(); Bin.Pictures(); } return; } most = Math.Max(most, n); Shell.Busy.Text = L.T("그림 읽는 중 {0} / {1}", most - n, most); if (Playing) return; Tl.Beat(); Bin.Pictures(); }; t.Start();
        }
        public async Task Close() { if (closed) return; await Cover(); closed = true; stop.Cancel(); exporting?.Cancel(); await Task.Run(() => Player.Close()); Lib.Close(); }

        /* ---------- document ---------- */
        void Status(string s) => Shell.Save.Text = L.T(s);
        async Task<T> Queue<T>(Func<Task<T>> f) { await gate.WaitAsync(); try { return await f(); } finally { gate.Release(); } }
        async Task Queue(Func<Task> f) { await gate.WaitAsync(); try { await f(); } catch (ServerError e) { Bad(e); } finally { gate.Release(); } }
        public static void Bad(Exception e) => App.Win.Toast(L.Err(e.Message), "bad");
        int gen; J wanted; bool flying;
        public async Task Load(bool first = false, bool outside = false)
        {
            var r = await Server.Get(P("doc")); if (closed) return; var old = Doc; Doc = new Project(r["doc"]); Dir = r["dir"].Str(); UndoInfo = r["undo"]; RedoInfo = r["redo"]; Sel.RemoveWhere(i => !Doc.Clips.ContainsKey(i)); if (wanted == null && !flying) Show(Doc); Refresh(); Status("저장됨"); if (first || !outside) return;
            var ids = Doc.Clips.Where(c => !old.Clips.TryGetValue(c.Key, out var o) || o.D.ToString() != c.Value.D.ToString()).Select(c => c.Key).ToList(); Tl.Flash(ids); bool work = ids.Count > 0 || old.Clips.Keys.Any(k => !Doc.Clips.ContainsKey(k)) || old.Settings.ToString() != Doc.Settings.ToString(), said = Doc.Requests.Values.Any(q => old.Requests.TryGetValue(q.Id, out var o) && q.Thread.Count > o.Thread.Count && q.Thread[q.Thread.Count - 1].By == "claude");
            if (UndoInfo["by"].Str() == "claude" && work) App.Win.Toast(L.T("클로드가 바꿨습니다: {0}", UndoInfo["label"].Str()), "ai", L.T("되돌리기"), () => Run("undo")); else if (said) App.Win.Toast(L.T("클로드가 요청에 답했습니다"), "ai", L.T("보기"), () => Shell.Right("req"));
        }
        void Show(Project p) { View = p; Player.Set(p); Tl.Redraw(); Insp.Refresh(); Prg.Redraw(); }
        /// Show a change without saving it, while something is dragged. null goes back to what is saved.
        public async void Preview(IEnumerable<J> ops)
        {
            if (ops == null) { gen++; wanted = null; Show(Doc); return; } wanted = J.Arr(ops); if (flying) return; flying = true;
            try { while (wanted != null) { int g = gen; var o = wanted; wanted = null; try { var r = await Server.Post(P("preview"), J.Obj("ops", o)); if (g == gen && !closed) Show(Doc.Patched(r["diff"])); } catch (ServerError) { } } } finally { flying = false; }
        }
        public Task<J> Commit(string label, params J[] ops) => Commit(label, (IEnumerable<J>)ops);
        /// Save a change. Gives the results of the operations, or null when it was refused.
        public async Task<J> Commit(string label, IEnumerable<J> ops)
        {
            var list = ops.ToList(); gen++; wanted = null; if (list.Count == 0) { Show(Doc); return null; }
            return await Queue<J>(async () => { try { Status("저장 중"); var r = await Server.Post(P("edit"), J.Obj("ops", J.Arr(list), "label", label, "client", client)); await Load(); return r["results"]; } catch (ServerError e) { Bad(e); if (closed) return null; Show(Doc); try { await Load(); } catch (ServerError) { Status("연결 끊김"); } return null; } });
        }
        public Task Step(string which, int count = 1) => Queue(async () => { var r = await Server.Post(P("step"), J.Obj("which", which, "count", count)); await Load(); App.Win.Toast(L.T(which == "undo" ? "되돌렸습니다: {0}" : "다시 했습니다: {0}", r["label"].Str())); });
        void On(string name, J d) { if (closed) return; if (name == "job") { Job(d); return; } if (name != "change" || d["from"].Str() == client || d["rev"].Int() <= Doc.Rev) return; _ = Queue(async () => { if (d["rev"].Int() > Doc.Rev) await Load(false, true); }); }

        public void Refresh() { App.Win.Title = Doc.Name + " - " + App.Title; Shell.Title.Text = Doc.Name; Shell.Stat.Text = $"{Doc.W}×{Doc.H}   {Doc.Fps:0.###} fps"; Player.Loop = Looping ? Range ?? (0, Math.Max(1, Doc.Length)) : ((int, int)?)null; Tl.Redraw(); Insp.Update(); Reqs.Update(); Bin.Update(); Prg.Layout(); Prg.Redraw(); if (Board.IsVisible) Board.Update(); if (Hist.IsVisible) Hist.Update(); Shell.Bars(); Frame(); }
        public void Select(IEnumerable<string> ids, bool add = false, bool quick = false) { var L = ids.ToList(); if (!add) Sel.Clear(); foreach (var i in L) Sel.Add(i); Tl.Redraw(); if (!quick) { Compare(null); Insp.Update(); if (Board.IsVisible) Board.Update(); } Reqs.Update(); Prg.Redraw(); Report(); Shell.Bars(); }

        /* ---------- playing ---------- */
        void Frame() { if (closed) return; Prg.Frame(Fr); Tl.Follow(Fr); if (Playing) return; Insp.Refresh(); Reqs.Update(); Prg.Redraw(); Report(); }
        void StateChanged() { if (closed) return; Prg.State(); Tl.Vu.Run(Playing); if (!Playing) { if (Player.Dropped > 5) Shell.Hint.Text = L.T("재생을 놓친 프레임 {0}", Player.Dropped); Frame(); } }
        public void Jump(int f) { Player.Seek(f); Tl.Reveal(Fr); }
        public void SetRange(int? a, int b = 0) { if (a == null) Range = null; else { int s = Math.Max(0, a.Value); b = Math.Min(Math.Max(View.Length, 1), b); Range = b > s ? (s, b) : ((int, int)?)null; } Player.Loop = Looping ? Range ?? (0, Math.Max(1, View.Length)) : ((int, int)?)null; Tl.Redraw(); Report(); Shell.Bars(); }
        public void Compare((string Clip, string Media)? c) { if (c == null && Player.Compare == null) return; if (c is (string id, _) && View.Clips.TryGetValue(id, out var k) && (Fr < k.Start || Fr >= k.End)) Jump(k.Start); Player.Compare = c; Insp.Update(true); Player.Redraw(); Prg.Redraw(); }
        DispatcherTimer report;
        void Report() { if (report == null) { report = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) }; report.Tick += async (s, e) => { report.Stop(); if (closed) return; try { await Server.Post(P("view"), J.Obj("frame", Fr, "selection", Sel.ToList(), "range", Range is (int a, int b) ? J.List(a, b) : null)); } catch (ServerError) { } }; } report.Stop(); report.Start(); }
        async Task Cover() { try { var p = Doc; if (p.Length == 0) return; int f = Math.Min(Fr, p.Length - 1); var b = await App.Work(() => Render.Sheet(p, Lib, new[] { f }, 640)); await Server.Upload(P("cover"), b); } catch (Exception e) when (e is ServerError || e is EngineError) { } }

        /* ---------- small readings ---------- */
        public string NameOf(string id) => View.Clips.TryGetValue(id, out var c) ? NameOf(c) : "×";
        public string NameOf(Clip c) => c.Label != "" ? c.Label : c.Text != null ? c.Text.Text.Replace("\n", " ") : View.MediaOf(c) is Media m ? Path.GetFileNameWithoutExtension(m.Name) : L.T("빈 샷");
        public Track TrackOf(Clip c) => View.Tracks[c.Track];
        public Track Main() { var V = Doc.Pictures.Where(t => t.Kind == "video").ToList(); return V.FirstOrDefault(t => Doc.On(t.Id).Count > 0) ?? V.FirstOrDefault(); }
        public Clip Top(int f) => View.Layers(f).LastOrDefault(l => TrackOf(l.C).Kind == "video")?.C;
        public List<Clip> Selected => Sel.Where(Doc.Clips.ContainsKey).Select(i => Doc.Clips[i]).ToList();
        public string FileOf(Media m) => Path.GetFullPath(Path.Combine(Dir, m.Path));

        /* ---------- media ---------- */
        public async Task<List<string>> Import(IEnumerable<string> paths)
        {
            App.Win.Toast(L.T("찾는 중"), ms: 600000); try { J r = null; await Queue(async () => { r = await Server.Post(P("import"), J.Obj("paths", paths.ToList())); await Load(); }); if (r == null) return new List<string>(); var ids = r["ids"].Concat(r["known"]).Select(x => x.Str()).ToList(); Bin.Pick(ids);
                if (r["skipped"].Count > 0) App.Win.Toast(L.T("가져오지 못한 파일: {0}", string.Join(", ", r["skipped"].Take(5).Select(x => Path.GetFileName(x[0].Str()) + " (" + L.Err(x[1].Str()) + ")"))), "bad"); else App.Win.Toast(L.T("{0}개 가져왔습니다", ids.Count)); return ids; }
            catch (ServerError e) { Bad(e); return new List<string>(); }
        }
        public async Task<J> Place(IEnumerable<string> media, int at, string mode, string track = null, J extra = null)
        {
            var p = Doc; var ops = new List<J>(); int f = Math.Max(0, at); if (mode == "insert") media = media.Reverse();
            foreach (var id in media)
            {
                if (!p.Media.TryGetValue(id, out var m)) continue; var kind = m.Kind == "audio" ? "audio" : "video"; var tr = track != null && p.Tracks.TryGetValue(track, out var t) && t.Kind == kind ? track : (kind == "audio" ? p.Sounds : p.Pictures.Where(x => x.Kind == "video")).FirstOrDefault(x => !x.Locked)?.Id; if (tr == null) { App.Win.Toast(L.T("이 트랙에는 넣을 수 없는 종류입니다"), "bad"); return null; }
                int n = Math.Max(1, extra?["dur"].Maybe is double d ? (int)d : m.Kind == "image" ? (int)Math.Round(p.Fps * 3) : (int)Math.Floor(p.Frames(id) + 1e-6)); var o = Op("addClip", "track", tr, "media", id, "start", f, "dur", n, "mode", mode); if (m.W > 0 && m.H > 0 && Math.Abs((double)m.W / m.H / ((double)p.W / p.H) - 1) < 0.03) o = o.With("fit", "cover"); if (extra != null) foreach (var kv in extra.Map) o = o.With(kv.Key, kv.Value); ops.Add(o); if (mode != "insert") f += n;
            }
            var r = await Commit(L.T(mode == "insert" ? "덧붙여 넣기" : "덮어 넣기"), ops); if (r != null) Select(r.Where(x => x.V is string).Select(x => x.Str())); return r;
        }

        /* ---------- export, and what Claude asks for ---------- */
        CancellationTokenSource exporting; string exportFile; public bool Exporting => exporting != null; public void CancelExport() => exporting?.Cancel(); public event Action<double> Progress;
        public async Task<(string File, Task Done)> Export(string name, Render.Options o)
        {
            if (exporting != null) throw new EngineError(L.T("이미 내보내는 중입니다")); var p = Doc; if (p.Length == 0) throw new EngineError("There is nothing to export"); Player.Stop(); var ext = o.SoundOnly ? ".wav" : ".mp4"; if (name.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - 4);
            exporting = new CancellationTokenSource(); J r; try { r = await Server.Post(P("export-start"), J.Obj("name", name + ext, "native", true)); } catch { exporting = null; throw; }
            exportFile = r["file"].Str(); return (exportFile, Export(p, o, r["id"].Str(), r["tmp"].Str(), exportFile));
        }
        async Task Export(Project p, Render.Options o, string id, string tmp, string file)
        {
            var stop = exporting.Token; Shell.Who.Text = L.T("내보내는 중 {0}%", 0); var last = System.Diagnostics.Stopwatch.StartNew(); int shown = -1;
            void Tick(double v) { int n = (int)(v * 100); if (n != shown) { shown = n; disp.BeginInvoke(new Action(() => { Progress?.Invoke(v); if (exporting != null) { Shell.Who.Text = L.T("내보내는 중 {0}%", n); App.Win.TaskbarItemInfo.ProgressState = System.Windows.Shell.TaskbarItemProgressState.Normal; App.Win.TaskbarItemInfo.ProgressValue = v; } })); } if (last.ElapsedMilliseconds > 1000) { last.Restart(); _ = Server.Post(P("export-progress"), J.Obj("id", id, "progress", v)).ContinueWith(t => t.Exception); } }
            string bad = null; try { await App.Work(() => { Thread.CurrentThread.Priority = ThreadPriority.BelowNormal; Render.Film(p, Lib, o, tmp, Tick, stop); return 0; }); } catch (OperationCanceledException) { bad = "cancelled"; } catch (Exception e) { bad = e.Message; if (!(e is EngineError || e is ServerError)) App.Log(e); }
            exporting = null; Progress?.Invoke(1); Shell.Who.Text = ""; App.Win.TaskbarItemInfo.ProgressState = System.Windows.Shell.TaskbarItemProgressState.None; try { await Server.Post(P("export-end"), J.Obj("id", id, "error", bad)); } catch (ServerError e) { bad = bad ?? e.Message; }
            if (bad == null) App.Win.Toast(L.T("내보내기를 마쳤습니다"), "", L.T("폴더 열기"), () => Reveal(file), 15000); else { App.Win.Toast(bad == "cancelled" ? L.T("내보내기를 취소했습니다") : L.T("내보내지 못했습니다: {0}", L.Err(bad)), "bad"); throw new EngineError(bad); }
        }
        public void Reveal(string file = null) { if (App.Test) return; try { System.Diagnostics.Process.Start("explorer.exe", file == null ? "\"" + Dir + "\"" : "/select,\"" + file + "\""); } catch (System.ComponentModel.Win32Exception e) { Bad(e); } }
        async void Job(J j)
        {
            async Task End(string k, object v) { try { await Server.Post(P("done"), J.Obj("id", j["id"], k, v)); } catch (ServerError) { } }
            try
            {
                if (j["type"].Str() == "look") { await Queue(() => Load()); var p = Doc; var f = j["frames"].Select(x => x.Int()).ToArray(); var b = await App.Work(() => Render.Sheet(p, Lib, f, f.Length > 1 ? 640 : 1280)); await End("result", J.Obj("jpeg", Convert.ToBase64String(b))); }
                else if (j["type"].Str() == "export") { await Queue(() => Load()); var q = j["quality"].Str("high"); var (file, done) = await Export(j["name"].Str(Doc.Name), new Render.Options { From = j["from"].Int(), To = j["to"].Int(), Height = j["height"].Int(), Quality = Render.Quality.TryGetValue(q, out var v) ? v : .14 }); _ = done.ContinueWith(t => t.Exception); await End("result", J.Obj("file", file)); }
            }
            catch (Exception e) { if (!(e is EngineError || e is ServerError)) App.Log(e); await End("error", e.Message); }
        }
    }
}
