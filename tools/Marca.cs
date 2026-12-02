// Gera os arquivos da marca Wattcher (símbolo "barras de carga") a partir de uma geometria só:
// SVGs (símbolo, logo, ícone), PNGs, .ico do app e as imagens do pacote MSIX da Microsoft Store.
// Uso: Marca.exe <pasta de saída>
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text;

static class Marca
{
    // ---------- cores ----------
    const string Graphite = "#14141B", Soft = "#F4F1EA", Green = "#6CCB5F", GreenDeep = "#2E9E4F";

    // ---------- símbolo: 5 barras num quadro de 96 x 96 ----------
    // x, y, largura, altura (a última é a carga)
    static readonly float[,] Bars = {
        { 8, 16, 14, 66 }, { 25, 46, 14, 36 }, { 42, 30, 14, 52 }, { 59, 46, 14, 36 }, { 76, 16, 14, 66 },
    };
    const float BarRadius = 4f;

    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static string F(float v) { return Math.Round(v, 2).ToString(Inv); }

    static void Main(string[] args)
    {
        string outDir = args.Length > 0 ? args[0] : "brand";
        string svgDir = Path.Combine(outDir, "svg"), pngDir = Path.Combine(outDir, "png"), storeDir = Path.Combine(outDir, "store");
        Directory.CreateDirectory(svgDir); Directory.CreateDirectory(pngDir); Directory.CreateDirectory(storeDir);

        // ----- SVG: símbolo -----
        File.WriteAllText(Path.Combine(svgDir, "wattcher-simbolo.svg"), SymbolSvg(Soft, Green));
        File.WriteAllText(Path.Combine(svgDir, "wattcher-simbolo-claro.svg"), SymbolSvg(Graphite, GreenDeep));
        File.WriteAllText(Path.Combine(svgDir, "wattcher-simbolo-branco.svg"), SymbolSvg("#FFFFFF", "#FFFFFF"));
        File.WriteAllText(Path.Combine(svgDir, "wattcher-simbolo-preto.svg"), SymbolSvg("#000000", "#000000"));

        // ----- SVG: logo horizontal (nome convertido em contorno) -----
        var word = WordmarkPath();
        File.WriteAllText(Path.Combine(svgDir, "wattcher-logo.svg"), LogoSvg(word, Soft, Green, Soft));
        File.WriteAllText(Path.Combine(svgDir, "wattcher-logo-claro.svg"), LogoSvg(word, Graphite, GreenDeep, Graphite));
        File.WriteAllText(Path.Combine(svgDir, "wattcher-logo-branco.svg"), LogoSvg(word, "#FFFFFF", "#FFFFFF", "#FFFFFF"));
        File.WriteAllText(Path.Combine(svgDir, "wattcher-logo-preto.svg"), LogoSvg(word, "#000000", "#000000", "#000000"));

        // ----- SVG: ícone (quadro grafite arredondado) -----
        File.WriteAllText(Path.Combine(svgDir, "wattcher-icone.svg"), IconSvg());

        // ----- PNG: ícone em vários tamanhos + .ico -----
        int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 96, 128, 256, 512 };
        var icoImages = new List<KeyValuePair<int, byte[]>>();
        foreach (int s in sizes)
        {
            using (var bmp = RenderIcon(s, s, true))
            {
                string path = Path.Combine(pngDir, "wattcher-icone-" + s + ".png");
                bmp.Save(path, ImageFormat.Png);
                if (s == 16 || s == 20 || s == 24 || s == 32 || s == 40 || s == 48 || s == 64 || s == 256)
                    icoImages.Add(new KeyValuePair<int, byte[]>(s, File.ReadAllBytes(path)));
            }
        }
        WriteIco(Path.Combine(outDir, "wattcher.ico"), icoImages);

        // símbolo solto (sem quadro), transparente, para o README
        foreach (int s in new[] { 128, 256, 512 })
            using (var bmp = RenderSymbolOnly(s, Soft, Green)) bmp.Save(Path.Combine(pngDir, "wattcher-simbolo-" + s + ".png"), ImageFormat.Png);

