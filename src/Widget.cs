using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Wattcher
{
    /// <summary>
    /// Faixa "grudada" dentro da barra de tarefas, logo à esquerda da bandeja, com o símbolo de cada
    /// aparelho e a porcentagem. O Windows 11 não tem API oficial para isso: a janela vira filha da
    /// barra (Shell_TrayWnd) e é desenhada com transparência por pixel (janela em camadas).
    /// </summary>
    internal sealed class TaskbarWidget : NativeWindow, IDisposable
    {
        #region Win32
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int W, H; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte Op, Flags, Alpha, Format; }
        [StructLayout(LayoutKind.Sequential)] struct TRACKMOUSEEVENT { public int cbSize; public uint dwFlags; public IntPtr hwnd; public uint dwHoverTime; }

        [DllImport("user32.dll")] static extern IntPtr FindWindow(string cls, string name);
        [DllImport("user32.dll")] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string name);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hgt, uint flags);
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr hdcDst, IntPtr pptDst, ref SIZE size, IntPtr hdcSrc, ref POINT ptSrc, int key, ref BLEND blend, int flags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("user32.dll")] static extern bool TrackMouseEvent(ref TRACKMOUSEEVENT e);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);

        const int WS_CHILD = 0x40000000, WS_VISIBLE = 0x10000000, WS_CLIPSIBLINGS = 0x04000000;
        const int WS_EX_LAYERED = 0x80000, WS_EX_TOOLWINDOW = 0x80;
        const uint SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40, SWP_HIDEWINDOW = 0x80;
        const int WM_MOUSEMOVE = 0x200, WM_LBUTTONUP = 0x202, WM_RBUTTONUP = 0x205, WM_MOUSELEAVE = 0x2A3;
        #endregion

        readonly Func<List<PanelItem>> _items;
        readonly Action _leftClick;
        readonly Action<Point> _rightClick;
        readonly Timer _follow;
        IntPtr _taskbar;
        bool _hover, _tracking;
        Rectangle _last;
        string _lastSig;

        public bool Attached { get { return Handle != IntPtr.Zero && IsWindow(_taskbar); } }

        public TaskbarWidget(Func<List<PanelItem>> items, Action leftClick, Action<Point> rightClick)
        {
            _items = items;
            _leftClick = leftClick;
            _rightClick = rightClick;
            _follow = new Timer { Interval = 1000 };
            _follow.Tick += (s, e) => Refresh(false);
        }

        public bool Start()
        {
            _follow.Start();
            return Attach();
        }

        bool Attach()
        {
            if (Handle != IntPtr.Zero) { try { DestroyHandle(); } catch { } }
            _taskbar = FindWindow("Shell_TrayWnd", null);
            if (_taskbar == IntPtr.Zero) return false;
            var cp = new CreateParams();
            cp.Caption = AppInfo.Name;
            cp.Parent = _taskbar;
            cp.Style = WS_CHILD | WS_VISIBLE | WS_CLIPSIBLINGS;
            cp.ExStyle = WS_EX_LAYERED | WS_EX_TOOLWINDOW;
            try { CreateHandle(cp); }
            catch { return false; }
            _last = Rectangle.Empty;
            _lastSig = null;
            Refresh(true);
            return Handle != IntPtr.Zero;
        }

        /// <summary>Redesenha (se mudou algo) e reposiciona ao lado da bandeja.</summary>
        public void Refresh(bool force)
        {
            if (_taskbar == IntPtr.Zero || !IsWindow(_taskbar)) { Attach(); return; }
            if (Handle == IntPtr.Zero) return;

            RECT tb, tray;
            GetWindowRect(_taskbar, out tb);
            var notify = FindWindowEx(_taskbar, IntPtr.Zero, "TrayNotifyWnd", null);
            if (notify == IntPtr.Zero || !GetWindowRect(notify, out tray)) tray = new RECT { L = tb.R, T = tb.T, R = tb.R, B = tb.B };

            int height = tb.B - tb.T;
            float s = Math.Max(1f, height / 48f);
            var items = _items();
            bool light = Theme.LightTaskbar();
            string sig = Signature(items, light) + "|" + height + "|" + _hover;

            if (items.Count == 0)
            {
                SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, SWP_NOACTIVATE | SWP_HIDEWINDOW);
                _last = Rectangle.Empty;
                _lastSig = sig;
                return;
            }

            using (var bmp = Draw(items, height, s, light))
            {
                int x = (tray.L - tb.L) - bmp.Width - (int)(6 * s);
                var rect = new Rectangle(x, 0, bmp.Width, height);
                if (rect != _last || force)
                {
                    SetWindowPos(Handle, IntPtr.Zero, rect.X, rect.Y, rect.Width, rect.Height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
                    _last = rect;
                }
                if (sig != _lastSig || force || rect.Size != _last.Size)
                {
                    Push(bmp);
                    _lastSig = sig;
                }
            }
        }

        static string Signature(List<PanelItem> items, bool light)
        {
            var parts = new List<string>();
            foreach (var it in items)
                parts.Add(it.Reading.Kind + ":" + it.Reading.Percent + ":" + it.Reading.Charging + ":" + it.Stale);
            return string.Join(",", parts) + "|" + light;
        }

        internal Bitmap Draw(List<PanelItem> items, int height, float s, bool light)
        {
            var fg = light ? Color.FromArgb(0x1A, 0x1A, 0x1A) : Color.White;
            using (var glyphFont = new Font(Theme.SymbolFont, 16f * s, GraphicsUnit.Pixel))
            using (var boltFont = new Font(Theme.SymbolFont, 11f * s, GraphicsUnit.Pixel))
            using (var textFont = new Font("Segoe UI Semibold", 12.5f * s, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var measure = new Bitmap(1, 1))
            using (var mg = Graphics.FromImage(measure))
            {
                var fmt = StringFormat.GenericTypographic;
                float pad = 8 * s, gapIcon = 5 * s, gapItem = 14 * s;

                // mede tudo primeiro para saber a largura
                var widths = new List<float[]>();
                float total = pad;
                foreach (var it in items)
                {
                    float gw = mg.MeasureString(Theme.Glyph(it.Reading.Kind), glyphFont, PointF.Empty, fmt).Width;
                    float tw = mg.MeasureString(Pct(it), textFont, PointF.Empty, fmt).Width;
                    float bw = it.Reading.Charging && !it.Stale ? mg.MeasureString("", boltFont, PointF.Empty, fmt).Width + 2 * s : 0;
                    widths.Add(new[] { gw, tw, bw });
                    total += gw + gapIcon + tw + bw + gapItem;
                }
                total = total - gapItem + pad;

                var bmp = new Bitmap((int)Math.Ceiling(total), height, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.FromArgb(1, 0, 0, 0)); // alfa 1: invisível, mas recebe cliques
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                    if (_hover)
                    {
                        var hr = new RectangleF(1, 4 * s, bmp.Width - 2, height - 8 * s);
                        using (var hb = new SolidBrush(Color.FromArgb(light ? 0x18 : 0x22, light ? Color.Black : Color.White)))
                        using (var p = Rounded(hr, 5 * s))
                            g.FillPath(hb, p);
                    }

                    float x = pad, mid = height / 2f;
                    for (int i = 0; i < items.Count; i++)
                    {
                        var it = items[i];
                        var w = widths[i];
                        var c = it.Stale ? Color.FromArgb(0x80, fg) : fg;
                        var pctColor = c;
                        var level = it.Reading.Percent;
                        if (!it.Stale && !it.Reading.Charging && level.HasValue && level.Value <= 20) pctColor = Color.FromArgb(0xFF, 0x7A, 0x6E);

                        DrawBold(g, Theme.Glyph(it.Reading.Kind), glyphFont, c, x, mid, fmt, 0f);
                        x += w[0] + gapIcon;
                        using (var b = new SolidBrush(pctColor))
                            DrawCentered(g, Pct(it), textFont, b, x, mid, fmt);
                        x += w[1];
                        if (w[2] > 0)
                        {
                            DrawBold(g, "", boltFont, Color.FromArgb(0x7D, 0xD8, 0x7D), x + 2 * s, mid, fmt, 0.6f * s);
                            x += w[2];
                        }
                        x += gapItem;
                    }
                }
                return bmp;
            }
        }

        /// <summary>Símbolo com traço engrossado, no peso dos ícones da bandeja do Windows.</summary>
        static void DrawBold(Graphics g, string text, Font f, Color c, float x, float mid, StringFormat fmt, float stroke)
        {
            var sz = g.MeasureString(text, f, PointF.Empty, fmt);
            using (var path = new GraphicsPath())
            using (var b = new SolidBrush(c))
            using (var pen = new Pen(c, Math.Max(0.1f, stroke)) { LineJoin = LineJoin.Round })
            {
                path.AddString(text, f.FontFamily, (int)f.Style, f.Size, new PointF(x, mid - sz.Height / 2f), fmt);
                g.FillPath(b, path);
                if (stroke > 0) g.DrawPath(pen, path);
            }
        }

        static string Pct(PanelItem it) { return it.Reading.Percent.HasValue ? it.Reading.Percent.Value + "%" : "—"; }

        static void DrawCentered(Graphics g, string text, Font f, Brush b, float x, float mid, StringFormat fmt)
        {
            var sz = g.MeasureString(text, f, PointF.Empty, fmt);
            g.DrawString(text, f, b, x, mid - sz.Height / 2f, fmt);
        }

        static GraphicsPath Rounded(RectangleF r, float rad)
        {
            float d = rad * 2;
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        void Push(Bitmap bmp)
        {
            IntPtr screen = GetDC(IntPtr.Zero);
            IntPtr mem = CreateCompatibleDC(screen);
            IntPtr hbmp = bmp.GetHbitmap(Color.FromArgb(0));
            IntPtr old = SelectObject(mem, hbmp);
            try
            {
                var size = new SIZE { W = bmp.Width, H = bmp.Height };
                var src = new POINT();
                var blend = new BLEND { Op = 0, Flags = 0, Alpha = 255, Format = 1 }; // AC_SRC_ALPHA
                UpdateLayeredWindow(Handle, screen, IntPtr.Zero, ref size, mem, ref src, 0, ref blend, 2);
            }
            finally
            {
                SelectObject(mem, old);
                DeleteObject(hbmp);
                DeleteDC(mem);
                ReleaseDC(IntPtr.Zero, screen);
            }
        }

        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case WM_MOUSEMOVE:
                    if (!_tracking)
                    {
                        var t = new TRACKMOUSEEVENT { cbSize = Marshal.SizeOf(typeof(TRACKMOUSEEVENT)), dwFlags = 2, hwnd = Handle };
                        _tracking = TrackMouseEvent(ref t);
                    }
                    if (!_hover) { _hover = true; Refresh(false); }
                    break;
                case WM_MOUSELEAVE:
                    _tracking = false;
                    _hover = false;
                    Refresh(false);
                    break;
                case WM_LBUTTONUP:
                    _leftClick();
                    return;
                case WM_RBUTTONUP:
                    _rightClick(Cursor.Position);
                    return;
            }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            _follow.Stop();
            _follow.Dispose();
            if (Handle != IntPtr.Zero) { try { DestroyHandle(); } catch { } }
        }
    }
}
