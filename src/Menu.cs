using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Wattcher
{
    /// <summary>Deixa o menu do botão direito com cara de menu do Windows 11 (cantos redondos, tema escuro/claro, ícones).</summary>
    internal static class FluentMenu
    {
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        public static ContextMenuStrip Create()
        {
            var m = new ContextMenuStrip();
            Style(m);
            return m;
        }

        /// <summary>Item com símbolo (fonte de ícones do Windows) à esquerda.</summary>
        public static ToolStripMenuItem Item(string text, string glyph, EventHandler click)
        {
            var it = new ToolStripMenuItem(text, null, click);
            it.Tag = glyph;
            return it;
        }

        static void Style(ToolStripDropDownMenu m)
        {
            m.ShowImageMargin = false;
            m.ShowCheckMargin = true;
            m.Font = new Font(MenuFont(), 9.5f);
            m.Padding = new Padding(4, 6, 4, 6);
            m.DropShadowEnabled = false; // a sombra vem do DWM, junto com os cantos redondos
            m.Opening += (s, e) => Prepare(m);
            m.HandleCreated += (s, e) => Round(m.Handle);
            m.ItemAdded += (s, e) => StyleItem(e.Item);
            foreach (ToolStripItem it in m.Items) StyleItem(it);
        }

        /// <summary>Fonte dos menus do Windows 11 (Segoe UI Variable), com Segoe UI como reserva.</summary>
        static string MenuFont()
        {
            using (var f = new Font("Segoe UI Variable Text", 10f))
                return f.Name == "Segoe UI Variable Text" ? f.Name : "Segoe UI";
        }

        static void StyleItem(ToolStripItem it)
        {
            if (it is ToolStripSeparator) { it.AutoSize = false; it.Height = 9; return; }
            it.Padding = new Padding(2, 7, 44, 7);
            var mi = it as ToolStripMenuItem;
            if (mi != null && mi.DropDown is ToolStripDropDownMenu && !(mi.DropDown.Tag is string))
            {
                mi.DropDown.Tag = "fluent";
                Style((ToolStripDropDownMenu)mi.DropDown);
            }
        }

        static void Prepare(ToolStripDropDownMenu m)
        {
            bool light = AppsLight();
            var colors = new Palette(light);
            m.Renderer = new Renderer(colors);
            // largura pelo texto mais comprido: o cálculo automático do Windows corta o texto
            int max = 0;
            foreach (ToolStripItem it in m.Items)
                if (!(it is ToolStripSeparator))
                    max = Math.Max(max, TextRenderer.MeasureText(it.Text, it.Font ?? m.Font).Width);
            m.MinimumSize = new Size(Renderer.TextX + max + Renderer.CheckW + 24, 0);
            m.BackColor = colors.Back;
            m.ForeColor = colors.Text;
        }

        static void Round(IntPtr h)
        {
            int round = 3; // DWMWCP_ROUNDSMALL
            try { DwmSetWindowAttribute(h, 33, ref round, 4); } catch { }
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

        sealed class Palette
        {
            public readonly Color Back, Hover, Text, Dim, Line, Accent;
            public Palette(bool light)
            {
                Back = light ? Color.FromArgb(0xF9, 0xF9, 0xF9) : Color.FromArgb(0x2B, 0x2B, 0x2B);
                Hover = light ? Color.FromArgb(0xEA, 0xEA, 0xEA) : Color.FromArgb(0x3A, 0x3A, 0x3A);
                Text = light ? Color.FromArgb(0x1A, 0x1A, 0x1A) : Color.FromArgb(0xF2, 0xF2, 0xF2);
                Dim = light ? Color.FromArgb(0x80, 0x80, 0x80) : Color.FromArgb(0x8A, 0x8A, 0x8A);
                Line = light ? Color.FromArgb(0xE3, 0xE3, 0xE3) : Color.FromArgb(0x40, 0x40, 0x40);
                Accent = light ? Color.FromArgb(0x00, 0x5F, 0xB8) : Color.FromArgb(0x60, 0xCD, 0xFF);
            }
        }

        sealed class Renderer : ToolStripRenderer
        {
            readonly Palette _c;
            public Renderer(Palette c) { _c = c; }

            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
            {
                using (var b = new SolidBrush(_c.Back)) e.Graphics.FillRectangle(b, e.AffectedBounds);
            }

            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) { }
            protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }

            // Coluna do ícone: 12..32 px; texto a partir de 40 px; marca de "ligado" à direita.
            internal const int IconX = 12, IconW = 18, TextX = 42, CheckW = 30;

            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
            {
                var g = e.Graphics;
                int w = VisibleWidth(e.Item);
                // sempre limpa o fundo inteiro: sem isso o texto é redesenhado por cima e "engorda"
                using (var bg = new SolidBrush(_c.Back)) g.FillRectangle(bg, 0, 0, e.Item.Width, e.Item.Height);
                if (e.Item.Selected && e.Item.Enabled)
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var b = new SolidBrush(_c.Hover))
                    using (var p = Rounded(new Rectangle(4, 2, w - 8, e.Item.Height - 4), 4))
                        g.FillPath(b, p);
                }
                var mi = e.Item as ToolStripMenuItem;
                if (mi != null && mi.Checked)
                    DrawGlyph(g, "", new Rectangle(w - CheckW, 0, CheckW - 8, e.Item.Height), _c.Accent, 12f);

                // O item inteiro (fundo, ícone e texto) é desenhado aqui, numa passada só: assim o texto
                // nunca é pintado duas vezes por cima (o que o deixava grosso e irregular).
                var item = e.Item;
                var color = item.Enabled ? _c.Text : _c.Dim;
                var glyph = item.Tag as string;
                if (glyph != null) DrawGlyph(g, glyph, new Rectangle(IconX, 0, IconW, item.Height), color, 15f);
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; // tons de cinza, como os menus do Windows 11
                using (var b = new SolidBrush(color))
                using (var sf = (StringFormat)StringFormat.GenericTypographic.Clone())
                {
                    sf.FormatFlags |= StringFormatFlags.NoWrap;
                    sf.LineAlignment = StringAlignment.Center;
                    sf.Trimming = StringTrimming.EllipsisCharacter;
                    sf.HotkeyPrefix = HotkeyPrefix.None;
                    g.DrawString(item.Text, item.Font, b, new RectangleF(TextX, 0, w - TextX - CheckW, item.Height), sf);
                }
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) { }

            /// <summary>Largura que aparece de fato (o item às vezes se mede mais largo que o menu).</summary>
            static int VisibleWidth(ToolStripItem item)
            {
                var owner = item.Owner;
                return owner == null ? item.Width : Math.Min(item.Width, owner.DisplayRectangle.Right - item.Bounds.X);
            }

            protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e) { }

            static void DrawGlyph(Graphics g, string glyph, Rectangle r, Color color, float px)
            {
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                using (var f = new Font(Theme.SymbolFont, px, GraphicsUnit.Pixel))
                using (var b = new SolidBrush(color))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString(glyph, f, b, r, sf);
            }

            protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
            {
                int y = e.Item.Height / 2;
                using (var p = new Pen(_c.Line)) e.Graphics.DrawLine(p, 6, y, e.Item.Width - 6, y);
            }

            protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
            {
                using (var f = new Font(Theme.SymbolFont, 9f, GraphicsUnit.Pixel))
                using (var b = new SolidBrush(_c.Dim))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    e.Graphics.DrawString("", f, b, e.ArrowRectangle, sf);
            }

            static GraphicsPath Rounded(Rectangle r, int rad)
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
        }
    }
}
