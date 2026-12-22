using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.Windows.Forms;

namespace SynapseAnimaticStudio
{
    /// 창 맨 위 얇은 띠: 프로젝트 목록 · 제목 · 새로고침 · 주소 복사 · 전체 화면
    class TopBar : Control
    {
        public class Btn { public string Glyph, Text, Tip; public Action Click; public bool Right; internal Rectangle R; }
        public readonly List<Btn> Buttons = new List<Btn>();
        public string Title = "", Note = "";
        Btn hot, down; readonly ToolTip tip = new ToolTip();
        static readonly Color Bg = Color.FromArgb(0x16, 0x16, 0x16), Ink = Color.FromArgb(0xe6, 0xe6, 0xe6), Mute = Color.FromArgb(0x9c, 0x9c, 0x9c), Acc = Color.FromArgb(0xff, 0x8a, 0x1f);
        public TopBar() { SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); Dock = DockStyle.Top; TabStop = false; }
        float S => DeviceDpi / 96f;
        public void Fit() { Height = (int)(34 * S); Invalidate(); }
        public void Set(string title, string note) { Title = title; Note = note; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(Bg); g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            using (var icon = new Font("Segoe MDL2 Assets", 10f * S * 96 / 72 * .92f, GraphicsUnit.Pixel))
            using (var text = new Font("Malgun Gothic", 12.5f * S, GraphicsUnit.Pixel))
            using (var bold = new Font("Malgun Gothic", 13f * S, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                int l = (int)(6 * S), r = Width - (int)(6 * S), h = Height;
                foreach (var b in Buttons)
                {
                    int w = (int)(34 * S) + (b.Text == null ? 0 : TextRenderer.MeasureText(b.Text, text, Size.Empty, TextFormatFlags.NoPadding).Width + (int)(8 * S));
                    if (b.Right) { r -= w; b.R = new Rectangle(r, (int)(3 * S), w, h - (int)(6 * S)); } else { b.R = new Rectangle(l, (int)(3 * S), w, h - (int)(6 * S)); l += w; }
                    if (b == hot) using (var br = new SolidBrush(b == down ? Color.FromArgb(0x0c, 0x0c, 0x0c) : Color.FromArgb(0x30, 0x30, 0x30))) g.FillRectangle(br, b.R);
                    TextRenderer.DrawText(g, b.Glyph, icon, new Rectangle(b.R.X, b.R.Y, (int)(34 * S), b.R.Height), b == hot ? Acc : Ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                    if (b.Text != null) TextRenderer.DrawText(g, b.Text, text, new Rectangle(b.R.X + (int)(32 * S), b.R.Y, b.R.Width, b.R.Height), Ink, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
                var mid = new Rectangle(l + (int)(12 * S), 0, Math.Max(0, r - l - (int)(24 * S)), h);
                TextRenderer.DrawText(g, Title, bold, mid, Ink, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                int tw = TextRenderer.MeasureText(Title, bold).Width; mid.X += tw + (int)(6 * S); mid.Width -= tw + (int)(6 * S);
                if (mid.Width > 40) TextRenderer.DrawText(g, Note, text, mid, Mute, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
            using (var p = new Pen(Color.FromArgb(0x0a, 0x0a, 0x0a))) g.DrawLine(p, 0, Height - 1, Width, Height - 1);
        }
        Btn Hit(Point p) => Buttons.Find(b => b.R.Contains(p));
        protected override void OnMouseMove(MouseEventArgs e) { var b = Hit(e.Location); if (b != hot) { hot = b; tip.SetToolTip(this, b?.Tip ?? ""); Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { hot = null; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { down = Hit(e.Location); Invalidate(); } }
        protected override void OnMouseUp(MouseEventArgs e) { var b = down; down = null; Invalidate(); if (b != null && b == Hit(e.Location)) b.Click(); }
    }
}
