using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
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
    /// Only with SAS_TEST=1: a pipe that lets windows/tools/drive.mjs work the program off-screen. One JSON per line, one answer per line.
    static class Check
    {
        public static string Opened = ""; static Dispatcher D => App.Win.Dispatcher;
        public static void Listen() => new System.Threading.Thread(() =>
        {
            for (; ; ) using (var p = new NamedPipeServerStream("synapse-animatic-studio-test", PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous))
            {
                p.WaitForConnection(); try { var r = new StreamReader(p, new UTF8Encoding(false)); var w = new StreamWriter(p, new UTF8Encoding(false)) { AutoFlush = true }; string line; while ((line = r.ReadLine()) != null) { J a; try { var q = J.Parse(line); a = D.InvokeAsync(() => Do(q)).Task.Unwrap().Result; } catch (Exception e) { a = J.Obj("error", (e.InnerException ?? e).ToString()); } w.WriteLine(a.ToString()); } } catch (IOException) { }
            }
        }) { IsBackground = true }.Start();
        static async Task Idle() => await D.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        static IEnumerable<T> All<T>(DependencyObject o) where T : DependencyObject { if (o is T t) yield return t; for (int i = 0, n = VisualTreeHelper.GetChildrenCount(o); i < n; i++) foreach (var x in All<T>(VisualTreeHelper.GetChild(o, i))) yield return x; }
        static FrameworkElement Root => (FrameworkElement)((Window)Dialog.Current ?? App.Win).Content;
        static string TextOf(DependencyObject o) => string.Join(" ", All<TextBlock>(o).Where(t => t.IsVisible).Select(t => t.Text).Where(s => s != ""));
        static void Shot(FrameworkElement e, string file) { e.UpdateLayout(); int w = (int)Math.Ceiling(e.ActualWidth), h = (int)Math.Ceiling(e.ActualHeight); var v = new DrawingVisual(); using (var g = v.RenderOpen()) { g.DrawRectangle(Ui.B("Pan"), null, new Rect(0, 0, w, h)); g.DrawRectangle(new VisualBrush(e) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, new Rect(0, 0, w, h)); } var b = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); b.Render(v); var p = new PngBitmapEncoder(); p.Frames.Add(BitmapFrame.Create(b)); using (var f = File.Create(file)) p.Save(f); }
        static J Item(object x, Editor e) => x == null ? J.Of("-") : x is string id ? J.Obj("id", id, "label", L.T(e.Cmds[id].Label), "icon", e.Cmds[id].Icon, "key", e.Cmds[id].Key, "can", e.Cmds[id].Can?.Invoke() ?? true, "on", e.Cmds[id].On?.Invoke() ?? false) : J.Obj("label", L.T(((Act)x).Label), "icon", ((Act)x).Icon, "off", ((Act)x).Off, "on", ((Act)x).On, "kids", ((Act)x).Kids == null ? null : (object)((Act)x).Kids.Select(k => Item(k, e)).ToList());
        static void Mods(J q) { var s = q["mods"].Str(); var m = ModifierKeys.None; if (s.Contains("ctrl")) m |= ModifierKeys.Control; if (s.Contains("shift")) m |= ModifierKeys.Shift; if (s.Contains("alt")) m |= ModifierKeys.Alt; Ui.Mods = () => m; }
        static async Task<J> Do(J q)
        {
            var e = App.Win.Editor; Mods(q); var a = J.Obj("ok", true); switch (q["do"].Str())
            {
                case "open": App.Win.OpenAny(q["path"].Str()); break;
                case "home": App.Win.Home(); break;
                case "run": e.Run(q["id"].Str()); break;
                case "key": a = J.Obj("ok", e.PressName(q["key"].Str())); break;
                case "escape": App.Win.Escape(); break;
                case "sel": e.Select(q["ids"].Select(x => x.Str())); break;
                case "seek": e.Jump(q["frame"].Int()); break;
                case "commit": a = J.Obj("ok", await e.Commit("test", q["ops"].ToList()) != null); break;
                case "set": e.Commit("test", e.Insp.PropOps(q["name"].Str(), q["value"].Num())); break;
                case "range": e.SetRange(q["a"].Int(), q["b"].Int()); break;
                case "where": { var p = e.Tl.Where(q["clip"].Str()); a = J.Obj("x", p.X, "y", p.Y, "z", e.Tl.Z); break; }
                case "tl": { Point P(J x) => new Point(x[0].Num(), x[1].Num()); var from = P(q["at"]); var b = q["button"].Str() == "right" ? MouseButton.Right : MouseButton.Left; e.Tl.Down(from, b, q["clicks"].Int(1)); if (b == MouseButton.Right) break; if (q["to"].Is) { var to = P(q["to"]); for (int i = 1; i <= 6; i++) { e.Tl.Move(new Point(from.X + (to.X - from.X) * i / 6, from.Y + (to.Y - from.Y) * i / 6)); await Task.Delay(25); } if (q["shot"].Is) { await Task.Delay(200); Shot(Root, q["shot"].Str()); } } e.Tl.Up(); break; }
                case "prg": e.Prg.Press(q["at"][0].Num(), q["at"][1].Num(), q["to"][0].Num(), q["to"][1].Num(), q["clicks"].Int(1)); break;
                case "handle": { var p = e.Prg.Handle(q["i"].Int()); a = J.Obj("x", p.X, "y", p.Y); break; }
                case "src": e.Src.Open(q["media"].Str()); break;
                case "bin": e.Bin.Pick(q["ids"].Select(x => x.Str())); break;
                case "place": e.Src.Use(q["mode"].Str()); break;
                case "import": a = J.Obj("ids", await e.Import(q["paths"].Select(x => x.Str()))); break;
                case "relink": await e.RelinkTo(q["id"].Str(), q["path"].Str()); break;
                case "animatic": await e.LoadAnimatic(q["path"].Str()); break;
                case "tab": if (q["name"].Str() == "bin" || q["name"].Str() == "src") e.Shell.Left(q["name"].Str()); else e.Shell.Right(q["name"].Str()); break;
                case "drop": e.Board.Move(e.Doc.Clips[q["from"].Str()], e.Doc.Clips[q["to"].Str()]); break;
                case "menu": { object[] m; switch (q["of"].Str()) { case "main": m = e.MainMenu().First(x => x.Name == q["name"].Str()).Items; break; case "clip": m = e.ClipMenu(e.Doc.Clips[q["id"].Str()], e.Fr); break; case "trans": m = e.TransitionMenu(e.Doc.Clips[q["id"].Str()]); break; case "lane": m = e.LaneMenu(q["id"].V as string, q["frame"].Int()); break; case "ruler": m = e.RulerMenu(q["frame"].Int()); break; case "marker": m = e.MarkerMenu(e.Doc.Markers.Values.First()); break; case "track": m = e.TrackMenu(q["id"].Str()); break; case "screen": m = e.ScreenMenu(); break; case "source": m = e.SourceMenu(); break; case "bin": m = e.BinMenu(q["item"].True); break; case "prop": m = e.Insp.PropMenu(q["id"].Str()); break; case "request": m = e.Reqs.CardMenu(e.Doc.Requests.Values.First()); break; case "history": m = e.Hist.RowMenu(e.Hist.Rows[q["row"].Int()]); break; case "card": m = e.Board.CardMenu(e.Doc.Clips[q["id"].Str()]); break; default: m = Menus.Last; break; }
                    if (q["shot"].Is) { var p = Menus.Picture(e, m); var w = new Window { Content = new StackPanel { Children = { p }, HorizontalAlignment = HorizontalAlignment.Left }, SizeToContent = SizeToContent.WidthAndHeight, Left = -20000, Top = 0, ShowActivated = false, ShowInTaskbar = false, WindowStyle = WindowStyle.None, Background = Ui.B("Pan") }; TextOptions.SetTextFormattingMode(w, TextFormattingMode.Display); w.Show(); await Idle(); Shot(p, q["shot"].Str()); w.Close(); }
                    if (q["pick"].Is) { object[] at = m; object hit = null; foreach (var n in q["pick"].Str().Split('>')) { hit = at.First(x => x is Act c && L.T(c.Label) == n || x is string s && (s == n || L.T(e.Cmds[s].Label) == n)); at = (hit as Act)?.Kids; } if (hit is string id) e.Run(id); else ((Act)hit).Do(); } a = J.Obj("items", m.Select(x => Item(x, e)).ToList()); break; }
                case "click": { var n = q["name"].Str(); var b = All<ButtonBase>(Root).Where(x => x.IsVisible && x.IsEnabled && (x.ToolTip as string == n || x.Content as string == n || TextOf(x) == n || (x.ToolTip as string)?.StartsWith(n + "   ") == true)).ElementAtOrDefault(q["n"].Int()); if (b == null) return J.Obj("error", "no button " + n); if (b is RadioButton r) r.IsChecked = true; else if (b is ToggleButton t) t.IsChecked = t.IsChecked != true; b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, b)); break; }
                case "type": { var t = All<TextBox>(Root).Where(x => x.IsVisible && (q["name"].Is ? x.Tag as string == q["name"].Str() : true)).ElementAtOrDefault(q["n"].Int()); if (t == null) return J.Obj("error", "no text box"); t.Text = q["text"].Str(); if (q["leave"].True) t.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, t, App.Win) { RoutedEvent = Keyboard.LostKeyboardFocusEvent }); break; }
                case "choose": { var c = All<ComboBox>(Root).Where(x => x.IsVisible).ElementAt(q["n"].Int()); c.SelectedItem = c.Items.OfType<ComboBoxItem>().First(x => (string)x.Tag == q["value"].Str()); break; }
                case "intro": { var i = new Intro { Width = 1200, Height = 700 }; i.At(q["t"].Num()); var w = new Window { Content = i, Width = 1220, Height = 740, Left = -20000, Top = 0, ShowActivated = false, ShowInTaskbar = false }; w.Show(); await Idle(); Shot(i, q["shot"].Str()); w.Close(); break; }
                case "size": App.Win.Width = q["w"].Num(); App.Win.Height = q["h"].Num(); break;
                case "shot": await Idle(); Shot(Root, q["file"].Str()); break;
                case "page": { var g = App.Win.Page; if (g != null && q["file"].Is) await g.Snap(q["file"].Str()); a = J.Obj("page", g != null, "shown", g?.Shown ?? false, "url", g?.Url, "r", g != null && q["js"].Is && g.At.Host != "claude.ai" ? await g.Ask(q["js"].Str()) : null); break; }
                case "wait": await Task.Delay(q["ms"].Int(200)); break;
                case "commands": a = J.Obj("commands", e.Cmds.Values.Select(c => J.Obj("id", c.Id, "label", c.Label, "icon", c.Icon, "hasIcon", c.Icon != null && Icons.Names.Contains(c.Icon), "key", c.Key)).ToList()); break;
                case "clip": a = e.Doc.Clips[q["id"].Str()].D; break;
                case "state": a = J.Obj("editor", e != null, "toast", App.Win.LastToast, "dialog", Dialog.Current?.Title, "dialogText", Dialog.Current == null ? null : TextOf(Root), "opened", Opened, "text", q["text"].True ? TextOf(Root) : null, "card", App.Win.Card); if (e != null) a = a.With("name", e.Doc.Name).With("rev", e.Doc.Rev).With("frame", e.Fr).With("playing", e.Player.Playing).With("sel", e.Sel.ToList()).With("range", e.Range is (int x, int y) ? J.List(x, y) : null).With("hint", e.Shell.Hint.Text).With("who", e.Shell.Who.Text).With("save", e.Shell.Save.Text).With("tool", e.Tl.Tool).With("length", e.Doc.Length).With("shown", e.Prg.ShownFrame).With("drawn", e.Prg.Drawn).With("src", e.Src.Id).With("a", e.Src.A).With("b", e.Src.B).With("undo", e.UndoInfo["label"]).With("clips", new J(e.Doc.Clips.Values.OrderBy(c => c.Start).ToDictionary(c => c.Id, c => J.List(c.Track, c.Start, c.Dur, c.Media, c.In)))).With("tracks", e.Doc.Tracks.Values.OrderBy(t => t.Order).Select(t => J.List(t.Id, t.Kind)).ToList()).With("media", e.Doc.Media.Keys.ToList()).With("dropped", e.Player.Dropped); break;
                case "quit": _ = D.BeginInvoke(new Action(App.Win.Close)); break;
                default: return J.Obj("error", "what is " + q["do"].Str());
            }
            await Idle(); return a;
        }
    }
}
