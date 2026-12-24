using System;
using System.Drawing;
using System.Drawing.Text;

// A pretend Fisch screen with an item bar and a cage preview. Sends no real input.
public class FakeSea : ISea {
    public class Halt : Exception { }
    public int Cages = 312, Water, Hand = 1, Need = 100, Limit = 999, HaltAfter = -1, Bad, Now; // Need = how long E must be held
    public bool NeedCageInHand = true, GoodSpot = true, Swallow, Ignore, ShowOne;   // Swallow = cages never return, Ignore = every third click is lost
    public double W = 1920, H = 1080; int clicks; double mx = 0.2, my = 0.2; int pendingAt = -1, pendingDelta;
    static readonly string[] Names = { "Hasty|Heaven's Rod", "Equipment|Bag", "Bestiary", "Quest Book", "Advanced|Glider", "Traveler's|Whistle", "Reinforced|Crab Cage", "Tidebreaker", "Cookie" };

    void Settle() { if (pendingAt >= 0 && Now >= pendingAt) { Cages += pendingDelta; Water -= pendingDelta; pendingAt = -1; if (Cages == 0 && Hand == 7) Hand = 0; } }
    public void Sleep(int ms) { Now += ms; Settle(); if (HaltAfter >= 0 && Now > HaltAfter) { HaltAfter = -1; throw new Halt(); } }
    public void Point(double x, double y) { mx = x; my = y; }
    public void Press(ushort scan, int holdMs) {
        Sleep(holdMs);
        if (scan >= 2 && scan <= 10) { int s = scan - 1; if (s == 7 && Cages == 0) return; Hand = Hand == s ? 0 : s; return; }
        if (scan != 0x12) { Bad++; return; }
        if (holdMs >= Need && Water > 0 && pendingAt < 0 && (!NeedCageInHand ? Hand != 7 : Hand == 7)) { if (Swallow) return; pendingAt = Now + 200; pendingDelta = 1; }
    }
    public void Click() {
        clicks++; Now += 70; Settle();
        if (Hand != 7 || !Valid) { Bad++; return; }
        if ((Ignore && clicks % 3 == 0) || Water >= Limit || pendingAt >= 0) return;
        pendingAt = Now + 200; pendingDelta = -1;
    }
    bool Valid { get { return GoodSpot && Math.Abs(mx - 0.4) < 0.05 && Math.Abs(my - 0.6) < 0.05; } }

    public Bitmap Grab() {
        Settle();
        Bitmap b = new Bitmap((int)W, (int)H);
        using (Graphics g = Graphics.FromImage(b)) using (Font f = new Font("Segoe UI", (float)(H * 0.0118), FontStyle.Bold, GraphicsUnit.Pixel)) using (Font it = new Font("Segoe UI", (float)(H * 0.0118), FontStyle.Bold | FontStyle.Italic, GraphicsUnit.Pixel)) {
            g.Clear(Color.FromArgb(84, 90, 124)); g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            if (Hand == 7) g.FillRectangle(Valid ? Brushes.LimeGreen : Brushes.Black, (float)(W * 0.37), (float)(H * 0.55), (float)(W * 0.07), (float)(H * 0.12));
            using (Brush glow = new SolidBrush(Color.FromArgb(120, 255, 110))) if (Hand == 7 && Valid) g.FillRectangle(glow, (float)(W * 0.375), (float)(H * 0.56), (float)(W * 0.06), (float)(H * 0.1));
            StringFormat mid = new StringFormat(); mid.Alignment = StringAlignment.Center; mid.LineAlignment = StringAlignment.Center;
            for (int i = 0; i < 9; i++) {
                RectangleF r = new RectangleF((float)(W * (0.29786 + i * 0.04492) + 1), (float)(H * 0.919), (float)(W * 0.04492 - 3), (float)(H * 0.078));
                using (Brush d = new SolidBrush(Color.FromArgb(30, 31, 38))) g.FillRectangle(d, r);
                if (i == 6 && Cages == 0) continue;
                if (Hand == i + 1) using (Pen p = new Pen(Color.White, 2)) g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height);
                g.DrawString(Names[i].Replace("|", "\n"), f, Brushes.White, new RectangleF(r.X - 20, r.Y, r.Width + 40, r.Height), mid);
                if (i == 6 && (Cages > 1 || ShowOne)) { StringFormat right = new StringFormat(); right.Alignment = StringAlignment.Far; g.DrawString("x" + Cages, it, Brushes.White, new RectangleF(r.X, r.Y + (float)(H * 0.002), r.Width - 1, r.Height), right); }
            }
        }
        return b;
    }
}

