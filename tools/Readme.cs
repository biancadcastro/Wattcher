// Gera as imagens do README usando o próprio código de desenho do Wattcher (widget e painel reais).
// Uso: Readme.exe <pasta de saída>
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Windows.Forms;
using Wattcher;

static class Readme
{
    static readonly Color Graphite = ColorTranslator.FromHtml("#14141B");
    static readonly Color Soft = ColorTranslator.FromHtml("#F4F1EA");
    static readonly Color Green = ColorTranslator.FromHtml("#6CCB5F");
    static readonly Color GreenDeep = ColorTranslator.FromHtml("#2E9E4F");
    static readonly float[,] Bars = { { 8, 16, 14, 66 }, { 25, 46, 14, 36 }, { 42, 30, 14, 52 }, { 59, 46, 14, 36 }, { 76, 16, 14, 66 } };

    static List<PanelItem> Sample()
    {
        return new List<PanelItem> {
            Item(DeviceKind.Mouse, "G502 X LIGHTSPEED", 90),
            Item(DeviceKind.Teclado, "Teclado Bluetooth", 82),
            new PanelItem { LastSeen = DateTime.Now, Reading = new DeviceReading {
                Kind = DeviceKind.Fone, Name = "AirPods Pro", Percent = 70, Left = 70, Right = 80, Case = 100, CaseCharging = true, Approximate = true } },
        };
    }

    static PanelItem Item(DeviceKind k, string name, int pct)
    {
        return new PanelItem { LastSeen = DateTime.Now, Reading = new DeviceReading { Kind = k, Name = name, Percent = pct } };
    }

    [STAThread]
    static void Main(string[] args)
    {
        string dir = args.Length > 0 ? args[0] : "readme";
        Directory.CreateDirectory(dir);
        const float S = 2f; // tudo em 2x

        var items = Sample();
        var widget = new TaskbarWidget(() => items, () => { }, p => { });

        // ---------- 1. banner ----------
        foreach (int scale in new[] { 1, 2 })
            using (var b = Banner(1280 * scale, 640 * scale)) b.Save(Path.Combine(dir, scale == 1 ? "banner.png" : "banner@2x.png"), ImageFormat.Png);

        // ---------- 2. widget na barra (recorte do lado direito) ----------
        using (var bar = Taskbar(widget, items, 470, S, false)) using (var r = Corners(bar, 8 * S)) r.Save(Path.Combine(dir, "widget-barra.png"), ImageFormat.Png);
        using (var bar = Taskbar(widget, items, 470, S, true)) using (var r = Corners(bar, 8 * S)) r.Save(Path.Combine(dir, "widget-barra-claro.png"), ImageFormat.Png);
        // aviso no tema claro também (o README troca conforme o tema do GitHub)
        using (var t = Toast(S, true)) using (var framed = Floating(t, 8 * S, 28 * S)) framed.Save(Path.Combine(dir, "aviso-claro.png"), ImageFormat.Png);

        // ---------- 3. painel ----------
        var painel = new Painel(() => items, () => { });
        using (var p = painel.RenderPreview(false, S))
        using (var framed = Floating(p, 8 * S, 28 * S))
            framed.Save(Path.Combine(dir, "painel.png"), ImageFormat.Png);
        using (var p = painel.RenderPreview(true, S))
        using (var framed = Floating(p, 8 * S, 28 * S))
            framed.Save(Path.Combine(dir, "painel-claro.png"), ImageFormat.Png);

        // ---------- 4. aviso de bateria baixa ----------
        using (var t = Toast(S, false)) using (var framed = Floating(t, 8 * S, 28 * S)) framed.Save(Path.Combine(dir, "aviso.png"), ImageFormat.Png);

        // ---------- 5. destaque: área de trabalho com barra, widget e painel ----------
        using (var hero = Hero(widget, painel, items, S)) hero.Save(Path.Combine(dir, "destaque.png"), ImageFormat.Png);

        Console.WriteLine("ok: " + Path.GetFullPath(dir));
    }

    // ================= peças =================

