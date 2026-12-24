using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

public static class Cfg {
    public static int CastHoldMs, BiteTimeoutMs, AfterCatchMs, ShakeEveryMs;
    public static bool ShakeEnabled, ShakeUseS, Fishing, CagesOn;
    public static int CageCount, CageMinutes;
    public static double SpotX, SpotY; // where cages go, as fractions of the game window, -1 = not set
    public static double BarLeft, BarRight, BarTop, BarBottom, Damping;
    public static int FishColor, FishTolerance, BarColor, BarTolerance, BarOffColor, BarOffTolerance;
    public static string TargetProcess;
}

// Positions are 0..1 across the reel strip.
public struct Reading { public bool HasFish, HasBar; public double Fish, BarL, BarR; }

public static class Detector {
    const double MinRows = 0.25;      // share of a column's pixels that must match
    const double MaxFishWidth = 0.08; // wider than this is scenery, not the fish marker
    const double MinBarWidth = 0.03;

    static bool Near(byte r, byte g, byte b, int c, int tol) {
        return Math.Abs(r - ((c >> 16) & 255)) <= tol && Math.Abs(g - ((c >> 8) & 255)) <= tol && Math.Abs(b - (c & 255)) <= tol;
    }

    public static Reading Scan(Bitmap bmp) {
        int w = bmp.Width, h = bmp.Height;
        BitmapData d = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        byte[] px = new byte[d.Stride * h];
        int stride = d.Stride;
        Marshal.Copy(d.Scan0, px, 0, px.Length);
        bmp.UnlockBits(d);

        int need = Math.Max(1, (int)(h * MinRows));
        int bestStart = -1, bestLen = 0, runStart = -1, lastFish = -10;
        int barMin = -1, barMax = -1;
        for (int x = 0; x < w; x++) {
            int fish = 0, bar = 0;
            for (int y = 0; y < h; y++) {
                int i = y * stride + x * 4;
                byte b = px[i], g = px[i + 1], r = px[i + 2];
                if (Near(r, g, b, Cfg.FishColor, Cfg.FishTolerance)) fish++;
                else if (Near(r, g, b, Cfg.BarColor, Cfg.BarTolerance) || Near(r, g, b, Cfg.BarOffColor, Cfg.BarOffTolerance)) bar++;
            }
            if (fish >= need) {
                if (x - lastFish > 2) runStart = x;
                lastFish = x;
                int len = x - runStart + 1;
                if (len > bestLen) { bestLen = len; bestStart = runStart; }
            }
            if (bar >= need) { if (barMin < 0) barMin = x; barMax = x; }
        }
        Reading res = new Reading();
        if (bestLen >= 2 && bestLen <= w * MaxFishWidth) { res.HasFish = true; res.Fish = (bestStart + bestLen / 2.0) / w; }
        if (barMin >= 0 && (barMax - barMin) >= w * MinBarWidth) {
            res.HasBar = true; res.BarL = barMin / (double)w; res.BarR = (barMax + 1) / (double)w;
        }
        return res;
    }
}

// Decides whether the mouse should be held. Holding pushes the bar right, releasing lets it fall left.
public class Controller {
    const double BarAccel = 1.2; // track widths per second squared, measured from a recording
    double lastErr, vel, center = 0.5, half = 0.1;
    bool primed;

    public bool Decide(Reading r, double dt) {
        if (!r.HasFish) return false;
        if (r.HasBar) { center = (r.BarL + r.BarR) / 2; half = (r.BarR - r.BarL) / 2; }
        // The bar cannot center on a fish at the very edge, so just press against that side.
        if (r.Fish <= half * 0.8) { primed = false; return false; }
        if (r.Fish >= 1 - half * 0.8) { primed = false; return true; }
        double err = r.Fish - center;
        if (!r.HasBar) { primed = false; return err > 0; }
        if (!primed) { vel = 0; primed = true; }
        else if (dt > 0) vel = 0.5 * vel + 0.5 * (err - lastErr) / dt;
        lastErr = err;
        // Braking distance: start slowing down before the bar reaches the fish.
        double brake = vel * Math.Abs(vel) / (2 * BarAccel);
        return err + Cfg.Damping * vel + brake > 0;
    }
}

