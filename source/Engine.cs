using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

public enum Mood { Ready, NoGame, Casting, Waiting, Reeling, Caught, NoBite, Paused, Error }

// Runs the fishing loop on its own thread and tells the window what is happening.
public class Engine {
    enum State { Off, Casting, Waiting, Reeling, Cooldown }
    const ushort ScanNav = 0x2B, ScanS = 0x1F, ScanEnter = 0x1C; // 0x2B = Roblox's default UI navigation key
    const int F6 = 0x75, F7 = 0x76, F8 = 0x77;

    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Native.POINT p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);

    public event Action<Mood, string> Changed;   // mood, extra detail
    public event Action<string> Note;            // one-line message
    public event Action QuitPressed;
    public volatile int Reels;
    public volatile bool Running;

    readonly string snapshotDir;
    readonly bool[] was = new bool[256];
    volatile bool toggle, quit;
    Thread thread;

    public Engine(string snapshotDir) { this.snapshotDir = snapshotDir; }

    public void Start() { thread = new Thread(Loop); thread.IsBackground = true; thread.Start(); }
    public void Toggle() { toggle = true; }
    public void Shutdown() { quit = true; if (thread != null) thread.Join(1000); Native.Mouse(false); }

    void Tell(Mood m, string detail) { if (Changed != null) Changed(m, detail); }

    bool Pressed(int vk) {
        bool now = (Native.GetAsyncKeyState(vk) & 0x8000) != 0;
        bool hit = now && !was[vk];
        was[vk] = now;
        return hit;
    }

    static bool GameRect(out Rectangle rect, out IntPtr hwnd) {
        rect = Rectangle.Empty;
        hwnd = Native.GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return false;
        uint pid; Native.GetWindowThreadProcessId(hwnd, out pid);
        try {
            using (Process p = Process.GetProcessById((int)pid))
                if (!string.Equals(p.ProcessName, Cfg.TargetProcess, StringComparison.OrdinalIgnoreCase)) return false;
        } catch { return false; }
        Native.RECT r; Native.POINT o = new Native.POINT();
        if (!Native.GetClientRect(hwnd, out r) || !Native.ClientToScreen(hwnd, ref o)) return false;
        rect = new Rectangle(o.X, o.Y, r.R, r.B);
        return rect.Width > 200 && rect.Height > 200;
    }

    // Brings Roblox to the front. False if it is not open.
    static bool ShowGame() {
        foreach (Process p in Process.GetProcessesByName(Cfg.TargetProcess))
            using (p) {
                IntPtr h = p.MainWindowHandle;
                if (h == IntPtr.Zero) continue;
                if (IsIconic(h)) ShowWindow(h, 9);
                SetForegroundWindow(h);
                return true;
            }
        return false;
    }

    // Clicks land wherever the cursor is, so make sure that is the game and not this app or another window.
    static void AimAtGame(Rectangle g, IntPtr hwnd) {
        Native.POINT c; Native.GetCursorPos(out c);
        if (OverGame(g, hwnd, c)) return;
        foreach (double fx in new double[] { 0.5, 0.35, 0.65, 0.2, 0.8 }) {
            Native.POINT t = new Native.POINT();
            t.X = g.X + (int)(g.Width * fx); t.Y = g.Y + (int)(g.Height * 0.45);
            if (OverGame(g, hwnd, t)) { Native.SetCursorPos(t.X, t.Y); return; }
        }
    }
    static bool OverGame(Rectangle g, IntPtr hwnd, Native.POINT p) {
        return g.Contains(p.X, p.Y) && GetAncestor(WindowFromPoint(p), 2) == hwnd;
    }

    static Bitmap Grab(Rectangle r) {
        Bitmap b = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(b)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
        return b;
    }

    public static Rectangle Strip(Rectangle g) {
        return new Rectangle(g.X + (int)(g.Width * Cfg.BarLeft), g.Y + (int)(g.Height * Cfg.BarTop),
            Math.Max(10, (int)(g.Width * (Cfg.BarRight - Cfg.BarLeft))), Math.Max(4, (int)(g.Height * (Cfg.BarBottom - Cfg.BarTop))));
    }

    static Reading Look(Rectangle game) { using (Bitmap b = Grab(Strip(game))) return Detector.Scan(b); }

    void Snapshot() {
        Rectangle g; IntPtr h;
        string msg;
        if (!GameRect(out g, out h)) msg = "Click into Roblox first, then press F7.";
        else {
            Directory.CreateDirectory(snapshotDir);
            using (Bitmap b = Grab(g)) b.Save(Path.Combine(snapshotDir, "fisch-" + DateTime.Now.ToString("HHmmss") + ".png"), ImageFormat.Png);
            msg = "Screenshot saved in the snapshots folder.";
        }
        if (Note != null) Note(msg);
    }

    void Loop() {
        try { Fish(); }
        catch (Exception ex) { Running = false; Native.Mouse(false); Tell(Mood.Error, ex.Message); }
    }

    void Fish() {
        Native.SetThreadDpiAwarenessContext(new IntPtr(-4)); // real pixels, whatever the Windows scaling
        State state = State.Off;
        Stopwatch clock = Stopwatch.StartNew();
        long entered = 0, lastShake = 0, lastFish = 0, lastFrame = 0;
        int seen = 0;
        bool navSent = false, paused = false;
        Controller ctl = new Controller();
        Pressed(F6); Pressed(F7); Pressed(F8);
        try {
            while (!quit) {
                Thread.Sleep(state == State.Off ? 20 : 5);
                if (Pressed(F8)) { Native.Mouse(false); if (QuitPressed != null) QuitPressed(); return; }
                if (Pressed(F7)) Snapshot();
                long now = clock.ElapsedMilliseconds;
                bool f6 = Pressed(F6);
                if (f6 || toggle) {
                    toggle = false;
                    Native.Mouse(false);
                    if (state != State.Off) { state = State.Off; Running = false; Tell(Mood.Ready, null); }
                    else if (!ShowGame()) Tell(Mood.NoGame, null);
                    else {
                        state = State.Cooldown; entered = now - Cfg.AfterCatchMs + 1000; paused = false;
                        Running = true; Tell(Mood.Casting, null);
                    }
                }
                if (state == State.Off) continue;

                Rectangle g; IntPtr hwnd;
                if (!GameRect(out g, out hwnd)) {
                    // Never send input to another window. The first second allows Roblox to come to the front.
                    Native.Mouse(false);
                    if (state == State.Cooldown && !paused && now - entered < Cfg.AfterCatchMs) continue;
                    if (!paused) { paused = true; Tell(Mood.Paused, null); }
                    state = State.Cooldown; entered = now;
                    continue;
                }
                if (paused) { paused = false; Tell(Mood.Casting, null); }

                switch (state) {
                    case State.Cooldown:
                        if (now - entered < Cfg.AfterCatchMs) break;
                        AimAtGame(g, hwnd);
                        Native.Mouse(true);
                        state = State.Casting; entered = now;
                        Tell(Mood.Casting, null);
                        break;

                    case State.Casting:
                        if (now - entered < Cfg.CastHoldMs) break;
                        Native.Mouse(false);
                        state = State.Waiting; entered = now; lastShake = now; navSent = false; seen = 0;
                        Tell(Mood.Waiting, null);
                        break;

                    case State.Waiting:
                        if (now - entered < 700) break;
                        Reading w = Look(g);
                        seen = (w.HasFish && w.HasBar) ? seen + 1 : 0;
                        if (seen >= 3) {
                            ctl = new Controller();
                            AimAtGame(g, hwnd);
                            state = State.Reeling; entered = now; lastFish = now; lastFrame = now;
                            Tell(Mood.Reeling, null);
                            break;
                        }
                        if (now - entered > Cfg.BiteTimeoutMs) { state = State.Cooldown; entered = now; Tell(Mood.NoBite, null); break; }
                        if (Cfg.ShakeEnabled && seen == 0 && now - lastShake >= Cfg.ShakeEveryMs) {
                            lastShake = now;
                            if (!navSent) { Native.Tap(ScanNav); navSent = true; }
                            else { if (Cfg.ShakeUseS) Native.Tap(ScanS); Native.Tap(ScanEnter); }
                        }
                        break;

                    case State.Reeling:
                        Reading r = Look(g);
                        if (r.HasFish) {
                            lastFish = now;
                            Native.Mouse(ctl.Decide(r, (now - lastFrame) / 1000.0));
                        } else if (now - lastFish > 800) {
                            Native.Mouse(false);
                            Reels = Reels + 1;
                            state = State.Cooldown; entered = now;
                            Tell(Mood.Caught, null);
                        }
                        lastFrame = now;
                        break;
                }
            }
        } finally { Native.Mouse(false); }
    }

    // Test helper: runs the detector over saved game frames and counts the ones with fish and bar.
    public static string Replay(string dir) {
        int n = 0, hits = 0; string first = "-", last = "-";
        string[] files = Directory.GetFiles(dir, "*.png"); Array.Sort(files);
        foreach (string f in files) {
            n++;
            using (Bitmap b = new Bitmap(f))
            using (Bitmap c = b.Clone(Strip(new Rectangle(0, 0, b.Width, b.Height)), PixelFormat.Format32bppArgb)) {
                Reading r = Detector.Scan(c);
                if (r.HasFish && r.HasBar) { hits++; last = Path.GetFileNameWithoutExtension(f); if (first == "-") first = last; }
            }
        }
        return hits + " of " + n + " frames, " + first + " to " + last;
    }
}
