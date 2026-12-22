using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace SynapseAnimaticStudio
{
    /// Small helpers to build the screen in code
    static class Ui
    {
        public static Brush B(string k) => (Brush)Application.Current.Resources[k]; public static Style S(string k) => (Style)Application.Current.Resources[k];
        static readonly Dictionary<string, SolidColorBrush> brushes = new Dictionary<string, SolidColorBrush>();
        public static SolidColorBrush Hex(string s) { if (brushes.TryGetValue(s, out var b)) return b; try { b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(s)); } catch (FormatException) { b = new SolidColorBrush(Colors.Gray); } b.Freeze(); return brushes[s] = b; }
        public static T Add<T>(this T p, params UIElement[] kids) where T : Panel { foreach (var k in kids) if (k != null) p.Children.Add(k); return p; }
        public static T At<T>(this T e, int row = 0, int col = 0, int rows = 1, int cols = 1) where T : UIElement { System.Windows.Controls.Grid.SetRow(e, row); System.Windows.Controls.Grid.SetColumn(e, col); System.Windows.Controls.Grid.SetRowSpan(e, rows); System.Windows.Controls.Grid.SetColumnSpan(e, cols); return e; }
        public static T Dock<T>(this T e, Dock d) where T : UIElement { DockPanel.SetDock(e, d); return e; }
        public static Grid Grid(string rows, string cols) { var g = new Grid(); GridLength L(string s) => s == "auto" ? GridLength.Auto : s.EndsWith("*") ? new GridLength(s == "*" ? 1 : double.Parse(s.TrimEnd('*'), CultureInfo.InvariantCulture), GridUnitType.Star) : new GridLength(double.Parse(s, CultureInfo.InvariantCulture)); foreach (var r in rows.Split(' ')) g.RowDefinitions.Add(new RowDefinition { Height = L(r) }); foreach (var c in cols.Split(' ')) g.ColumnDefinitions.Add(new ColumnDefinition { Width = L(c) }); return g; }
        public static StackPanel Row(params UIElement[] k) => new StackPanel { Orientation = Orientation.Horizontal }.Add(k); public static StackPanel Col(params UIElement[] k) => new StackPanel().Add(k);
        public static TextBlock Text(string s, string color = "Ink", double size = 0, bool bold = false, bool wrap = false) { var t = new TextBlock { Text = s, Foreground = B(color), VerticalAlignment = VerticalAlignment.Center, TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis, TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap }; if (size > 0) t.FontSize = size; if (bold) t.FontWeight = FontWeights.SemiBold; return t; }
        public static Button Button(string label, Action click, string style = null, string icon = null) { object c = label; if (icon != null) { var i = Icons.Make(icon, 15); if (label == null) c = i; else { i.Margin = new Thickness(0, 0, 6, 0); var t = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center }; c = Row(i, t); } } var b = new Button { Content = c }; if (style != null) b.Style = S(style); b.Click += (s, e) => click(); return b; }
        public static Button IconButton(string icon, string tip, Action click) { var b = new Button { Content = Icons.Make(icon), Style = S("Flat"), ToolTip = tip, MinWidth = 28, Focusable = false }; System.Windows.Automation.AutomationProperties.SetName(b, tip); b.Click += (s, e) => click(); return b; }
        public static ScrollViewer Scroll(UIElement e) => new ScrollViewer { Content = e, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
        public static ComboBox Combo(IEnumerable<(string Value, string Label)> items, string value, Action<string> set) { var c = new ComboBox(); foreach (var (v, l) in items) c.Items.Add(new ComboBoxItem { Content = l, Tag = v, IsSelected = v == value }); c.SelectionChanged += (s, e) => { if (c.IsLoaded && c.SelectedItem is ComboBoxItem i && !(c.Tag is bool)) set((string)i.Tag); }; return c; }
        public static string Value(this ComboBox c) => (string)(c.SelectedItem as ComboBoxItem)?.Tag;
        public static void Show(this ComboBox c, string v) { c.Tag = true; c.SelectedItem = c.Items.OfType<ComboBoxItem>().FirstOrDefault(x => (string)x.Tag == v); c.Tag = null; }
        /// Follow the mouse until the button is let go. Lost capture ends it too.
        public static void Drag(UIElement e, MouseButtonEventArgs down, Action<MouseEventArgs> move, Action up = null)
        {
            e.CaptureMouse(); MouseEventHandler m = null, lost = null; MouseButtonEventHandler u = null; bool over = false; void End() { if (over) return; over = true; e.MouseMove -= m; e.MouseUp -= u; e.LostMouseCapture -= lost; e.ReleaseMouseCapture(); up?.Invoke(); }
            m = (s, a) => move(a); u = (s, a) => { if (a.ChangedButton == down.ChangedButton) { a.Handled = true; End(); } }; lost = (s, a) => End(); e.MouseMove += m; e.MouseUp += u; e.LostMouseCapture += lost; down.Handled = true;
        }
        static double shineAt = -1, shineW; static Brush shine;
        /// A light that sweeps over what is still loading, in step across a view this wide
        public static Brush Shine(double w)
        {
            double t = SystemParameters.ClientAreaAnimation ? Environment.TickCount % 1600 / 1600.0 : .5; if (t == shineAt && w == shineW) return shine; shineAt = t; shineW = w; double x = -160 + t * (w + 320); var b = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(x - 160, 0), EndPoint = new Point(x + 160, 0) }; foreach (var (c, o) in new[] { ("#10FFFFFF", 0.0), ("#40FFFFFF", .5), ("#10FFFFFF", 1.0) }) b.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(c), o)); b.Freeze(); return shine = b;
        }
        public static bool Ctrl => (Mods() & ModifierKeys.Control) != 0; public static bool Shift => (Mods() & ModifierKeys.Shift) != 0; public static bool Alt => (Mods() & ModifierKeys.Alt) != 0;
        public static Func<ModifierKeys> Mods = () => Keyboard.Modifiers;

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int n);
        public static void DarkTitle(Window w) { w.SourceInitialized += (s, e) => { var h = new WindowInteropHelper(w).Handle; int on = 1, col = 0x1B1B1B; if (DwmSetWindowAttribute(h, 20, ref on, 4) != 0) DwmSetWindowAttribute(h, 19, ref on, 4); DwmSetWindowAttribute(h, 35, ref col, 4); }; }
    }

    /// Dialog in the look of the program
    class Dialog : Window
    {
        public readonly StackPanel Foot = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        public static Dialog Current;
        public Dialog(string title, UIElement body, double width = 460)
        {
            Title = title; Background = Ui.B("Pan"); Foreground = Ui.B("Ink"); FontFamily = App.Font; FontSize = 12; Owner = App.Win; Width = width; SizeToContent = SizeToContent.Height; MaxHeight = 860; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner; UseLayoutRounding = true; TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display); Ui.DarkTitle(this);
            Content = new DockPanel { Margin = new Thickness(20) }.Add(Foot.Dock(System.Windows.Controls.Dock.Bottom), body); PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) { e.Handled = true; Close(); } }; if (App.Test) { ShowActivated = false; WindowStartupLocation = WindowStartupLocation.Manual; Left = -20000; Top = 0; }
        }
        public Dialog With(string label, Action go, bool main = false) { var b = Ui.Button(label, go, main ? "Go" : null); b.MinWidth = 84; b.Margin = new Thickness(8, 0, 0, 0); if (main) b.IsDefault = true; Foot.Children.Add(b); return this; }
        /// Blocks other windows but not the engine. In tests it only appears, so the test can go on.
        public void Go() { Current = this; Closed += (s, e) => { if (Current == this) Current = null; }; if (App.Test) Show(); else ShowDialog(); }
        public static void Form(Grid g, string label, UIElement x) { int r = g.RowDefinitions.Count; if (g.ColumnDefinitions.Count == 0) { g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new ColumnDefinition()); } g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); var t = Ui.Text(label, "Mute"); t.Margin = new Thickness(0, 5, 18, 5); g.Children.Add(t.At(r, 0)); if (x is FrameworkElement f) f.Margin = new Thickness(0, 5, 0, 5); g.Children.Add(x.At(r, 1)); }
        public static void Ask(string title, string value, Action<string> ok) { var t = new TextBox { Text = value, MinHeight = 28 }; Dialog d = null; d = new Dialog(title, t, 400).With(L.T("취소"), () => d.Close()).With(L.T("저장"), () => { var v = t.Text.Trim(); d.Close(); if (v != "") ok(v); }, true); d.Loaded += (s, e) => { t.Focus(); t.SelectAll(); }; d.Go(); }
        public static void Tell(string title, string text) { Dialog d = null; d = new Dialog(title, Ui.Text(text, wrap: true)).With(L.T("닫기"), () => d.Close(), true); d.Go(); }
    }

    /// Windows' own folder chooser
    static class Folder
    {
        [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")] class Impl { }
        [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileDialog { [PreserveSig] int Show(IntPtr h); void SetFileTypes(); void SetFileTypeIndex(); void GetFileTypeIndex(); void Advise(); void Unadvise(); void SetOptions(uint o); void GetOptions(out uint o); void SetDefaultFolder(IShellItem i); void SetFolder(IShellItem i); void GetFolder(); void GetCurrentSelection(); void SetFileName(); void GetFileName(); void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string t); void SetOkButtonLabel(); void SetFileNameLabel(); void GetResult(out IShellItem i); }
        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem { void BindToHandler(); void GetParent(); void GetDisplayName(uint n, [MarshalAs(UnmanagedType.LPWStr)] out string s); }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)] static extern void SHCreateItemFromParsingName(string p, IntPtr b, [In] ref Guid g, out IShellItem i);
        public static string Pick(string title, string start = null)
        {
            var d = (IFileDialog)new Impl(); d.GetOptions(out uint o); d.SetOptions(o | 0x20 | 0x40); d.SetTitle(title); if (start != null && System.IO.Directory.Exists(start)) { var g = typeof(IShellItem).GUID; SHCreateItemFromParsingName(start, IntPtr.Zero, ref g, out var i); d.SetFolder(i); }
            if (d.Show(new WindowInteropHelper(App.Win).Handle) != 0) return null; d.GetResult(out var r); r.GetDisplayName(0x80058000, out var p); return p;
        }
    }
}