    /// <summary>Arredonda os cantos de uma imagem (fundo transparente fora do arredondado).</summary>
    static Bitmap Corners(Bitmap src, float radius)
    {
        var bmp = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        using (var p = Round(new RectangleF(0, 0, src.Width, src.Height), radius))
        using (var brush = new TextureBrush(src))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            g.FillPath(brush, p);
        }
        return bmp;
    }

    static GraphicsPath Round(RectangleF r, float rad)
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

    static void Symbol(Graphics g, float ox, float oy, float k, Color ink, Color accent, int alpha = 255)
    {
        for (int i = 0; i < 5; i++)
            using (var b = new SolidBrush(Color.FromArgb(alpha * (i == 4 ? accent : ink).A / 255, i == 4 ? accent : ink)))
            using (var p = Round(new RectangleF(ox + Bars[i, 0] * k, oy + Bars[i, 1] * k, Bars[i, 2] * k, Bars[i, 3] * k), 4 * k))
                g.FillPath(b, p);
    }

    static string Fam(string want, string fallback)
    {
        using (var f = new Font(want, 10f)) return f.Name == want ? want : fallback;
    }

    /// <summary>Janela "flutuando": cantos arredondados, borda fina e sombra suave, com margem transparente.</summary>
    static Bitmap Floating(Bitmap src, float radius, float margin)
    {
        int m = (int)margin;
        var bmp = new Bitmap(src.Width + 2 * m, src.Height + 2 * m, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            // sombra: várias camadas transparentes
            for (int i = 12; i >= 1; i--)
            {
                float grow = i * margin / 16f;
                var r = new RectangleF(m - grow, m - grow + margin * 0.25f, src.Width + 2 * grow, src.Height + 2 * grow);
                using (var b = new SolidBrush(Color.FromArgb(3, 0, 0, 0)))
                using (var p = Round(r, radius + grow))
                    g.FillPath(b, p);
            }
            var rect = new RectangleF(m, m, src.Width, src.Height);
            using (var p = Round(rect, radius))
            {
                g.SetClip(p);
                g.DrawImage(src, m, m, src.Width, src.Height);
                g.ResetClip();
                using (var pen = new Pen(Color.FromArgb(60, 255, 255, 255), 1f)) g.DrawPath(pen, p);
            }
        }
        return bmp;
    }

    /// <summary>Recorte da barra de tarefas do Windows 11 (lado direito), com o widget real e a bandeja.</summary>
    static Bitmap Taskbar(TaskbarWidget widget, List<PanelItem> items, int widthDip, float s, bool light)
    {
        int w = (int)(widthDip * s), h = (int)(48 * s);
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            DrawTaskbar(g, new Rectangle(0, 0, w, h), widget, items, s, light, false);
        }
        return bmp;
    }

    static void DrawTaskbar(Graphics g, Rectangle r, TaskbarWidget widget, List<PanelItem> items, float s, bool light, bool withApps)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        var bg = light ? Color.FromArgb(0xEE, 0xEE, 0xEE) : Color.FromArgb(0x20, 0x20, 0x20);
        var fg = light ? Color.FromArgb(0x1A, 0x1A, 0x1A) : Color.White;
        using (var b = new SolidBrush(bg)) g.FillRectangle(b, r);
        using (var pen = new Pen(light ? Color.FromArgb(0xD8, 0xD8, 0xD8) : Color.FromArgb(0x33, 0x33, 0x33), s)) g.DrawLine(pen, r.X, r.Y, r.Right, r.Y);

        string sym = Theme.SymbolFont;
        string text = Fam("Segoe UI Variable Small", "Segoe UI");
        float mid = r.Y + r.Height / 2f;

        // relógio
        using (var f = new Font(text, 12f * s, GraphicsUnit.Pixel))
        using (var fb = new SolidBrush(fg))
        using (var sf = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center })
        {
            float right = r.Right - 14 * s;
            g.DrawString("11:15", f, fb, new RectangleF(right - 90 * s, mid - 18 * s, 90 * s, 18 * s), sf);
            g.DrawString("02/12/2026", f, fb, new RectangleF(right - 90 * s, mid, 90 * s, 18 * s), sf);
            float x = right - 90 * s - 6 * s;

            // ícones da bandeja: Wi-Fi, volume, seta
            using (var gf = new Font(sym, 15f * s, GraphicsUnit.Pixel))
            using (var c = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                foreach (var glyph in new[] { "", "" })
                {
                    g.DrawString(glyph, gf, fb, new RectangleF(x - 30 * s, mid - 16 * s, 30 * s, 32 * s), c);
                    x -= 32 * s;
                }
                g.DrawString("", new Font(sym, 12f * s, GraphicsUnit.Pixel), fb, new RectangleF(x - 30 * s, mid - 16 * s, 30 * s, 32 * s), c);
                x -= 34 * s;
            }

            // widget real do Wattcher, encostado na bandeja
            using (var wb = widget.Draw(items, r.Height, s, light))
                g.DrawImage(wb, x - wb.Width - 6 * s, r.Y, wb.Width, wb.Height);
        }

        if (withApps)
        {
            // apps genéricos no centro (quadradinhos neutros, sem marcas)
            float size = 24 * s, gap = 16 * s;
            float total = 6 * size + 5 * gap;
            float x0 = r.X + (r.Width - total) / 2f;
            var tones = new[] { "#34343C", "#3A3A42", "#34343C", "#3A3A42", "#34343C", "#3A3A42" };
            for (int i = 0; i < 6; i++)
                using (var b = new SolidBrush(ColorTranslator.FromHtml(tones[i])))
                using (var p = Round(new RectangleF(x0 + i * (size + gap), mid - size / 2, size, size), 6 * s))
                    g.FillPath(b, p);
        }
    }

    /// <summary>Notificação do Windows 11 com o aviso de bateria baixa do Wattcher.</summary>
    static Bitmap Toast(float s, bool light)
    {
        int w = (int)(364 * s), h = (int)(112 * s);
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(light ? Color.FromArgb(0xF9, 0xF9, 0xF9) : Color.FromArgb(0x2B, 0x2B, 0x2B));
            string text = Fam("Segoe UI Variable Text", "Segoe UI");
            string semi = Fam("Segoe UI Variable Text Semibold", "Segoe UI Semibold");
            // cabeçalho: ícone do app + nome
            using (var tile = new SolidBrush(Graphite))
            using (var p = Round(new RectangleF(16 * s, 14 * s, 16 * s, 16 * s), 4 * s))
                g.FillPath(tile, p);
            Symbol(g, 16 * s + 2 * s, 14 * s + 2 * s, 12 * s / 96f, Soft, Green);
            using (var f = new Font(text, 12f * s, GraphicsUnit.Pixel))
            using (var b = new SolidBrush(light ? Color.FromArgb(0x5F, 0x5F, 0x5F) : Color.FromArgb(0xC8, 0xC8, 0xC8)))
                g.DrawString("Wattcher", f, b, 40 * s, 13 * s);
            using (var f = new Font(semi, 14f * s, GraphicsUnit.Pixel))
            using (var b = new SolidBrush(light ? Color.FromArgb(0x1A, 0x1A, 0x1A) : Color.White))
                g.DrawString("Bateria baixa", f, b, 16 * s, 42 * s);
            using (var f = new Font(text, 13f * s, GraphicsUnit.Pixel))
            using (var b = new SolidBrush(light ? Color.FromArgb(0x3A, 0x3A, 0x3A) : Color.FromArgb(0xD0, 0xD0, 0xD0)))
                g.DrawString("G502 X LIGHTSPEED está com 18%. Hora de carregar.", f, b, new RectangleF(16 * s, 64 * s, w - 32 * s, 40 * s));
        }
        return bmp;
    }

    /// <summary>Banner do GitHub: logo centralizado no grafite, barras do símbolo como fundo.</summary>
    static Bitmap Banner(int w, int h)
    {
        float s = w / 1280f;
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Graphite);

            // barras grandes e discretas saindo da base, nas laterais (o símbolo ampliado)
            float k = 7.2f * s;
            Symbol(g, -150 * s, h - 96 * k * 0.55f, k, Color.FromArgb(0x1C, 0x1C, 0x24), Color.FromArgb(0x1C, 0x1C, 0x24));
            Symbol(g, w - 96 * k + 150 * s, h - 96 * k * 0.55f, k, Color.FromArgb(0x1C, 0x1C, 0x24), Color.FromArgb(0x24, 0x3A, 0x2A));

            // logo central: símbolo + nome
            float sk = 1.9f * s; // símbolo com 182 px de altura útil em 1x
            string display = Fam("Segoe UI Variable Display Semib", "Segoe UI Semibold");
            using (var font = new Font(display, 118f * s, GraphicsUnit.Pixel))
            {
                var fmt = StringFormat.GenericTypographic;
                var ts = g.MeasureString("Wattcher", font, PointF.Empty, fmt);
                float symW = 96 * sk, gap = 30 * s;
                float total = symW + gap + ts.Width;
                float x = (w - total) / 2f, cy = h / 2f - 22 * s;
                Symbol(g, x, cy - 49 * sk, sk, Soft, Green);
                using (var b = new SolidBrush(Soft))
                    g.DrawString("Wattcher", font, b, x + symW + gap, cy - ts.Height / 2f + 4 * s, fmt);

                // linha de apoio
                string text = Fam("Segoe UI Variable Text", "Segoe UI");
                using (var f2 = new Font(text, 30f * s, GraphicsUnit.Pixel))
                using (var b2 = new SolidBrush(Color.FromArgb(0x9A, 0x9A, 0xA6)))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center })
                    g.DrawString("A bateria dos seus periféricos na barra de tarefas do Windows", f2, b2, new RectangleF(0, cy + 96 * s, w, 50 * s), sf);
            }
        }
        return bmp;
    }

    /// <summary>Imagem de destaque: área de trabalho escura, barra de tarefas com o widget e o painel aberto.</summary>
    static Bitmap Hero(TaskbarWidget widget, Painel painel, List<PanelItem> items, float s)
    {
        int w = (int)(1280 * s), h = (int)(720 * s);
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            // papel de parede: grafite com um brilho verde bem suave no canto
            using (var bg = new LinearGradientBrush(new Rectangle(0, 0, w, h), ColorTranslator.FromHtml("#101016"), ColorTranslator.FromHtml("#1A2A22"), 35f))
                g.FillRectangle(bg, 0, 0, w, h);
            float k = 5.2f * s;
            Symbol(g, 70 * s, h - 48 * s - 96 * k * 0.86f, k, Color.FromArgb(10, 255, 255, 255), Color.FromArgb(26, 0x6C, 0xCB, 0x5F));

            int barH = (int)(48 * s);
            var barRect = new Rectangle(0, h - barH, w, barH);
            DrawTaskbar(g, barRect, widget, items, s, false, true);

            using (var p = painel.RenderPreview(false, s))
            using (var framed = Floating(p, 8 * s, 28 * s))
                g.DrawImage(framed, w - framed.Width - 150 * s, h - barH - framed.Height + 4 * s, framed.Width, framed.Height);
        }
        return bmp;
    }
}