        // logos em PNG (para quem não usa SVG)
        using (var bmp = RenderLogo(word, 1200, Soft, Green, Soft)) bmp.Save(Path.Combine(pngDir, "wattcher-logo-1200.png"), ImageFormat.Png);
        using (var bmp = RenderLogo(word, 1200, Graphite, GreenDeep, Graphite)) bmp.Save(Path.Combine(pngDir, "wattcher-logo-claro-1200.png"), ImageFormat.Png);

        // ----- Microsoft Store (MSIX) -----
        // nome base -> (largura, altura) em escala 100%; geramos 100% e 200%
        var tiles = new[] {
            new { Name = "Square44x44Logo",   W = 44,  H = 44  },
            new { Name = "Square71x71Logo",   W = 71,  H = 71  },
            new { Name = "Square150x150Logo", W = 150, H = 150 },
            new { Name = "Square310x310Logo", W = 310, H = 310 },
            new { Name = "Wide310x150Logo",   W = 310, H = 150 },
            new { Name = "StoreLogo",         W = 50,  H = 50  },
            new { Name = "SplashScreen",      W = 620, H = 300 },
        };
        foreach (var t in tiles)
            foreach (int scale in new[] { 100, 125, 150, 200, 400 })
            {
                if (t.Name == "SplashScreen" && scale > 200) continue;
                int w = (int)Math.Round(t.W * scale / 100.0), h = (int)Math.Round(t.H * scale / 100.0);
                using (var bmp = RenderTile(w, h, t.Name))
                    bmp.Save(Path.Combine(storeDir, t.Name + ".scale-" + scale + ".png"), ImageFormat.Png);
            }
        // ícone da barra de tarefas / Iniciar em tamanhos exatos (sem placa e com placa)
        foreach (int s in new[] { 16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 256 })
        {
            using (var bmp = RenderIcon(s, s, true)) bmp.Save(Path.Combine(storeDir, "Square44x44Logo.targetsize-" + s + ".png"), ImageFormat.Png);
            using (var bmp = RenderIcon(s, s, true)) bmp.Save(Path.Combine(storeDir, "Square44x44Logo.targetsize-" + s + "_altform-unplated.png"), ImageFormat.Png);
            using (var bmp = RenderIcon(s, s, true)) bmp.Save(Path.Combine(storeDir, "Square44x44Logo.targetsize-" + s + "_altform-lightunplated.png"), ImageFormat.Png);
        }
        // logo da listagem da Store (300 x 300, 1:1)
        using (var bmp = RenderIcon(300, 300, true)) bmp.Save(Path.Combine(storeDir, "StoreListing-300x300.png"), ImageFormat.Png);