public static class Native {
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] public struct MOUSEINPUT { public int dx, dy; public uint data, flags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Sequential)] public struct KEYBDINPUT { public ushort vk, scan; public uint flags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Explicit)] public struct UNION { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
    [StructLayout(LayoutKind.Sequential)] public struct INPUT { public uint type; public UNION u; }

    [DllImport("user32.dll", SetLastError = true)] public static extern uint SendInput(uint n, INPUT[] inputs, int size);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr ctx);

    static bool mouseDown;
    public static void Mouse(bool down) {
        if (down == mouseDown) return;
        INPUT[] a = new INPUT[1];
        a[0].type = 0; a[0].u.mi.flags = down ? 2u : 4u;
        SendInput(1, a, Marshal.SizeOf(typeof(INPUT)));
        mouseDown = down;
    }
    public static void Nudge(int dx) {
        INPUT[] a = new INPUT[1];
        a[0].type = 0; a[0].u.mi.flags = 1; a[0].u.mi.dx = dx;
        SendInput(1, a, Marshal.SizeOf(typeof(INPUT)));
    }
    public static void Key(ushort scan, bool up) {
        INPUT[] a = new INPUT[1];
        a[0].type = 1; a[0].u.ki.scan = scan; a[0].u.ki.flags = 8u | (up ? 2u : 0u);
        SendInput(1, a, Marshal.SizeOf(typeof(INPUT)));
    }
    // Scan codes are key positions, so these work on every keyboard layout.
    public static void Tap(ushort scan) { Key(scan, false); Thread.Sleep(20); Key(scan, true); }
}

// Offline check: draws a fake reel bar, lets the real detector and controller play it. Sends no input.
public static class SelfTest {
    static Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255); }

    static Bitmap Draw(int w, int h, double fish, double l, double r) {
        Bitmap b = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(b)) {
            g.Clear(Color.FromArgb(255, 20, 22, 28));
            bool inside = fish >= l && fish <= r;
            using (Brush br = new SolidBrush(C(inside ? Cfg.BarColor : Cfg.BarOffColor)))
                g.FillRectangle(br, (float)(l * w), 0, (float)((r - l) * w), h);
            using (Brush br = new SolidBrush(C(Cfg.FishColor)))
                g.FillRectangle(br, (float)(fish * w - 5), 0, 10, h);
        }
        return b;
    }

    public static bool Run() {
        bool ok = true;
        using (Bitmap b = Draw(762, 28, 0.4, 0.3, 0.6)) {
            Reading r = Detector.Scan(b);
            bool good = r.HasFish && r.HasBar && Math.Abs(r.Fish - 0.4) < 0.01 && Math.Abs(r.BarL - 0.3) < 0.01 && Math.Abs(r.BarR - 0.6) < 0.01;
            Console.WriteLine("Detect fish and bar:   " + (good ? "PASS" : "FAIL")); ok &= good;
        }
        using (Bitmap b = new Bitmap(762, 28, PixelFormat.Format32bppArgb)) {
            using (Graphics g = Graphics.FromImage(b)) g.Clear(C(Cfg.FishColor));
            bool good = !Detector.Scan(b).HasFish;
            Console.WriteLine("Ignore plain scenery:  " + (good ? "PASS" : "FAIL")); ok &= good;
        }
        foreach (double accel in new double[] { 1.0, 2.0, 4.0 })
            foreach (double width in new double[] { 0.2, 0.45 }) {
                double share = Play(accel, width);
                bool good = share >= 0.9; ok &= good;
                Console.WriteLine(string.Format("Reel accel {0:0.0} bar {1:0.00}: fish inside {2:P0} of the time  {3}", accel, width, share, good ? "PASS" : "FAIL"));
            }
        return ok;
    }

    // The fish glides to a new spot every 2.6 s, slowing as it arrives, as seen in a recording.
    public static double Play(double accel, double width) {
        Random rnd = new Random(7);
        Controller ctl = new Controller();
        double fish = 0.5, target = 0.5, center = 0.5, v = 0, dt = 0.02;
        bool hold = false, next = false; int inside = 0, n = 2000;
        for (int i = 0; i < n; i++) {
            if (i % 130 == 0) target = 0.05 + 0.9 * rnd.NextDouble();
            fish += (target - fish) * dt / 1.0;
            v += (hold ? accel : -accel) * dt; // acts on a decision two frames old, like real input lag
            center += v * dt;
            double half = width / 2;
            if (center < half) { center = half; v = Math.Abs(v) * 0.3; }
            if (center > 1 - half) { center = 1 - half; v = -Math.Abs(v) * 0.3; }
            if (Math.Abs(fish - center) <= half) inside++;
            hold = next;
            using (Bitmap b = Draw(776, 28, fish, center - half, center + half)) next = ctl.Decide(Detector.Scan(b), dt);
        }
        return inside / (double)n;
    }
}
