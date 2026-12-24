using System;
using System.Collections.Generic;
using System.Drawing;
using Windows.Media.Ocr;

// Reads the row of item slots at the bottom of the screen: where the crab cages and the rod are, and which is in hand.
public class Hotbar {
    const double Pitch = 0.04492, Top = 0.919, Bottom = 0.997; // measured from a recording, as fractions of the window
    public int CageSlot, RodSlot, Slots;   // 0 = not found
    public bool CageInHand;

    public static Hotbar Read(Pic p) {
        Hotbar h = new Hotbar();
        Rectangle area = Rectangle.FromLTRB((int)(p.W * 0.29), (int)(p.H * 0.915), (int)(p.W * 0.71), p.H);
        double min = 1; List<double> cage = new List<double>(), rod = new List<double>();
        foreach (OcrLine l in p.Crop(area).Double().Read()) foreach (OcrWord w in l.Words) {
            double left = (area.X + w.BoundingRect.X / 2) / p.W, mid = left + w.BoundingRect.Width / 4 / p.W;
            string t = w.Text.ToLowerInvariant();
            if (t.Length > 2 && left < min) min = left;
            if (Text.Distance(t, "crab") <= 1) cage.Add(mid);
            if (Text.Distance(t, "rod") <= (t.Length == 3 ? 1 : 0)) rod.Add(mid);
        }
        if (min == 1) return h;
        // The row is centered, so the first name shows how many slots there are.
        h.Slots = Math.Max(1, Math.Min(9, (int)Math.Ceiling((0.5 - min) / (Pitch / 2))));
        double start = 0.5 - h.Slots * Pitch / 2;
        if (cage.Count > 0) h.CageSlot = Slot(cage[0], start, h.Slots);
        if (rod.Count > 0) h.RodSlot = Slot(rod[0], start, h.Slots);
        if (h.CageSlot == 0) return h;
        Rectangle box = Box(p, start, h.CageSlot);
        h.CageInHand = Border(p, box);
        return h;
    }
    public bool InHand(Pic p, int slot) { return Slots > 0 && Border(p, Box(p, 0.5 - Slots * Pitch / 2, slot)); }
    static Rectangle Box(Pic p, double start, int slot) {
        return Rectangle.FromLTRB((int)((start + (slot - 1) * Pitch) * p.W), (int)(p.H * Top), (int)((start + slot * Pitch) * p.W), (int)(p.H * Bottom));
    }
    static int Slot(double x, double start, int slots) { int i = (int)Math.Floor((x - start) / Pitch) + 1; return i >= 1 && i <= slots ? i : 0; }

    // The slot in hand has a white frame.
    static bool Border(Pic p, Rectangle b) {
        int best = 0, y0 = b.Top + b.Height / 4, y1 = b.Bottom - b.Height / 4;
        for (int x = b.Left - b.Width / 12; x < b.Left + b.Width / 8; x++) {
            int n = 0;
            for (int y = y0; y < y1; y++) if (p.In(x, y) && p.R(x, y) > 170 && p.G(x, y) > 170 && p.B(x, y) > 170) n++;
            best = Math.Max(best, n);
        }
        return best > (y1 - y0) * 0.8;
    }
    // The lettering of the "x2994" in the corner of the cage's slot. It is compared, not read: any change after a click
    // or key press means the number changed. That is far more dependable than reading such small digits.
    public bool[,] Badge(Pic p) {
        Rectangle b = Box(p, 0.5 - Slots * Pitch / 2, CageSlot);
        Rectangle r = Rectangle.FromLTRB(b.Left + b.Width / 4, b.Top + 3, b.Right - 3, b.Top + (int)(b.Height * 0.27));
        bool[,] m = new bool[r.Width, r.Height];
        for (int x = 0; x < r.Width; x++) for (int y = 0; y < r.Height; y++) m[x, y] = p.R(r.X + x, r.Y + y) > 150 && p.G(r.X + x, r.Y + y) > 150 && p.B(r.X + x, r.Y + y) > 150;
        return m;
    }
    // A single item has no number on its slot.
    public static bool Blank(bool[,] a) { int ink = 0; foreach (bool x in a) if (x) ink++; return ink < 6; }
    // Share of the lettering that differs, in percent.
    public static int Changed(bool[,] a, bool[,] b) {
        int ink = 0, diff = 0;
        for (int x = 0; x < a.GetLength(0) && x < b.GetLength(0); x++) for (int y = 0; y < a.GetLength(1) && y < b.GetLength(1); y++) { if (a[x, y] || b[x, y]) ink++; if (a[x, y] != b[x, y]) diff++; }
        return ink == 0 ? 0 : diff * 100 / ink;
    }
    // How much of the middle of the screen glows green, in 1/10000. The cage glows green where it can be placed.
    public static int Green(Pic p) {
        int n = 0, all = 0;
        for (int y = (int)(p.H * 0.2); y < p.H * 0.85; y += 3) for (int x = (int)(p.W * 0.15); x < p.W * 0.85; x += 3) {
            all++; int g = p.G(x, y);
            if (g > 190 && g - p.R(x, y) > 55 && g - p.B(x, y) > 55) n++;
        }
        return (int)(n * 10000L / all);
    }
}