        Console.WriteLine("ok: " + Path.GetFullPath(outDir));
    }

    // ================= SVG =================

    static string BarsSvg(string ink, string accent, float ox = 0, float oy = 0, float k = 1)
    {
        var sb = new StringBuilder();
        int n = Bars.GetLength(0);
        for (int i = 0; i < n; i++)
        {
            string fill = i == n - 1 ? accent : ink;
            sb.AppendFormat(Inv, "<rect x=\"{0}\" y=\"{1}\" width=\"{2}\" height=\"{3}\" rx=\"{4}\" fill=\"{5}\"/>",
                F(ox + Bars[i, 0] * k), F(oy + Bars[i, 1] * k), F(Bars[i, 2] * k), F(Bars[i, 3] * k), F(BarRadius * k), fill);
        }
        return sb.ToString();
    }

    static string SymbolSvg(string ink, string accent)
    {
        return "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 96 96\" width=\"96\" height=\"96\">" + BarsSvg(ink, accent) + "</svg>\n";
    }

    static string IconSvg()
    {
        // quadro 256 com raio de 56, símbolo ocupando ~62%
        float k = 160f / 96f, off = (256 - 96 * k) / 2f;
        return "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 256 256\" width=\"256\" height=\"256\">" +
               "<rect width=\"256\" height=\"256\" rx=\"56\" fill=\"" + Graphite + "\"/>" +
               BarsSvg(Soft, Green, off, off + 2, k) + "</svg>\n";
    }

    // Nome "Wattcher" como contorno, com a altura das maiúsculas igual à barra mais alta.
    sealed class Word { public GraphicsPath Path; public RectangleF Bounds; }

    static Word WordmarkPath()
    {
        string family = "Segoe UI Variable Display Semib";
        using (var test = new Font(family, 10f)) if (test.Name != family) family = "Segoe UI Semibold";
        var p = new GraphicsPath();
        using (var ff = new FontFamily(family))
            p.AddString("Wattcher", ff, (int)FontStyle.Regular, 100f, new PointF(0, 0), StringFormat.GenericTypographic);
        var b = p.GetBounds();
        // altura do "W" (maiúscula) = 50 (cerca de 75% da barra alta), centralizado nas barras
        float capH = CapHeight(family);
        float k = 50f / capH;
        var m = new Matrix();
        m.Scale(k, k, MatrixOrder.Append);
        p.Transform(m);
        b = p.GetBounds();
        var m2 = new Matrix();
        m2.Translate(-b.X, 24 - CapTop(family) * k, MatrixOrder.Append);
        p.Transform(m2);
        return new Word { Path = p, Bounds = p.GetBounds() };
    }

    static float CapHeight(string family)
    {
        using (var p = new GraphicsPath())
        using (var ff = new FontFamily(family))
        {
            p.AddString("W", ff, (int)FontStyle.Regular, 100f, new PointF(0, 0), StringFormat.GenericTypographic);
            return p.GetBounds().Height;
        }
    }

    static float CapTop(string family)
    {
        using (var p = new GraphicsPath())
        using (var ff = new FontFamily(family))
        {
            p.AddString("W", ff, (int)FontStyle.Regular, 100f, new PointF(0, 0), StringFormat.GenericTypographic);
            return p.GetBounds().Y;
        }
    }

    static string PathToSvg(GraphicsPath p, float dx)
    {
        var pts = p.PathPoints; var types = p.PathTypes;
        var sb = new StringBuilder();
        for (int i = 0; i < pts.Length; i++)
        {
            int t = types[i] & 0x7;
            float x = pts[i].X + dx, y = pts[i].Y;
            if (t == 0) sb.Append("M").Append(F(x)).Append(' ').Append(F(y));
            else if (t == 1) sb.Append("L").Append(F(x)).Append(' ').Append(F(y));
            else if (t == 3)
            {
                sb.Append("C").Append(F(x)).Append(' ').Append(F(y));
                for (int j = 1; j <= 2 && i + j < pts.Length; j++)
                    sb.Append(' ').Append(F(pts[i + j].X + dx)).Append(' ').Append(F(pts[i + j].Y));
                i += 2;
                t = types[i];
                if ((t & 0x80) != 0) sb.Append("Z");
                continue;
            }
            if ((types[i] & 0x80) != 0) sb.Append("Z");
        }
        return sb.ToString();
    }

    const float Gap = 18f; // espaço entre símbolo e nome (em unidades do quadro 96)

    static string LogoSvg(Word w, string ink, string accent, string text)
    {
        float textX = 96 + Gap;
        float width = textX + w.Bounds.Right + 4;
        return "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 " + F(width) + " 96\" width=\"" + F(width * 2) + "\" height=\"192\">" +
               BarsSvg(ink, accent) +
               "<path fill=\"" + text + "\" d=\"" + PathToSvg(w.Path, textX) + "\"/></svg>\n";
    }

    // ================= raster =================

    static Color C(string hex) { return ColorTranslator.FromHtml(hex); }

    static GraphicsPath Round(RectangleF r, float rad)
    {
        float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
        var p = new GraphicsPath();
        if (d < 0.5f) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    /// <summary>Barras ajustadas à grade de pixels (nítidas em 16/24 px).</summary>
    static void DrawBars(Graphics g, float ox, float oy, float k, Color ink, Color accent, bool snap)
    {
        int n = Bars.GetLength(0);
        for (int i = 0; i < n; i++)
        {
            float x0 = ox + Bars[i, 0] * k, y0 = oy + Bars[i, 1] * k;
            float x1 = x0 + Bars[i, 2] * k, y1 = y0 + Bars[i, 3] * k;
            if (snap) { x0 = (float)Math.Round(x0); y0 = (float)Math.Round(y0); x1 = (float)Math.Round(x1); y1 = (float)Math.Round(y1); if (x1 - x0 < 1) x1 = x0 + 1; }
            var r = new RectangleF(x0, y0, x1 - x0, y1 - y0);
            using (var b = new SolidBrush(i == n - 1 ? accent : ink))
            using (var p = Round(r, snap && k < 0.4f ? 0 : BarRadius * k))
                g.FillPath(b, p);
        }
    }

    static Bitmap RenderIcon(int w, int h, bool plate)
    {
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            float s = Math.Min(w, h);
            if (plate)
                using (var b = new SolidBrush(C(Graphite)))
                using (var p = Round(new RectangleF(0, 0, w, h), s * 56f / 256f))
                    g.FillPath(b, p);
            // em ícones pequenos, o símbolo ocupa mais o quadro para continuar legível
            float frac = s <= 24 ? 0.86f : s <= 48 ? 0.74f : 0.625f;
            float k = s * frac / 96f;
            float ox = (w - 96 * k) / 2f, oy = (h - 96 * k) / 2f + (s <= 24 ? 0 : k * 1f);
            DrawBars(g, ox, oy, k, C(Soft), C(Green), s <= 32);
        }
        return bmp;
    }

    static Bitmap RenderSymbolOnly(int s, string ink, string accent)
    {
        var bmp = new Bitmap(s, s, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            DrawBars(g, 0, 0, s / 96f, C(ink), C(accent), false);
        }
        return bmp;
    }

    static Bitmap RenderLogo(Word w, int width, string ink, string accent, string text)
    {
        float textX = 96 + Gap;
        float vbW = textX + w.Bounds.Right + 4;
        float k = width / vbW;
        int height = (int)Math.Ceiling(96 * k);
        var bmp = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            DrawBars(g, 0, 0, k, C(ink), C(accent), false);
            using (var p = (GraphicsPath)w.Path.Clone())
            using (var b = new SolidBrush(C(text)))
            {
                var m = new Matrix();
                m.Translate(textX, 0, MatrixOrder.Append);
                m.Scale(k, k, MatrixOrder.Append);
                p.Transform(m);
                g.FillPath(b, p);
            }
        }
        return bmp;
    }

    /// <summary>Tiles da Store: fundo grafite, símbolo centralizado (largos e splash também levam o nome).</summary>
    static Bitmap RenderTile(int w, int h, string name)
    {
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            bool square = w == h;
            if (name == "Square44x44Logo" || name == "StoreLogo")
            {
                g.Clear(Color.Transparent);
                using (var icon = RenderIcon(w, h, true)) g.DrawImage(icon, 0, 0, w, h);
                return bmp;
            }
            g.Clear(C(Graphite));
            if (square)
            {
                float k = Math.Min(w, h) * 0.5f / 96f;
                DrawBars(g, (w - 96 * k) / 2f, (h - 96 * k) / 2f, k, C(Soft), C(Green), w < 100);
            }
            else
            {
                // largo / splash: logo com o nome, centralizado, ocupando ~60% da largura
                var word = WordmarkPath();
                using (var logo = RenderLogo(word, (int)(w * 0.6f), Soft, Green, Soft))
                    g.DrawImage(logo, (w - logo.Width) / 2f, (h - logo.Height) / 2f, logo.Width, logo.Height);
            }
        }
        return bmp;
    }

    // .ico com imagens PNG dentro (Windows Vista em diante)
    static void WriteIco(string path, List<KeyValuePair<int, byte[]>> images)
    {
        using (var fs = File.Create(path))
        using (var w = new BinaryWriter(fs))
        {
            w.Write((short)0); w.Write((short)1); w.Write((short)images.Count);
            int offset = 6 + 16 * images.Count;
            foreach (var img in images)
            {
                w.Write((byte)(img.Key >= 256 ? 0 : img.Key));
                w.Write((byte)(img.Key >= 256 ? 0 : img.Key));
                w.Write((byte)0); w.Write((byte)0);
                w.Write((short)1); w.Write((short)32);
                w.Write(img.Value.Length); w.Write(offset);
                offset += img.Value.Length;
            }
            foreach (var img in images) w.Write(img.Value);
        }
    }
}
