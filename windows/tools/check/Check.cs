using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace SynapseAnimaticStudio
{
    static class L { public static string T(string s) => s; }
    static class App { public static void Log(Exception e) => Console.Error.WriteLine(e); }
    static class Check
    {
        static Project p; static Library lib;
        static void Open(string dir) { var r = Server.Post("open", J.Obj("dir", dir)).Result; p = new Project(Server.Get("p/" + r["key"].Str() + "/doc").Result["doc"]); lib = new Library(r["key"].Str()); }
        [STAThread]
        static int Main(string[] a)
        {
            Console.OutputEncoding = Encoding.UTF8; Player.Silent = true;
            if (a[0] == "model") { Model(a[1]); return 0; }
            Native.CoInit(); var plugin = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "plugin")); Environment.SetEnvironmentVariable("SAS_PLUGIN", plugin); int kind = Native.sas_init(Environment.GetEnvironmentVariable("SAS_SOFTWARE") == "1" ? 1 : 0, Path.Combine(plugin, "studio", "ui", "WantedSansVariable.otf")); var card = new StringBuilder(200); Native.sas_card(card, 200); Console.WriteLine($"device {kind} {card} {Native.Error()}"); if (kind == 0) return 1;
            AppDomain.CurrentDomain.UnhandledException += (s, e) => { var x = (Exception)e.ExceptionObject; for (; x != null; x = x.InnerException) Console.WriteLine(x.GetType() + ": " + x.Message + "\n" + x.StackTrace); }; Server.Start().Wait(); Open(Path.GetFullPath(a[1])); var w = Stopwatch.StartNew(); int F(int i, int d) => a.Length > i ? int.Parse(a[i]) : d;
            try
            {
                switch (a[0])
                {
                    case "sheet": File.WriteAllBytes(a[2], Render.Sheet(p, lib, a[3].Split(',').Select(int.Parse).ToArray(), F(4, p.W), true)); break;
                    case "film": Render.Film(p, lib, new Render.Options { From = F(3, 0), To = F(4, 0), Height = F(5, 0), Codec = F(6, 0), SoundOnly = a[2].EndsWith(".wav") }, Path.GetFullPath(a[2]), x => { }, CancellationToken.None); break;
                    case "open": foreach (var m in p.Media.Values.Where(x => x.Kind != "image").Take(F(2, 6))) { var t = Stopwatch.StartNew(); double T() { var x = t.Elapsed.TotalMilliseconds; t.Restart(); return x; } if (m.Kind == "video") { var v = lib.Video(m); double o = T(); if (v == IntPtr.Zero) { Console.WriteLine(Native.Error()); break; } var b = Native.vid_at(v, m.Duration * .6); double s = T(); Native.tex_release(b); Native.tex_release(Native.vid_at(v, m.Duration * .6 + 1 / 24.0)); double nx = T(); Native.vid_close(v); Console.WriteLine($"video {m.W}x{m.H} open {o:0} seek {s:0} next {nx:0.0} close {T():0}"); } else { var v = lib.Audio(m, out int r); double o = T(); var L = new float[r]; Native.aud_read(v, (long)(r * m.Duration * .6), r, L, L); Console.WriteLine($"sound {r} open {o:0} seek+1s {T():0}"); Native.aud_close(v); } } break;
                    case "play": { int n = 0; var pl = new Player(lib) { Show = (px, W, H, f) => n++, Trouble = Console.WriteLine }; pl.Size(1280, 720); pl.Set(p); Thread.Sleep(500); pl.Seek(F(2, 0)); Thread.Sleep(800); n = 0; int f0 = pl.Frame; w.Restart(); pl.Play(F(4, 1)); Thread.Sleep(F(3, 5) * 1000); int f1 = pl.Frame; double s = w.Elapsed.TotalSeconds; pl.Stop(); Console.WriteLine($"frames {f0}..{f1} in {s:0.00}s = {(f1 - f0) / s:0.00} fps of {p.Fps}, drawn {n}, dropped {pl.Dropped}"); pl.Close(); break; }
                    case "scrub": { int n = 0; var pl = new Player(lib) { Show = (px, W, H, f) => n++, Trouble = Console.WriteLine }; pl.Size(1280, 720); pl.Set(p); Thread.Sleep(500); n = 0; var r = new Random(1); int c = 0; for (; w.Elapsed.TotalSeconds < 6; c++) { pl.Seek(r.Next(p.Length)); int k = n; var t = Stopwatch.StartNew(); while (n == k && t.ElapsedMilliseconds < 3000) Thread.Sleep(1); } Console.WriteLine($"random seeks {c} = {6000.0 / c:0} ms each"); pl.Close(); break; }
                }
                Console.WriteLine($"{a[0]} {w.Elapsed.TotalSeconds:0.00}s"); return 0;
            }
            catch (Exception e) { Console.WriteLine(e); return 1; }
            finally { lib.Close(); Server.Stop(); }
        }
        // reads { doc, frames, times } and prints what the reading side of the model says, for parity.mjs
        static void Model(string file)
        {
            var q = J.Parse(File.ReadAllText(file)); var d = new Project(q["doc"]); var o = new List<object>();
            foreach (var f in q["frames"]) o.Add(J.Arr(d.Layers(f.Int()).Select(l => (object)J.List(l.C.Id, l.K, l.Trans, l.U, l.From?.Id, l.FromK, M.SourceFrame(l.C, l.K), J.Arr(M.Props.Keys.Select(k => (object)M.Prop(l.C, k, l.K)))))));
            var t = q["times"].Select(x => (object)M.ParseTimecode(x.Str(), d.Fps)).ToList();
            Console.Write(J.Obj("layers", J.Arr(o), "length", d.Length, "audible", J.Arr(d.Audible().Select(c => (object)c.Id)), "times", J.Arr(t), "codes", J.Arr(q["frames"].Select(f => (object)M.Timecode(f.Num(), d.Fps))), "back", q["doc"]));
        }
    }
}
