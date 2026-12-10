// Generator app.ico z projektu icon.svg (rysowanie 1:1 w GDI+ – w systemie nie ma renderera SVG).
// Po zmianie icon.svg trzeba ręcznie przenieść zmiany tutaj.
// Kompilacja i uruchomienie (z katalogu głównego projektu):
//   %WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /out:obj\MakeIcon.exe /r:System.Drawing.dll tools\MakeIcon.cs
//   obj\MakeIcon.exe app.ico [katalog_podgladow_png]
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

static class MakeIcon
{
    static readonly int[] Sizes = { 16, 20, 24, 32, 40, 48, 64, 128, 256 };
    const int Master = 1024;

    static Color Hex(string h)
    {
        return Color.FromArgb(Convert.ToInt32(h.Substring(1, 2), 16), Convert.ToInt32(h.Substring(3, 2), 16), Convert.ToInt32(h.Substring(5, 2), 16));
    }

    static GraphicsPath RoundRect(float x, float y, float w, float h, float r)
    {
        GraphicsPath p = new GraphicsPath();
        float d = r * 2;
        p.AddArc(x, y, d, d, 180, 90);
        p.AddArc(x + w - d, y, d, d, 270, 90);
        p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        p.AddArc(x, y + h - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    static PointF[] Pts(params float[] xy)
    {
        PointF[] r = new PointF[xy.Length / 2];
        for (int i = 0; i < r.Length; i++) r[i] = new PointF(xy[i * 2], xy[i * 2 + 1]);
        return r;
    }

    /// <summary>Rysuje icon.svg (viewBox 0 0 256 256).</summary>
    static void Draw(Graphics g)
    {
        // tło
        using (GraphicsPath p = RoundRect(12, 12, 232, 232, 52))
        using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(12, 11.5f, 232, 233), Hex("#2A3342"), Hex("#121821"), LinearGradientMode.Vertical))
            g.FillPath(b, p);
        // monitor
        using (GraphicsPath p = RoundRect(34, 44, 188, 128, 18))
        using (SolidBrush b = new SolidBrush(Hex("#EEF2F7")))
            g.FillPath(b, p);
        using (GraphicsPath p = RoundRect(46, 56, 164, 104, 9))
        using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(45.5f, 55.5f, 165, 105), Hex("#3B8CFF"), Hex("#19D3B8"), LinearGradientMode.ForwardDiagonal))
            g.FillPath(b, p);
        // play
        PointF[] tri = Pts(114, 84, 114, 132, 154, 108);
        g.FillPolygon(Brushes.White, tri);
        using (Pen pen = new Pen(Color.White, 6))
        {
            pen.LineJoin = LineJoin.Round;
            g.DrawPolygon(pen, tri);
        }
        // kropka "na żywo"
        g.FillEllipse(Brushes.White, 192 - 11, 76 - 11, 22, 22);
        using (SolidBrush b = new SolidBrush(Hex("#FF4757")))
            g.FillEllipse(b, 192 - 7.5f, 76 - 7.5f, 15, 15);
        // wtyczka HDMI jako podstawka
        using (SolidBrush b = new SolidBrush(Hex("#EEF2F7")))
        {
            g.FillPolygon(b, Pts(76, 182, 180, 182, 180, 198, 166, 214, 90, 214, 76, 198));
            g.FillRectangle(b, 120, 172, 16, 10);
        }
        using (SolidBrush b = new SolidBrush(Hex("#121821")))
            g.FillPolygon(b, Pts(90, 190, 166, 190, 166, 197, 159, 205, 97, 205, 90, 197));
    }

    static Bitmap Render(Bitmap master, int size)
    {
        Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            g.CompositingMode = CompositingMode.SourceCopy;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            using (ImageAttributes ia = new ImageAttributes())
            {
                ia.SetWrapMode(WrapMode.TileFlipXY); // bez ciemnych krawędzi przy skalowaniu
                g.DrawImage(master, new Rectangle(0, 0, size, size), 0, 0, master.Width, master.Height, GraphicsUnit.Pixel, ia);
            }
        }
        return bmp;
    }

    /// <summary>Wpis ICO w formacie BMP (32 bpp BGRA + maska AND) – najlepsza zgodność dla małych rozmiarów.</summary>
    static byte[] BmpEntry(Bitmap bmp)
    {
        int w = bmp.Width, h = bmp.Height;
        int maskStride = ((w + 31) / 32) * 4;
        MemoryStream ms = new MemoryStream();
        BinaryWriter bw = new BinaryWriter(ms);
        bw.Write(40); bw.Write(w); bw.Write(h * 2); bw.Write((short)1); bw.Write((short)32);
        bw.Write(0); bw.Write(w * h * 4 + maskStride * h); bw.Write(0); bw.Write(0); bw.Write(0); bw.Write(0);
        for (int y = h - 1; y >= 0; y--)
            for (int x = 0; x < w; x++)
            {
                Color c = bmp.GetPixel(x, y);
                bw.Write(c.B); bw.Write(c.G); bw.Write(c.R); bw.Write(c.A);
            }
        for (int y = h - 1; y >= 0; y--)
        {
            byte[] row = new byte[maskStride];
            for (int x = 0; x < w; x++)
                if (bmp.GetPixel(x, y).A == 0) row[x / 8] |= (byte)(0x80 >> (x % 8));
            bw.Write(row);
        }
        return ms.ToArray();
    }

    static byte[] PngEntry(Bitmap bmp)
    {
        using (MemoryStream ms = new MemoryStream())
        {
            bmp.Save(ms, ImageFormat.Png);
            return ms.ToArray();
        }
    }

    static void Main(string[] args)
    {
        string outIco = args.Length > 0 ? args[0] : "app.ico";
        string previewDir = args.Length > 1 ? args[1] : null;

        Bitmap master = new Bitmap(Master, Master, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(master))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.ScaleTransform(Master / 256f, Master / 256f);
            Draw(g);
        }

        List<byte[]> data = new List<byte[]>();
        foreach (int s in Sizes)
        {
            using (Bitmap b = Render(master, s))
            {
                data.Add(s >= 256 ? PngEntry(b) : BmpEntry(b));
                if (previewDir != null) b.Save(Path.Combine(previewDir, "icon_" + s + ".png"), ImageFormat.Png);
            }
        }

        using (BinaryWriter w = new BinaryWriter(File.Create(outIco)))
        {
            w.Write((short)0); w.Write((short)1); w.Write((short)Sizes.Length);
            int offset = 6 + 16 * Sizes.Length;
            for (int i = 0; i < Sizes.Length; i++)
            {
                int s = Sizes[i];
                w.Write((byte)(s >= 256 ? 0 : s)); w.Write((byte)(s >= 256 ? 0 : s));
                w.Write((byte)0); w.Write((byte)0);
                w.Write((short)1); w.Write((short)32);
                w.Write(data[i].Length); w.Write(offset);
                offset += data[i].Length;
            }
            foreach (byte[] d in data) w.Write(d);
        }
        Console.WriteLine("Zapisano " + outIco + " (" + string.Join(", ", Array.ConvertAll(Sizes, x => x.ToString())) + ")");
    }
}
