using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SynapseAnimaticStudio
{
    /// The media of the project as cards
    public class Bin : DockPanel
    {
        const string FMT = "SynapseAnimaticStudio.Media"; readonly Editor E; readonly Cards cards; readonly TextBox find = new TextBox { Tag = L.T("이름 찾기") }; readonly ComboBox kind; readonly TextBlock count = Ui.Text("", "Mute", 11); List<Media> list = new List<Media>(); public readonly HashSet<string> Picked = new HashSet<string>(); string last, sig = "", files = ""; HashSet<string> used = new HashSet<string>(), missing = new HashSet<string>();
        public List<string> Picks => list.Where(m => Picked.Contains(m.Id)).Select(m => m.Id).ToList();
        public Bin(Editor e)
        {
            E = e; Background = Ui.B("Pan"); kind = Ui.Combo(new[] { ("", L.T("모두")), ("video", L.T("영상")), ("audio", L.T("소리")), ("image", L.T("그림")), ("unused", L.T("안 쓴 것")), ("missing", L.T("못 찾은 것")) }, "", v => Update(true)); find.TextChanged += (s, a) => Update(true); cards = new Cards(this);
            var top = Ui.Grid("auto", "* 96 auto"); top.Margin = new Thickness(6, 6, 6, 6); kind.Margin = new Thickness(5, 0, 5, 0); top.Add(find.At(0, 0), kind.At(0, 1), Ui.IconButton("import", L.T("미디어 가져오기") + "   Ctrl+I", () => E.Run("import")).At(0, 2)); count.Margin = new Thickness(8, 2, 8, 4); var s_ = Ui.Scroll(cards); this.Add(top.Dock(Dock.Top), count.Dock(Dock.Bottom), s_); s_.ScrollChanged += (s, a) => cards.InvalidateVisual(); s_.SizeChanged += (s, a) => { cards.MinHeight = s_.ActualHeight; cards.InvalidateMeasure(); }; AllowDrop = true;
        }
        /// Files dropped from Explorer give an empty list here; media dragged inside the program gives their ids.
        public static List<string> Dragged(IDataObject d) => d.GetDataPresent(FMT) ? ((string)d.GetData(FMT)).Split('\n').ToList() : new List<string>();
        public static void Start(UIElement from, IEnumerable<string> ids) { var d = new DataObject(); d.SetData(FMT, string.Join("\n", ids)); DragDrop.DoDragDrop(from, d, DragDropEffects.Copy); }
        public void Update(bool force = false)
        {
            var v = E.View; used = new HashSet<string>(v.Clips.Values.SelectMany(c => c.Takes.Concat(new[] { c.Media })).Where(x => x != null)); var q = find.Text.Trim().ToLowerInvariant(); var k = kind.Value(); list = v.Media.Values.Where(m => (q == "" || m.Name.ToLowerInvariant().Contains(q)) && (k == "" || (k == "unused" ? !used.Contains(m.Id) : k == "missing" ? missing.Contains(m.Id) : m.Kind == k))).OrderBy(m => m.Added, StringComparer.Ordinal).ThenBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            var s = string.Join("|", list.Select(m => m.Id + m.Ver + used.Contains(m.Id))); if (s == sig && !force) return; sig = s; Picked.RemoveWhere(i => !v.Media.ContainsKey(i)); count.Text = list.Count == v.Media.Count ? L.T("{0}개", list.Count) : $"{list.Count} / {v.Media.Count}"; cards.InvalidateMeasure(); cards.InvalidateVisual(); Look();
        }
        async void Look() { var all = E.Doc.Media.Values.Select(m => (m.Id, E.FileOf(m))).ToList(); var s = string.Join("|", all); if (s == files) return; files = s; var gone = await Task.Run(() => new HashSet<string>(all.Where(x => !File.Exists(x.Item2)).Select(x => x.Id))); if (gone.SetEquals(missing)) return; missing = gone; Update(true); if (gone.Count > 0) App.Win.Toast(L.T("찾지 못한 파일 {0}개", gone.Count), "bad", L.T("보기"), () => { E.Shell.Left("bin"); kind.Show("missing"); Update(true); }); }
        public void Pictures() => cards.InvalidateVisual(); public void Pick(IEnumerable<string> ids) { Picked.Clear(); Picked.UnionWith(ids); E.Shell.Left("bin"); cards.InvalidateVisual(); } public void PickUnused() => Pick(E.View.Media.Keys.Where(i => !used.Contains(i)));
        void Click(Media m) { if (Ui.Shift && last != null) { int a = list.FindIndex(x => x.Id == last), b = list.IndexOf(m); if (a >= 0) for (int i = Math.Min(a, b); i <= Math.Max(a, b); i++) Picked.Add(list[i].Id); } else if (Ui.Ctrl) { if (!Picked.Remove(m.Id)) Picked.Add(m.Id); } else { Picked.Clear(); Picked.Add(m.Id); } last = m.Id; cards.InvalidateVisual(); }
        class Cards : FrameworkElement
        {
            readonly Bin b; double size = Prefs.Get("bin").Num(132); int cols = 1; double w = 100, h = 90; public Cards(Bin x) { b = x; ToolTipService.SetInitialShowDelay(this, 700); AllowDrop = true; }
            protected override Size MeasureOverride(Size a) { double W = double.IsInfinity(a.Width) ? 300 : a.Width; cols = Math.Max(1, (int)((W - 6) / size)); w = Math.Floor((W - 6) / cols); h = Math.Round((w - 6) * 9 / 16) + 40; return new Size(W, Math.Max(MinHeight, (b.list.Count + cols - 1) / cols * h + 12)); }
            Media At(Point p) { int c = (int)((p.X - 6) / w), r = (int)((p.Y - 4) / h), i = r * cols + c; return p.X < 6 || c >= cols || i < 0 || i >= b.list.Count ? null : b.list[i]; }
            protected override void OnRender(DrawingContext g)
            {
                g.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight)); if (b.list.Count == 0) { var t = Timeline.Txt(this, L.T(b.E.View.Media.Count > 0 ? "없음" : "여기에 영상, 소리, 그림을 끌어다 놓으세요"), Ui.B("Mute"), 12); t.MaxTextWidth = Math.Max(20, ActualWidth - 40); t.TextAlignment = TextAlignment.Center; g.DrawText(t, new Point(20, 60)); return; }
                var sv = VisualTreeHelper.GetParent(this) as UIElement; double y0 = 0, y1 = ActualHeight; if (sv != null) { var o = TransformToAncestor(sv).Transform(new Point()); y0 = -o.Y; y1 = y0 + sv.RenderSize.Height; }
                for (int i = 0; i < b.list.Count; i++)
                {
                    double x = 6 + i % cols * w, y = 4 + i / cols * h; if (y + h < y0 || y > y1) continue; var m = b.list[i]; bool on = b.Picked.Contains(m.Id), lost = b.missing.Contains(m.Id); double iw = w - 6, ih = h - 40; g.DrawRoundedRectangle(Ui.Hex(on ? "#3A2A1A" : "#222222"), on ? new Pen(Ui.B("Acc"), 1.5) : null, new Rect(x, y, iw, h - 6), 3, 3); var pic = new Rect(x + 2, y + 2, iw - 4, ih - 2); g.DrawRectangle(Ui.Hex("#101010"), null, pic); g.PushClip(new RectangleGeometry(pic));
                    if (m.Kind == "audio") { if (b.E.Lib.Wave(m) is byte[] d) { int n = (int)pic.Width; for (int k = 0; k < n; k += 2) { double v = d[Math.Min(d.Length - 1, (int)((double)k / n * d.Length))] / 255.0 * (ih - 14); g.DrawRectangle(Ui.Hex("#58B795"), null, new Rect(pic.X + k, y + (ih - Math.Max(1, v)) / 2, 1.4, Math.Max(1, v))); } } } else { var c = b.E.Lib.Cell(m, Math.Min(m.Duration * .1, 2)); if (c != null) g.DrawImage(c, pic); } if (b.E.Lib.Coming(m, m.Kind == "audio" ? 'w' : 't')) g.DrawRectangle(Ui.Shine(ActualWidth), null, pic);
                    if (lost) { g.DrawRectangle(Ui.Hex("#B0301410"), null, pic); g.DrawText(Timeline.Txt(this, L.T("파일 없음"), Brushes.White, 12, 0, true), new Point(x + 9, y + 7)); } g.Pop();
                    g.DrawText(Timeline.Txt(this, m.Name, Ui.B(lost ? "Req" : "Ink"), 12, Math.Max(10, iw - 10)), new Point(x + 5, y + ih + 1)); g.DrawText(Timeline.Txt(this, m.Kind == "image" ? $"{m.W}×{m.H}" : M.Short(m.Duration * b.E.Fps, b.E.Fps) + (m.W > 0 ? $"  {m.H}p" : ""), Ui.B("Mute"), 11, Math.Max(10, iw - 40)), new Point(x + 5, y + ih + 16)); double ix = x + iw - 18; if (b.used.Contains(m.Id)) { Icons.Draw(g, "check", ix, y + ih + 16, 13, Ui.B("Mute")); ix -= 15; } if (m.Kind == "video" && m.HasAudio) Icons.Draw(g, "vol", ix, y + ih + 16, 13, Ui.B("Mute"));
                }
            }
            protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
            {
                App.Win.Focus(); b.E.Focus = "prg"; var p = e.GetPosition(this); var m = At(p); e.Handled = true; if (m == null) { b.Picked.Clear(); InvalidateVisual(); return; } if (e.ClickCount == 2) { b.E.Src.Open(m.Id); return; } bool had = b.Picked.Contains(m.Id); if (!had || Ui.Ctrl || Ui.Shift) b.Click(m); bool gone = false; Ui.Drag(this, e, q => { if (gone || (q.GetPosition(this) - p).Length < 6) return; gone = true; ReleaseMouseCapture(); Start(this, b.Picks); }, () => { if (!gone && had && !Ui.Ctrl && !Ui.Shift) b.Click(m); });
            }
            protected override void OnMouseRightButtonUp(MouseButtonEventArgs e) { var m = At(e.GetPosition(this)); if (m != null && !b.Picked.Contains(m.Id)) { b.Picked.Clear(); b.Click(m); } Menus.Open(b.E, this, b.E.BinMenu(m != null)); e.Handled = true; }
            protected override void OnMouseMove(MouseEventArgs e) { var m = At(e.GetPosition(this)); var t = m == null ? null : m.Name + "\n" + (m.W > 0 ? $"{m.W}×{m.H}  " : "") + (m.Duration > 0 ? M.Timecode(m.Duration * b.E.Fps, b.E.Fps) : "") + "\n" + m.Path; if (!Equals(ToolTip, t)) ToolTip = t; }
            protected override void OnPreviewMouseWheel(MouseWheelEventArgs e) { if (!Ui.Ctrl) return; e.Handled = true; size = Math.Max(90, Math.Min(280, size + e.Delta / 8.0)); Prefs.Set("bin", size); InvalidateMeasure(); InvalidateVisual(); }
        }
        protected override void OnDragOver(DragEventArgs e) { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; }
        protected override async void OnDrop(DragEventArgs e) { e.Handled = true; if (e.Data.GetData(DataFormats.FileDrop) is string[] f) await E.Import(f); }
    }
}
