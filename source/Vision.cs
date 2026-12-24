using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using System.Text;
using System.Text.RegularExpressions;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Foundation;
using Windows.Storage.Streams;

// A picture as raw pixels, for fast color checks.
public class Pic {
    public readonly int W, H; readonly byte[] px; // BGRA
    public Pic(Bitmap b) {
        W = b.Width; H = b.Height; px = new byte[W * H * 4];
        BitmapData d = b.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        for (int y = 0; y < H; y++) Marshal.Copy(new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), px, y * W * 4, W * 4);
        b.UnlockBits(d);
    }
    Pic(int w, int h) { W = w; H = h; px = new byte[w * h * 4]; }
    public int R(int x, int y) { return px[(y * W + x) * 4 + 2]; }
    public int G(int x, int y) { return px[(y * W + x) * 4 + 1]; }
    public int B(int x, int y) { return px[(y * W + x) * 4]; }
    public bool In(int x, int y) { return x >= 0 && y >= 0 && x < W && y < H; }

    public Pic Crop(Rectangle r) {
        r.Intersect(new Rectangle(0, 0, W, H));
        Pic p = new Pic(Math.Max(1, r.Width), Math.Max(1, r.Height));
        for (int y = 0; y < r.Height; y++) System.Buffer.BlockCopy(px, ((y + r.Y) * W + r.X) * 4, p.px, y * p.W * 4, r.Width * 4);
        return p;
    }
    public Pic Double() {
        Pic p = new Pic(W * 2, H * 2);
        for (int y = 0; y < p.H; y++) for (int x = 0; x < p.W; x++) for (int c = 0; c < 4; c++) {
            int x0 = x / 2, y0 = y / 2, x1 = Math.Min(W - 1, x0 + (x & 1)), y1 = Math.Min(H - 1, y0 + (y & 1));
            p.px[(y * p.W + x) * 4 + c] = (byte)((px[(y0 * W + x0) * 4 + c] + px[(y0 * W + x1) * 4 + c] + px[(y1 * W + x0) * 4 + c] + px[(y1 * W + x1) * 4 + c]) / 4);
        }
        return p;
    }
    // Black text on white, enlarged, with a border: what the text reader handles best.
    public static Pic FromMask(bool[,] m, int x0, int x1, int scale) {
        int h = m.GetLength(1), pad = 12 * scale;
        Pic p = new Pic((x1 - x0) * scale + pad * 2, h * scale + pad * 2);
        for (int i = 0; i < p.px.Length; i++) p.px[i] = 255;
        for (int y = 0; y < h * scale; y++) for (int x = 0; x < (x1 - x0) * scale; x++)
            if (m[x0 + x / scale, y / scale]) { int i = ((y + pad) * p.W + x + pad) * 4; p.px[i] = p.px[i + 1] = p.px[i + 2] = 0; }
        return p;
    }
    // Dark text on white from brightness values, with a border.
    public static Pic FromGray(byte[,] v) {
        int w = v.GetLength(0), h = v.GetLength(1), pad = 12; Pic p = new Pic(w + pad * 2, h + pad * 2);
        for (int i = 0; i < p.px.Length; i++) p.px[i] = 255;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { int i = ((y + pad) * p.W + x + pad) * 4; p.px[i] = p.px[i + 1] = p.px[i + 2] = (byte)(255 - v[x, y]); }
        return p;
    }
    public List<OcrLine> Read() {
        List<OcrLine> res = new List<OcrLine>();
        if (W < 40 || H < 40) return res;
        using (DataWriter w = new DataWriter())
        using (SoftwareBitmap s = new SoftwareBitmap(BitmapPixelFormat.Bgra8, W, H, BitmapAlphaMode.Premultiplied)) {
            w.WriteBytes(px); s.CopyFromBuffer(w.DetachBuffer());
            IAsyncOperation<OcrResult> job = Ocr.Engine.RecognizeAsync(s);
            while (job.Status == AsyncStatus.Started) Thread.Sleep(1);
            OcrResult r = job.GetResults();
            res.AddRange(r.Lines);
        }
        return res;
    }
}

public static class Ocr {
    static OcrEngine engine;
    public static OcrEngine Engine {
        get {
            if (engine == null) engine = OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("en-US")) ?? OcrEngine.TryCreateFromUserProfileLanguages();
            if (engine == null) throw new Exception("Windows has no text reader installed. Add English in Windows language settings.");
            return engine;
        }
    }
}

public static class Text {
    public static int Distance(string a, string b) {
        int[] d = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) d[j] = j;
        for (int i = 1; i <= a.Length; i++) {
            int prev = d[0]; d[0] = i;
            for (int j = 1; j <= b.Length; j++) { int t = d[j]; d[j] = Math.Min(Math.Min(d[j] + 1, d[j - 1] + 1), prev + (a[i - 1] == b[j - 1] ? 0 : 1)); prev = t; }
        }
        return d[b.Length];
    }
}
