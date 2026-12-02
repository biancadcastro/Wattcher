using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Wattcher
{
    internal sealed class PanelItem
    {
        public DeviceReading Reading;
        public DateTime LastSeen;
        public bool Stale;
    }

    /// <summary>
    /// Janelinha que abre ao clicar no widget, no estilo dos painéis do Windows 11 (Wi-Fi, som):
    /// um cartão por aparelho e um rodapé com a hora da leitura e o botão de atualizar.
    /// </summary>
    internal sealed class Painel : Form
    {
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        readonly Func<List<PanelItem>> _items;
        readonly Action _refresh;
        Rectangle _refreshRect;
        bool _refreshHover;
        float _s = 1f;
        bool _light;

        // medidas em pixels "lógicos" (multiplicadas pela escala da tela)
        const int W = 296, Pad = 10, HeaderH = 38, CardH = 58, CardGap = 4, FooterH = 42;

        public Painel(Func<List<PanelItem>> items, Action refresh)
        {
            _items = items;
            _refresh = refresh;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            KeyPreview = true;
            Text = AppInfo.Name;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x80; // WS_EX_TOOLWINDOW: fora do Alt+Tab
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int round = 2; // DWMWCP_ROUND
            try { DwmSetWindowAttribute(Handle, 33, ref round, 4); } catch { }
        }

        int S(float v) { return (int)Math.Round(v * _s); }

        public void ShowNear(Point cursor)
        {
            using (var g = CreateGraphics()) _s = g.DpiX / 96f;
            _light = AppsLight();
            var list = _items();
            int rows = Math.Max(1, list.Count);
            Size = new Size(S(W), S(HeaderH) + rows * S(CardH) + (rows - 1) * S(CardGap) + S(Pad) + S(FooterH));

            var wa = Screen.FromPoint(cursor).WorkingArea;
            int x = Math.Min(Math.Max(wa.Left + S(12), cursor.X - Width / 2), wa.Right - Width - S(12));
            int y = Math.Min(wa.Bottom, TaskbarTop(cursor)) - Height - S(12);
            if (cursor.Y < wa.Top + wa.Height / 2) y = wa.Top + S(12); // barra de tarefas em cima
            Location = new Point(x, y);
            BackColor = Pal.Window(_light);
            Show();
            Activate();
            Invalidate();
        }

        /// <summary>Desenha o painel numa imagem, sem mostrar a janela (para prévias).</summary>
        internal Bitmap RenderPreview(bool light, float scale)
        {
            _s = scale;
            _light = light;
            int rows = Math.Max(1, _items().Count);
            Size = new Size(S(W), S(HeaderH) + rows * S(CardH) + (rows - 1) * S(CardGap) + S(Pad) + S(FooterH));
            BackColor = Pal.Window(light);
            var bmp = new Bitmap(Width, Height);
            DrawToBitmap(bmp, new Rectangle(Point.Empty, Size));
            return bmp;
        }

        [DllImport("user32.dll")] static extern IntPtr FindWindow(string cls, string name);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }

        /// <summary>
        /// Topo da barra de tarefas na tela do cursor. Com a barra escondendo sozinha, a "área de trabalho"
        /// do Windows inclui a barra, e o painel/menu acabariam atrás dela.
        /// </summary>
        internal static int TaskbarTop(Point cursor)
        {
            var screen = Screen.FromPoint(cursor).Bounds;
            foreach (var cls in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" })
            {
                var h = FindWindow(cls, null);
                RECT r;
                if (h == IntPtr.Zero || !GetWindowRect(h, out r)) continue;
                var rect = Rectangle.FromLTRB(r.L, r.T, r.R, r.B);
                if (rect.Contains(cursor) && r.T > screen.Top + screen.Height / 2) return r.T;
            }
            return screen.Bottom;
        }

        static bool AppsLight()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    var v = k == null ? null : k.GetValue("AppsUseLightTheme");
                    return v is int && (int)v == 1;
                }
            }
            catch { return false; }
        }

        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); Hide(); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) Hide();
            if (e.KeyCode == Keys.F5) _refresh();
            base.OnKeyDown(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (_refreshRect.Contains(e.Location)) _refresh();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool h = _refreshRect.Contains(e.Location);
            if (h != _refreshHover) { _refreshHover = h; Invalidate(_refreshRect); }
            Cursor = h ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_refreshHover) { _refreshHover = false; Invalidate(_refreshRect); }
        }

        // ---------- cores ----------

        static class Pal
        {
            public static Color Window(bool l) { return l ? Color.FromArgb(0xEE, 0xEE, 0xEE) : Color.FromArgb(0x1F, 0x1F, 0x1F); }
            public static Color Card(bool l) { return l ? Color.FromArgb(0xFB, 0xFB, 0xFB) : Color.FromArgb(0x2B, 0x2B, 0x2B); }
            public static Color CardLine(bool l) { return l ? Color.FromArgb(0xE2, 0xE2, 0xE2) : Color.FromArgb(0x33, 0x33, 0x33); }
            public static Color Tile(bool l) { return l ? Color.FromArgb(0xEC, 0xEC, 0xEC) : Color.FromArgb(0x38, 0x38, 0x38); }
            public static Color Footer(bool l) { return l ? Color.FromArgb(0xE4, 0xE4, 0xE4) : Color.FromArgb(0x1A, 0x1A, 0x1A); }
            public static Color Text(bool l) { return l ? Color.FromArgb(0x1B, 0x1B, 0x1B) : Color.White; }
            public static Color Dim(bool l) { return l ? Color.FromArgb(0x5F, 0x5F, 0x5F) : Color.FromArgb(0xA6, 0xA6, 0xA6); }
            public static Color Track(bool l) { return l ? Color.FromArgb(0xDA, 0xDA, 0xDA) : Color.FromArgb(0x45, 0x45, 0x45); }
            public static Color Hover(bool l) { return l ? Color.FromArgb(0xD8, 0xD8, 0xD8) : Color.FromArgb(0x33, 0x33, 0x33); }
            public static Color Level(int pct, bool charging, bool l)
            {
                if (charging) return l ? Color.FromArgb(0x00, 0x67, 0xC0) : Color.FromArgb(0x60, 0xCD, 0xFF);
                if (pct <= 20) return l ? Color.FromArgb(0xC4, 0x2B, 0x1C) : Color.FromArgb(0xFF, 0x99, 0xA4);
                if (pct < 50) return l ? Color.FromArgb(0x9D, 0x5D, 0x00) : Color.FromArgb(0xFC, 0xE1, 0x00);
                return l ? Color.FromArgb(0x0F, 0x7B, 0x0F) : Color.FromArgb(0x6C, 0xCB, 0x5F);
            }
        }

        /// <summary>Fonte em pixels já multiplicados pela escala (igual a pontos na tela real, e nítida nas prévias em 2x).</summary>
        Font Px(string family, float points) { return new Font(family, points * 96f / 72f * _s, GraphicsUnit.Pixel); }

        static string Family(string preferred, string fallback)
        {
            using (var f = new Font(preferred, 10f))
                return f.Name == preferred ? preferred : fallback;
        }

        // ---------- desenho ----------

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            bool l = _light;

            string text = Family("Segoe UI Variable Text", "Segoe UI");
            string textSemi = Family("Segoe UI Variable Text Semibold", "Segoe UI Semibold");
            string display = Family("Segoe UI Variable Display Semib", "Segoe UI Semibold");

            using (var titleF = Px(textSemi, 9.5f))
            using (var nameF = Px(textSemi, 9f))
            using (var smallF = Px(text, 8f))
            using (var pctF = Px(display, 13f))
            using (var glyphF = Px(Theme.SymbolFont, 12f))
            using (var iconBtnF = Px(Theme.SymbolFont, 11f))
            using (var textB = new SolidBrush(Pal.Text(l)))
            using (var dimB = new SolidBrush(Pal.Dim(l)))
            {
                // título
                g.DrawString(AppInfo.Name, titleF, textB, S(Pad + 4), S(12));

                var items = _items();
                int y = S(HeaderH);
                if (items.Count == 0)
                {
                    var card = new Rectangle(S(Pad), y, Width - 2 * S(Pad), S(CardH));
                    FillCard(g, card, l);
                    g.DrawString("Procurando aparelhos…", smallF, dimB, card.X + S(16), card.Y + S(22));
                    y += S(CardH) + S(CardGap);
                }
                foreach (var it in items)
                {
                    var card = new Rectangle(S(Pad), y, Width - 2 * S(Pad), S(CardH));
                    DrawCard(g, card, it, l, nameF, smallF, pctF, glyphF, textB, dimB);
                    y += S(CardH) + S(CardGap);
                }

                // rodapé: faixa mais escura, hora da leitura e botão de atualizar
                int fy = Height - S(FooterH);
                using (var fb = new SolidBrush(Pal.Footer(l))) g.FillRectangle(fb, 0, fy, Width, S(FooterH));
                using (var lp = new Pen(Pal.CardLine(l))) g.DrawLine(lp, 0, fy, Width, fy);

                string when = items.Count == 0 ? "" : "Lido " + Ago(items.Max(i => i.LastSeen));
                var ws = g.MeasureString(when, smallF);
                g.DrawString(when, smallF, dimB, S(Pad + 4), fy + (S(FooterH) - ws.Height) / 2f);

                int bs = S(28);
                _refreshRect = new Rectangle(Width - S(Pad) - bs, fy + (S(FooterH) - bs) / 2, bs, bs);
                if (_refreshHover)
                    using (var hb = new SolidBrush(Pal.Hover(l)))
                    using (var p = Round(_refreshRect, S(4)))
                        g.FillPath(hb, p);
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString("", iconBtnF, textB, _refreshRect, sf);
            }
        }

        void FillCard(Graphics g, Rectangle r, bool l)
        {
            using (var b = new SolidBrush(Pal.Card(l)))
            using (var p = Round(r, S(6)))
            using (var line = new Pen(Pal.CardLine(l)))
            {
                g.FillPath(b, p);
                g.DrawPath(line, p);
            }
        }

        void DrawCard(Graphics g, Rectangle card, PanelItem it, bool l,
            Font nameF, Font smallF, Font pctF, Font glyphF, Brush textB, Brush dimB)
        {
            var r = it.Reading;
            FillCard(g, card, l);

            // quadradinho com o símbolo do aparelho
            int ts = S(34);
            var tile = new Rectangle(card.X + S(12), card.Y + (card.Height - ts) / 2, ts, ts);
            using (var tb = new SolidBrush(Pal.Tile(l)))
            using (var p = Round(tile, S(6)))
                g.FillPath(tb, p);
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(Theme.Glyph(r.Kind), glyphF, it.Stale ? dimB : textB, tile, sf);
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            int textX = tile.Right + S(12);
            int right = card.Right - S(14);

            // porcentagem
            string pct = r.Percent.HasValue ? r.Percent.Value + "%" : "—";
            var ps = g.MeasureString(pct, pctF);
            g.DrawString(pct, pctF, it.Stale ? dimB : textB, right - ps.Width + S(4), card.Y + S(9));

            // nome e situação
            using (var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                g.DrawString(r.Name, nameF, textB, new RectangleF(textX, card.Y + S(9), right - textX - ps.Width - S(6), S(20)), sf);
                g.DrawString(SubLine(it), smallF, dimB, new RectangleF(textX, card.Y + S(26), right - textX, S(18)), sf);
            }

            // barra fina de carga
            var bar = new Rectangle(textX, card.Bottom - S(11), right - textX, S(3));
            using (var trk = new SolidBrush(Pal.Track(l))) using (var p = Pill(bar)) g.FillPath(trk, p);
            if (r.Percent.HasValue && r.Percent.Value > 0)
            {
                var fill = new Rectangle(bar.X, bar.Y, Math.Max(bar.Height, bar.Width * Math.Min(100, r.Percent.Value) / 100), bar.Height);
                var c = it.Stale ? Pal.Dim(l) : Pal.Level(r.Percent.Value, r.Charging, l);
                using (var fb = new SolidBrush(c)) using (var p = Pill(fill)) g.FillPath(fb, p);
            }
        }

        static string SubLine(PanelItem it)
        {
            var r = it.Reading;
            var parts = new List<string>();
            if (r.Kind == DeviceKind.Fone && (r.Left.HasValue || r.Right.HasValue || r.Case.HasValue))
            {
                parts.Add("Esq. " + Pct(r.Left) + (r.LeftCharging ? " ⚡" : ""));
                parts.Add("Dir. " + Pct(r.Right) + (r.RightCharging ? " ⚡" : ""));
                parts.Add("Estojo " + Pct(r.Case) + (r.CaseCharging ? " ⚡" : ""));
                if (it.Stale) parts.Add("sem sinal " + Ago(it.LastSeen));
                return string.Join("   ", parts);
            }
            if (it.Stale) return "Sem sinal " + Ago(it.LastSeen);
            if (r.Full) return "Carga completa";
            if (r.Charging) return "Carregando";
            return r.Approximate ? "Aproximado" : "Conectado";
        }

        static string Pct(int? v) { return v.HasValue ? v.Value + "%" : "—"; }

        static string Ago(DateTime t)
        {
            var d = DateTime.Now - t;
            if (d.TotalMinutes < 1) return "agora";
            if (d.TotalMinutes < 60) return "há " + (int)d.TotalMinutes + " min";
            if (d.TotalHours < 24) return "há " + (int)d.TotalHours + " h";
            return "em " + t.ToString("dd/MM HH:mm");
        }

        static GraphicsPath Round(Rectangle r, int rad)
        {
            int d = rad * 2;
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        static GraphicsPath Pill(Rectangle r)
        {
            int d = r.Height;
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 90, 180);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 180);
            p.CloseFigure();
            return p;
        }
    }
}
