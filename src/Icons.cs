using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Wattcher
{
    internal static class Theme
    {
        public static bool LightTaskbar()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    var v = k == null ? null : k.GetValue("SystemUsesLightTheme");
                    return v is int && (int)v == 1;
                }
            }
            catch { return false; }
        }

        public static Color Level(int? pct, bool charging)
        {
            if (charging) return Color.FromArgb(0x4C, 0xC2, 0xFF);
            if (!pct.HasValue) return Color.FromArgb(0x80, 0x80, 0x80);
            if (pct.Value <= 20) return Color.FromArgb(0xFF, 0x5A, 0x4F);
            if (pct.Value < 50) return Color.FromArgb(0xFF, 0xB9, 0x00);
            return Color.FromArgb(0x3F, 0xD1, 0x6B);
        }

        /// <summary>Ícone da fonte de símbolos do Windows para cada tipo de aparelho.</summary>
        public static string Glyph(DeviceKind k)
        {
            switch (k)
            {
                case DeviceKind.Mouse: return "";
                case DeviceKind.Teclado: return "";
                case DeviceKind.Fone: return "";
                case DeviceKind.Controle: return "\uE7FC";
                case DeviceKind.Caixa: return "\uE7F5";
                default: return "";
            }
        }

        static string _symbolFont;
        public static string SymbolFont
        {
            get
            {
                if (_symbolFont == null)
                {
                    _symbolFont = "Segoe MDL2 Assets";
                    using (var f = new InstalledFontCollection())
                        foreach (var fam in f.Families)
                            if (fam.Name == "Segoe Fluent Icons") { _symbolFont = fam.Name; break; }
                }
                return _symbolFont;
            }
        }
    }

    /// <summary>
    /// Desenha o ícone da bandeja no estilo da bateria do Windows: pilha deitada com contorno,
    /// preenchimento colorido proporcional à carga e um raio quando está carregando.
    /// </summary>
    internal static class TrayIcons
    {
        [DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr h);

        public static Icon Make(int size, DeviceKind kind, int? pct, bool charging, bool stale, bool light)
        {
            using (var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Transparent);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.Half;

                    var fg = light ? Color.FromArgb(0x1A, 0x1A, 0x1A) : Color.White;
                    if (stale) fg = Color.FromArgb(0x8C, fg);

                    // medidas proporcionais ao tamanho do ícone (16, 20, 24, 32...)
                    float stroke = Math.Max(1f, (float)Math.Round(size / 14f));
                    float nubW = Math.Max(1.5f, size / 12f);
                    float bodyW = (float)Math.Round(size * 0.76f);
                    float bodyH = (float)Math.Round(size * 0.44f);
                    float x0 = (float)Math.Round((size - bodyW - nubW) / 2f);
                    float y0 = (float)Math.Round((size - bodyH) / 2f);
                    float radius = Math.Max(1.5f, size / 10f);

                    var body = new RectangleF(x0 + stroke / 2f, y0 + stroke / 2f, bodyW - stroke, bodyH - stroke);
                    using (var pen = new Pen(fg, stroke))
                    using (var path = Round(body, radius))
                        g.DrawPath(pen, path);

                    // biquinho do lado direito
                    float nubH = (float)Math.Round(bodyH * 0.42f);
                    using (var b = new SolidBrush(fg))
                    using (var nub = Round(new RectangleF(x0 + bodyW - stroke / 2f, (size - nubH) / 2f, nubW + stroke / 2f, nubH), nubW / 2f))
                        g.FillPath(b, nub);

                    // preenchimento
                    float gap = Math.Max(1f, (float)Math.Round(size / 20f));
                    var inner = new RectangleF(x0 + stroke + gap, y0 + stroke + gap, bodyW - 2 * (stroke + gap), bodyH - 2 * (stroke + gap));
                    if (pct.HasValue && pct.Value > 0)
                    {
                        float w = Math.Max(inner.Height * 0.5f, inner.Width * Math.Min(100, pct.Value) / 100f);
                        var c = stale ? Color.FromArgb(0xA0, 0xB4, 0xB4, 0xB4) : Fill(pct.Value);
                        using (var b = new SolidBrush(c))
                        using (var fill = Round(new RectangleF(inner.X, inner.Y, w, inner.Height), Math.Max(1f, radius - stroke)))
                            g.FillPath(b, fill);
                    }

                    if (charging && !stale)
                    {
                        // raio no centro, "recortado" do desenho por um contorno transparente
                        var bolt = Bolt(size / 2f - nubW / 2f, size / 2f, size * 0.6f);
                        g.CompositingMode = CompositingMode.SourceCopy;
                        using (var cut = new Pen(Color.Transparent, Math.Max(1f, size / 16f)) { LineJoin = LineJoin.Round })
                            g.DrawPath(cut, bolt);
                        g.CompositingMode = CompositingMode.SourceOver;
                        using (var b = new SolidBrush(fg))
                            g.FillPath(b, bolt);
                        bolt.Dispose();
                    }
                }
                IntPtr h = bmp.GetHicon();
                var tmp = Icon.FromHandle(h);
                var icon = (Icon)tmp.Clone();
                tmp.Dispose();
                DestroyIcon(h);
                return icon;
            }
        }

        /// <summary>Verde claro como o da bateria do Windows; amarelo abaixo de 50%; vermelho até 20%.</summary>
        static Color Fill(int pct)
        {
            if (pct <= 20) return Color.FromArgb(0xFF, 0x6B, 0x5E);
            if (pct < 50) return Color.FromArgb(0xF5, 0xC5, 0x42);
            return Color.FromArgb(0x9F, 0xDA, 0x9F);
        }

        static GraphicsPath Round(RectangleF r, float rad)
        {
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            var p = new GraphicsPath();
            if (d <= 0.5f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        static GraphicsPath Bolt(float cx, float cy, float h)
        {
            float w = h * 0.52f;
            var pts = new[] {
                new PointF(cx + w * 0.10f, cy - h * 0.50f),
                new PointF(cx - w * 0.45f, cy + h * 0.08f),
                new PointF(cx - w * 0.02f, cy + h * 0.08f),
                new PointF(cx - w * 0.12f, cy + h * 0.50f),
                new PointF(cx + w * 0.45f, cy - h * 0.10f),
                new PointF(cx + w * 0.02f, cy - h * 0.10f),
            };
            var p = new GraphicsPath();
            p.AddPolygon(pts);
            return p;
        }
    }
}