public static class CageTest {
    // For recorded frames: where the cage and rod are, what is in hand, green glow, and how much the number changed.
    public static string Look(string dir) {
        string[] files = System.IO.Directory.GetFiles(dir, "*.png"); Array.Sort(files); bool[,] last = null; string o = "";
        foreach (string f in files) using (Bitmap b = new Bitmap(f)) {
            Pic p = new Pic(b); Hotbar h = Hotbar.Read(p); bool[,] n = h.CageSlot > 0 ? h.Badge(p) : null;
            o += System.IO.Path.GetFileNameWithoutExtension(f) + " cage " + h.CageSlot + " rod " + h.RodSlot + " hand " + (h.CageInHand ? 1 : 0) + " green " + Hotbar.Green(p) + " change " + (last != null && n != null ? Hotbar.Changed(last, n) : 0) + "\r\n"; last = n;
        }
        return o;
    }
    // tap, hold, empty, limit, badspot, lost, swallow, halt, small, runout, runoutx1, many
    public static bool Run(string name, out string report) {
        FakeSea s = new FakeSea(); Cages c = new Cages(s); c.SpotX = 0.4; c.SpotY = 0.6; string warn = ""; c.Warn = delegate(string w) { warn += w + " "; };
        if (name == "hold") s.Need = 1400; if (name == "empty") { s.NeedCageInHand = false; s.Need = 600; }
        if (name == "limit") s.Limit = 5; if (name == "badspot") s.GoodSpot = false; if (name == "lost") s.Ignore = true;
        if (name == "swallow") s.Swallow = true; if (name == "small") { s.W = 1366; s.H = 768; }
        bool ok = true, placed, taken = false; report = ""; int want = 8;
        if (name == "runout") { s.Cages = 12; want = 10000; } // fewer cages than asked for
        if (name == "runoutx1") { s.Cages = 12; want = 10000; s.ShowOne = true; s.NeedCageInHand = false; }
        if (name == "many") { s.Cages = 400; want = 150; }
        if (name == "halt") { s.HaltAfter = 3200; try { c.Place(want); ok = false; } catch (FakeSea.Halt) { } report += "  stopped with " + c.Out + " noted, " + s.Water + " really out\r\n"; s.Sleep(400); }
        placed = c.Place(want); int max = s.Water;
        int expect = name == "limit" ? 5 : name == "badspot" ? 0 : name == "runout" ? 11 : name == "runoutx1" ? 12 : want;
        // A click made right before stopping can still land, so one extra cage is fine then.
        ok &= name == "halt" ? s.Water >= want && s.Water <= want + 1 : s.Water == expect && c.Out == expect && placed == (expect > 0);
        if (expect > 0) {
            taken = c.Collect();
            ok &= name == "swallow" ? !taken : taken && s.Water == 0 && c.Out == 0;
            if (name != "swallow") { ok &= c.Place(want) && c.Out == expect; ok &= c.Collect(); } // second round
        }
        bool rod = c.TakeRod() && s.Hand == 1; ok &= s.Bad == 0 && rod; if (!rod) report += "  rod not in hand\r\n";
        report += (ok ? "PASS  " : "FAIL  ") + name + ": placed " + max + ", left in water " + s.Water + ", wrong clicks " + s.Bad + ", " + s.Now / 1000 + "s of game time. " + warn + "\r\n";
        return ok;
    }
}
