using System;
using System.Drawing;

// The game as the cage helper sees it. The app uses the real screen, mouse and keys; the tests use a pretend one.
public interface ISea {
    Bitmap Grab();
    void Press(ushort scan, int holdMs);
    void Point(double fx, double fy);  // mouse position as fractions of the game window
    void Click();
    void Sleep(int ms);                // throws when the user stops the app or leaves the game
}

// Places crab cages at one spot and takes them back later. Every step is confirmed by the number on the cage's item slot.
public class Cages {
    const ushort KeyE = 0x12;
    const int MinGreen = 20;                                     // recorded cages score 43 or more, everything else 0 or 1
    static readonly int[] Holds = { 120, 700, 1500, 3000 };      // E may be a tap or a hold, so try longer until it works
    readonly ISea sea;
    public double SpotX = -1, SpotY = -1;
    public int Out;                                              // cages in the water right now
    public int Collected;
    public Action<string> Warn = delegate { };
    public Action Progress = delegate { };
    int hold; bool emptyHands, learned;                                   // what worked for taking cages back

    public Cages(ISea s) { sea = s; }

    Hotbar Look() { using (Bitmap b = sea.Grab()) return Hotbar.Read(new Pic(b)); }
    int Green() { using (Bitmap b = sea.Grab()) return Hotbar.Green(new Pic(b)); }

    // ---- watching the number on the slot ----
    const int Same = 3;                                          // recorded: 0 to 1 while it stays, 7 or more when it changes
    Hotbar bar; bool[,] badge;
    bool[,] Badge() { using (Bitmap b = sea.Grab()) return bar.Badge(new Pic(b)); }
    // Remembers how the number looks now, once it has settled.
    bool Remember() {
        bar = Look();
        if (bar.CageSlot == 0) return false;
        badge = Badge();
        for (int i = 0; i < 12; i++) { sea.Sleep(80); bool[,] n = Badge(); bool still = Hotbar.Changed(badge, n) <= Same; badge = n; if (still) return true; }
        return false;
    }
    // Waits for the number to change and stay changed.
    bool Changed(int ms) {
        for (int t = 0; t <= ms; t += 60) {
            sea.Sleep(60);
            if (Hotbar.Changed(badge, Badge()) <= Same) continue;
            sea.Sleep(60);
            bool[,] n = Badge();
            if (Hotbar.Changed(badge, n) > Same) { badge = n; return true; }
        }
        return false;
    }
    static ushort Digit(int slot) { return (ushort)(1 + slot); }

    bool Take(bool cage) {
        for (int i = 0; i < 5; i++) {
            Hotbar h = Look();
            if (h.CageSlot == 0) { sea.Sleep(300); continue; }
            if (h.CageInHand == cage) return true;
            sea.Press(Digit(h.CageSlot), 60); sea.Sleep(500);
        }
        return false;
    }
    int rod = 1; // the last slot the rod was seen in
    public bool TakeRod() {
        for (int i = 0; i < 5; i++) {
            bool inHand;
            using (Bitmap b = sea.Grab()) { Pic p = new Pic(b); Hotbar h = Hotbar.Read(p); if (h.RodSlot > 0) rod = h.RodSlot; inHand = h.InHand(p, rod); }
            if (inHand) return true;
            sea.Press(Digit(rod), 60); sea.Sleep(600);
        }
        return false;
    }

    // Places cages until this many are out. False if it could not place any more.
    public bool Place(int want) {
        if (Out >= want) return true;
        if (!Take(true)) { Warn("I can't find your crab cages. Put them in the item bar."); return false; }
        sea.Point(SpotX, SpotY); sea.Sleep(400);
        if (!Remember()) { Warn("I couldn't see how many cages you have."); return false; }
        int misses = 0;
        if (Hotbar.Blank(badge) && Out == 0) { Warn("You need at least 2 crab cages."); return false; }
        while (Out < want && misses < 5) {
            // The last cage stays in your hand: the game only offers to take cages back while you hold one.
            if (Hotbar.Blank(badge)) { Warn("All your cages are placed, " + Out + " in the water."); return true; }
            bool ok = false;
            for (int i = 0; i < 12 && !ok; i++) { ok = Green() >= MinGreen; if (!ok) sea.Sleep(150); }
            if (!ok && Look().CageSlot == 0) { Warn("All your cages are placed, " + Out + " in the water."); return Out > 0; }
            if (!ok) { Warn("The cage isn't green there. Point at another spot and press F4."); return false; }
            sea.Click();
            if (Changed(900)) { Out++; misses = 0; Progress(); sea.Sleep(150); }
            else misses++;
        }
        if (misses >= 5) { Warn("The game took no more cages. " + Out + " are in the water."); return Out > 0; }
        return true;
    }
    // Takes the cages back. False if the game never confirmed a single one.
    public bool Collect() {
        if (Out <= 0) return true;
        int got = 0;
        // With no cage left to hold, get the first one back so its number can be watched.
        if (Look().CageSlot == 0) for (int i = 0; i < Holds.Length * 2 && got == 0; i++) { sea.Press(KeyE, Holds[i / 2]); sea.Sleep(500); if (Look().CageSlot > 0) { emptyHands = true; got++; Collected++; if (Out > 0) Out--; Progress(); } }
        foreach (bool empty in new bool[] { emptyHands, !emptyHands }) {
            if (!Take(!empty)) continue;
            sea.Point(SpotX, SpotY); sea.Sleep(400);
            if (!Remember()) continue;
            int fails = 0, h = hold, before = got;
            // Goes on until nothing more comes back, so cages from an earlier, interrupted round are taken too.
            while (true) {
                sea.Press(KeyE, Holds[h]);
                if (Changed(900)) { got++; Collected++; if (Out > 0) Out--; fails = 0; if (!learned) { hold = h; learned = true; } h = hold; emptyHands = empty; Progress(); sea.Sleep(150); continue; }
                fails++;
                if (Out == 0 && got > 0 && fails >= 2) return true;
                if (fails % 2 == 0 && ++h >= Holds.Length) break;
            }
            if (got > before) break;
        }
        if (got == 0) { Warn("I couldn't take the cages back. Press F7 there to save a picture of it."); return false; }
        if (Out > 0) { Warn(Out + " cages didn't come back."); Out = 0; }
        return true;
    }
}
