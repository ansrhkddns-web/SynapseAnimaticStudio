using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SynapseAnimaticStudio
{
    static class Menus
    {
        /// What a test last opened, because tests must never put a menu on the screen
        public static object[] Last; public static Editor LastFor;
        public static List<Control> Build(Editor e, object[] items)
        {
            var o = new List<Control>(); foreach (var x in items)
            {
                if (x == null) { if (o.Count > 0 && !(o[o.Count - 1] is Separator)) o.Add(new Separator { Style = (Style)Application.Current.FindResource(MenuItem.SeparatorStyleKey) }); continue; }
                if (x is string id) { var c = e.Cmds[id]; var extra = id == "undo" ? e.UndoInfo["label"].Str() : id == "redo" ? e.RedoInfo["label"].Str() : ""; var i = new MenuItem { Header = Word(L.T(id == "play" && e.Playing ? "멈춤" : c.Label) + (extra == "" ? "" : ": " + extra)), InputGestureText = c.Key == null ? "" : KeyNames.Pretty(c.Key), IsEnabled = c.Can == null || c.Can(), IsChecked = c.On != null && c.On(), Icon = c.Icon == null ? null : Icons.Make(id == "play" && e.Playing ? "pause" : c.Icon, 16) }; i.Click += (s, a) => c.Do(); o.Add(i); continue; }
                var t = (Act)x; var m = new MenuItem { Header = Word(L.T(t.Label)), IsEnabled = !t.Off, IsChecked = t.On, Icon = t.Color != null ? new Rectangle { Width = 13, Height = 13, RadiusX = 3, RadiusY = 3, Fill = Ui.Hex(t.Color) } : t.Icon == null ? null : (object)Icons.Make(t.Icon, 16) }; if (t.Do != null) m.Click += (s, a) => { if (a.Source == m) t.Do(); }; if (t.Kids != null) foreach (var k in Build(e, t.Kids)) m.Items.Add(k); o.Add(m);
            }
            if (o.Count > 0 && o[o.Count - 1] is Separator) o.RemoveAt(o.Count - 1); return o;
        }
        static TextBlock Word(string s) => new TextBlock { Text = s, MaxWidth = 360, TextTrimming = TextTrimming.CharacterEllipsis };
        public static void Open(Editor e, UIElement at, object[] items, PlacementMode place = PlacementMode.MousePoint) { if (App.Test) { Last = items; LastFor = e; return; } var m = new ContextMenu { PlacementTarget = at, Placement = place }; foreach (var c in Build(e, items)) m.Items.Add(c); m.IsOpen = true; }
        public static Menu Bar(Editor e)
        {
            var b = new Menu { VerticalAlignment = VerticalAlignment.Center }; foreach (var (name, _) in e.MainMenu()) { var top = new MenuItem { Header = L.T(name) }; top.Items.Add(new MenuItem()); top.SubmenuOpened += (s, a) => { if (a.OriginalSource != top) return; top.Items.Clear(); foreach (var c in Build(e, e.MainMenu().First(x => x.Name == name).Items)) top.Items.Add(c); }; b.Items.Add(top); }
            return b;
        }
        /// The menu as a picture for tests: same items and styles, without a popup
        public static FrameworkElement Picture(Editor e, object[] items) { var p = new StackPanel(); foreach (var c in Build(e, items)) p.Children.Add(c); var b = new Border { Style = Ui.S("PopupBox"), Child = p }; System.Windows.Documents.TextElement.SetFontFamily(b, App.Font); System.Windows.Documents.TextElement.SetFontSize(b, 12); System.Windows.Documents.TextElement.SetForeground(b, Ui.B("Ink")); return b; }
    }
}
