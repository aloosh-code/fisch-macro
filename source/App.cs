using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

[assembly: AssemblyTitle("Fisch Macro")]
[assembly: AssemblyProduct("Fisch Macro")]
[assembly: AssemblyVersion("2.0.0.0")]

// name=value lines next to the app. Any field of Cfg may be listed, so colors and bar position can be tuned too.
static class Store {
    static readonly string file = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Fisch Macro settings.txt");
    static readonly SortedDictionary<string, string> values = new SortedDictionary<string, string>();
    public static bool OnTop;

    public static void Load() {
        Cfg.CastHoldMs = 500; Cfg.BiteTimeoutMs = 25000; Cfg.AfterCatchMs = 2500;
        Cfg.ShakeEnabled = true; Cfg.ShakeUseS = true; Cfg.ShakeEveryMs = 120;
        Cfg.BarLeft = 0.2979; Cfg.BarRight = 0.7021; Cfg.BarTop = 0.8424; Cfg.BarBottom = 0.8686;
        Cfg.FishColor = 0x434B5B; Cfg.FishTolerance = 8;
        Cfg.BarColor = 0xF4F4F4; Cfg.BarTolerance = 14;
        Cfg.BarOffColor = 0x848587; Cfg.BarOffTolerance = 6;
        Cfg.Fishing = true; Cfg.CagesOn = false; Cfg.CageCount = 10000; Cfg.CageMinutes = 10; Cfg.SpotX = Cfg.SpotY = -1;
        Cfg.Damping = 0.15; Cfg.TargetProcess = "RobloxPlayerBeta";
        try {
            if (!File.Exists(file)) return;
            foreach (string line in File.ReadAllLines(file)) {
                int eq = line.IndexOf('=');
                if (eq < 1) continue;
                string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                if (k == "OnTop") { OnTop = v == "True"; values[k] = v; continue; }
                FieldInfo f = typeof(Cfg).GetField(k);
                if (f == null) continue;
                try {
                    object o = v.StartsWith("#") ? (object)Convert.ToInt32(v.Substring(1), 16) : Convert.ChangeType(v, f.FieldType, CultureInfo.InvariantCulture);
                    f.SetValue(null, o); values[k] = v;
                } catch { }
            }
        } catch { }
    }
    public static void Save() {
        values["CastHoldMs"] = Cfg.CastHoldMs.ToString(CultureInfo.InvariantCulture);
        values["ShakeEnabled"] = Cfg.ShakeEnabled.ToString(); values["ShakeUseS"] = Cfg.ShakeUseS.ToString(); values["OnTop"] = OnTop.ToString();
        foreach (string k in new string[] { "Fishing", "CagesOn", "CageCount", "CageMinutes", "SpotX", "SpotY" }) values[k] = Convert.ToString(typeof(Cfg).GetField(k).GetValue(null), CultureInfo.InvariantCulture);
        List<string> lines = new List<string>();
        foreach (KeyValuePair<string, string> p in values) lines.Add(p.Key + "=" + p.Value);
        try { File.WriteAllLines(file, lines); } catch { }
    }
}

class Ui {
    public readonly Window Win;
    public readonly Engine Eng;
    readonly Canvas snow, lights;
    readonly RotateTransform swing;
    readonly TranslateTransform lift;
    readonly TextBlock status, detail, count, time;
    readonly Button go;
    readonly List<Shape> flakes = new List<Shape>(), bulbs = new List<Shape>();
    readonly List<double[]> drift = new List<double[]>();
    readonly DispatcherTimer anim = new DispatcherTimer(DispatcherPriority.Background), tick = new DispatcherTimer();
    readonly Stopwatch clock = Stopwatch.StartNew(), fishing = new Stopwatch();
    readonly Random rnd = new Random(24);
    Mood mood = Mood.Ready;

    T Get<T>(string n) where T : class { return Win.FindName(n) as T; }

    public Ui(Engine eng) {
        Eng = eng;
        using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Window.xaml")) Win = (Window)XamlReader.Load(s);
        snow = Get<Canvas>("Snow"); lights = Get<Canvas>("Lights"); swing = Get<RotateTransform>("Swing"); lift = Get<TranslateTransform>("Lift");
        status = Get<TextBlock>("Status"); detail = Get<TextBlock>("Detail"); count = Get<TextBlock>("Count"); time = Get<TextBlock>("Time"); go = Get<Button>("Go");
        using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico")) if (s != null) Win.Icon = BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);

        Rect area = SystemParameters.WorkArea;
        Win.Left = area.Right - Win.Width - 40; Win.Top = area.Top + (area.Height - Win.Height) / 2;
        Win.Topmost = Store.OnTop;

        Get<Grid>("Bar").MouseLeftButtonDown += delegate { try { Win.DragMove(); } catch { } };
        Get<Button>("Min").Click += delegate { Win.WindowState = WindowState.Minimized; };
        Get<Button>("Quit").Click += delegate { Win.Close(); };
        go.Click += delegate { Eng.Toggle(); };

        CheckBox shake = Get<CheckBox>("Shake"), useS = Get<CheckBox>("UseS"), onTop = Get<CheckBox>("OnTop");
        Slider hold = Get<Slider>("Hold"); TextBlock holdText = Get<TextBlock>("HoldText");
        shake.IsChecked = Cfg.ShakeEnabled; useS.IsChecked = Cfg.ShakeUseS; useS.IsEnabled = Cfg.ShakeEnabled; onTop.IsChecked = Store.OnTop;
        hold.Value = Cfg.CastHoldMs; holdText.Text = Seconds(Cfg.CastHoldMs);
        hold.ValueChanged += delegate { Cfg.CastHoldMs = (int)hold.Value; holdText.Text = Seconds(Cfg.CastHoldMs); };
        shake.Click += delegate { Cfg.ShakeEnabled = shake.IsChecked == true; useS.IsEnabled = Cfg.ShakeEnabled; };
        useS.Click += delegate { Cfg.ShakeUseS = useS.IsChecked == true; };
        onTop.Click += delegate { Store.OnTop = Win.Topmost = onTop.IsChecked == true; };
        CheckBox useCages = Get<CheckBox>("UseCages"), fishToo = Get<CheckBox>("FishToo"); TextBox cageCount = Get<TextBox>("CageCount"); Slider cageMinutes = Get<Slider>("CageMinutes");
        cageCount.Text = Cfg.CageCount.ToString(CultureInfo.InvariantCulture); cageMinutes.Value = Cfg.CageMinutes;
        useCages.Checked += delegate { Cfg.CagesOn = true; ShowCageSettings(); }; useCages.Unchecked += delegate { Cfg.CagesOn = false; ShowCageSettings(); };
        fishToo.Click += delegate { Cfg.Fishing = fishToo.IsChecked == true; ShowCageSettings(); };
        // Keeps the last good number while the text is not one.
        cageCount.TextChanged += delegate {
            int n; bool ok = int.TryParse(cageCount.Text.Replace(",", "").Replace(".", "").Trim(), out n) && n >= 1 && n <= 10000;
            if (ok) Cfg.CageCount = n;
            Get<Border>("CageCountBox").BorderBrush = (Brush)new BrushConverter().ConvertFromString(ok ? "#6C8496" : "#C62B36");
        };
        cageCount.LostFocus += delegate { cageCount.Text = Cfg.CageCount.ToString(CultureInfo.InvariantCulture); };
        cageMinutes.ValueChanged += delegate { Cfg.CageMinutes = (int)cageMinutes.Value; ShowCageSettings(); };
        ShowCageSettings();
        Get<Button>("OpenCages").Click += delegate { ShowPage("CagesPage"); };
        Get<Button>("CagesBack").Click += delegate { ShowPage("Main"); Store.Save(); };
        Eng.SpotChanged += delegate { Win.Dispatcher.BeginInvoke((Action)delegate { Cfg.CagesOn = true; ShowCageSettings(); Store.Save(); if (mood == Mood.NeedSpot) Show(Mood.Ready, null); detail.Text = "Cage spot saved. Keep the camera like this."; }); };
        Get<Button>("OpenSettings").Click += delegate { ShowSettings(true); };
        Get<Button>("Back").Click += delegate { ShowSettings(false); Store.Save(); };

        Decorate();
        anim.Interval = TimeSpan.FromMilliseconds(33); anim.Tick += delegate { Animate(clock.Elapsed.TotalSeconds); };
        tick.Interval = TimeSpan.FromMilliseconds(500); tick.Tick += delegate { Refresh(); };
        Win.Loaded += delegate { anim.Start(); tick.Start(); };
        // No animation behind the game: the macro gets the processor to itself.
        Win.Activated += delegate { anim.Start(); };
        Win.Deactivated += delegate { if (Eng.Running) anim.Stop(); };
        Win.Closed += delegate { Store.Save(); Eng.Shutdown(); };

        Eng.Changed += delegate(Mood m, string d) { Win.Dispatcher.BeginInvoke((Action)delegate { Show(m, d); }); };
        Eng.Note += delegate(string s) { Win.Dispatcher.BeginInvoke((Action)delegate { if (s != null) { note = s; noteAt = clock.Elapsed.TotalSeconds; detail.Text = s; } Refresh(); }); };
        Eng.QuitPressed += delegate { Win.Dispatcher.BeginInvoke((Action)delegate { Win.Close(); }); };
    }

    static string Seconds(int ms) { return (ms / 1000.0).ToString("0.00", CultureInfo.CurrentCulture) + " seconds"; }

    string note = ""; double noteAt = -100;
    public void ShowSettings(bool on) { ShowPage(on ? "SettingsPage" : "Main"); }
    public void ShowPage(string page) { foreach (string p in new string[] { "Main", "SettingsPage", "CagesPage" }) Get<Grid>(p).Visibility = p == page ? Visibility.Visible : Visibility.Collapsed; }
    public void ShowCageSettings() {
        Get<CheckBox>("UseCages").IsChecked = Cfg.CagesOn; CheckBox f = Get<CheckBox>("FishToo"); f.IsChecked = Cfg.Fishing || !Cfg.CagesOn; f.IsEnabled = Cfg.CagesOn;
        Get<TextBlock>("CageMinutesText").Text = Cfg.CageMinutes + (Cfg.CageMinutes == 1 ? " minute" : " minutes");
        Get<TextBlock>("SpotText").Text = Cfg.SpotX < 0 ? "Hold a cage, point the mouse where it turns green, then press F4." : "Spot saved. To change it, point the mouse there and press F4.";
        Get<StackPanel>("CageStat").Visibility = Cfg.CagesOn ? Visibility.Visible : Visibility.Hidden;
    }

    public void Show(Mood m, string d) {
        mood = m;
        switch (m) {
            case Mood.Ready:   Say("Ready to fish", "Equip your rod, face the water, then press Start."); break;
            case Mood.NoGame:  Say("Fisch isn't open", "Open Fisch in Roblox first, then press Start."); break;
            case Mood.NeedSpot: Say("Where do cages go?", "Hold a cage, point the mouse where it turns green, then press F4."); break;
            case Mood.Placing: Say("Placing crab cages", "Hands off the mouse and keyboard."); break;
            case Mood.Collecting: Say("Taking cages back", "Hands off the mouse and keyboard."); break;
            case Mood.CageWait: Say("Cages back in " + (Eng.CageSeconds < 0 ? "..." : Eng.CageSeconds / 60 + ":" + (Eng.CageSeconds % 60).ToString("00")), "Stay where you are and keep Roblox in front."); break;
            case Mood.Casting: Say("Casting", "Hands off the mouse while I fish."); break;
            case Mood.Waiting: Say("Waiting for a bite", Cfg.ShakeEnabled ? "Clearing the SHAKE prompts." : "Click the SHAKE prompts to speed it up."); break;
            case Mood.Reeling: Say("Got a bite!", "Reeling it in."); break;
            case Mood.Caught:  Say("Reel finished", "Casting again in a moment."); break;
            case Mood.NoBite:  Say("No bite this time", "Casting again in a moment."); break;
            case Mood.Paused:  Say("Paused", "Click into Roblox to carry on, or press Stop."); break;
            case Mood.Error:   Say("Something went wrong", d + " Close the app and open it again."); break;
        }
        if (note != "" && clock.Elapsed.TotalSeconds - noteAt < 8 && m != Mood.Error && m != Mood.NoGame && m != Mood.NeedSpot) detail.Text = note; // keep warnings readable for a while
        bool run = m != Mood.Ready && m != Mood.NoGame && m != Mood.NeedSpot && m != Mood.Error;
        go.Content = run ? "Stop fishing" : "Start fishing";
        go.Background = (Brush)new BrushConverter().ConvertFromString(run ? "#1E5A45" : "#C62B36");
        go.IsEnabled = m != Mood.Error;
        if (run && m != Mood.Paused) fishing.Start(); else fishing.Stop();
        Refresh();
    }
    void Say(string a, string b) { status.Text = a; detail.Text = b; }
    void Refresh() {
        count.Text = Eng.Reels.ToString(); Get<TextBlock>("CagesOut").Text = Eng.Cages.Out.ToString();
        TimeSpan t = fishing.Elapsed;
        time.Text = t.TotalHours >= 1 ? string.Format("{0}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds) : string.Format("{0}:{1:00}", t.Minutes, t.Seconds);
    }

    void Decorate() {
        for (int i = 0; i < 46; i++) {
            double size = 1.8 + rnd.NextDouble() * 3.4;
            Ellipse e = new Ellipse(); e.Width = e.Height = size; e.Fill = Brushes.White; e.Opacity = 0.45 + size / 10;
            snow.Children.Add(e); flakes.Add(e);
            drift.Add(new double[] { rnd.NextDouble() * 380, rnd.NextDouble() * 300, 7 + size * 5, rnd.NextDouble() * 6.3 });
        }
        // A light string in two swags under the title bar.
        System.Windows.Shapes.Path wire = new System.Windows.Shapes.Path();
        wire.Stroke = new SolidColorBrush(Color.FromRgb(0x0B, 0x2A, 0x22)); wire.StrokeThickness = 2;
        wire.Data = Geometry.Parse("M-4,46 Q95,82 190,48 Q285,82 384,46");
        lights.Children.Add(wire);
        string[] colors = { "#F2C14E", "#E5525C", "#8FD0E0", "#7CC98F" };
        for (int i = 0; i < 12; i++) {
            double t = (i % 6 + 0.5) / 6, x0 = i < 6 ? -4 : 190, x1 = i < 6 ? 95 : 285, x2 = i < 6 ? 190 : 384;
            double y0 = i < 6 ? 46 : 48, y2 = i < 6 ? 48 : 46;
            double x = (1 - t) * (1 - t) * x0 + 2 * t * (1 - t) * x1 + t * t * x2, y = (1 - t) * (1 - t) * y0 + 2 * t * (1 - t) * 82 + t * t * y2;
            Rectangle cap = new Rectangle(); cap.Width = 5; cap.Height = 5; cap.Fill = wire.Stroke; Canvas.SetLeft(cap, x - 2.5); Canvas.SetTop(cap, y - 1); lights.Children.Add(cap);
            Ellipse b = new Ellipse(); b.Width = 9; b.Height = 13; b.Fill = (Brush)new BrushConverter().ConvertFromString(colors[i % 4]);
            Canvas.SetLeft(b, x - 4.5); Canvas.SetTop(b, y + 3); lights.Children.Add(b); bulbs.Add(b);
        }
        Animate(0);
    }

    double last;
    public void Animate(double t) {
        double dt = Math.Min(0.1, t - last); last = t;
        bool calm = !SystemParameters.ClientAreaAnimation; // Windows "show animations" switched off
        if (calm && t > 0) return;
        for (int i = 0; i < flakes.Count; i++) {
            double[] f = drift[i];
            f[1] += f[2] * dt; if (f[1] > 292) { f[1] = -6; f[0] = rnd.NextDouble() * 380; }
            Canvas.SetLeft(flakes[i], f[0] + 7 * Math.Sin(t * 0.7 + f[3])); Canvas.SetTop(flakes[i], f[1]);
        }
        for (int i = 0; i < bulbs.Count; i++) bulbs[i].Opacity = 0.72 + 0.28 * Math.Sin(t * 1.6 + i * 1.57);
        bool bite = mood == Mood.Reeling;
        swing.Angle = bite ? 7 * Math.Sin(t * 9) : 2.5 * Math.Sin(t * 1.3);
        lift.Y = bite ? -10 + 4 * Math.Sin(t * 5) : 0;
    }

    public void Shot(string file, FrameworkElement el, int w, int h, double scale) {
        DrawingVisual v = new DrawingVisual();
        using (DrawingContext c = v.RenderOpen()) {
            VisualBrush vb = new VisualBrush(el); vb.Stretch = Stretch.Uniform;
            if (el.Name == "FishBody") { c.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(0x1D, 0x47, 0x66)), null, new Rect(0, 0, w, h), w * 0.22, h * 0.22); vb.ViewboxUnits = BrushMappingMode.Absolute; vb.Viewbox = new Rect(6, 122, 134, 134); }
            c.DrawRectangle(vb, null, new Rect(0, 0, w * scale, h * scale));
        }
        RenderTargetBitmap r = new RenderTargetBitmap((int)(w * scale), (int)(h * scale), 96, 96, PixelFormats.Pbgra32); r.Render(v);
        PngBitmapEncoder p = new PngBitmapEncoder(); p.Frames.Add(BitmapFrame.Create(r));
        using (FileStream s = File.Create(file)) p.Save(s);
    }
}

static class Program {
    [STAThread]
    static int Main(string[] a) {
        Store.Load();
        // Developer checks. None of these send any mouse or keyboard input.
        if (a.Length == 2 && a[0] == "--selftest") {
            using (StreamWriter w = new StreamWriter(a[1])) { Console.SetOut(w); bool ok = SelfTest.Run(); w.WriteLine(ok ? "All checks passed." : "Some checks failed."); return ok ? 0 : 1; }
        }
        if (a.Length == 3 && a[0] == "--cagetest") { string r; bool ok = CageTest.Run(a[1], out r); File.WriteAllText(a[2], r); return ok ? 0 : 1; }
        if (a.Length == 3 && a[0] == "--cagelook") { File.WriteAllText(a[2], CageTest.Look(a[1])); return 0; }
        if (a.Length == 3 && a[0] == "--replay") { File.WriteAllText(a[2], Engine.Replay(a[1])); return 0; }

        bool shots = a.Length == 2 && a[0] == "--shots", first;
        string dir = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "snapshots");
        using (Mutex one = new Mutex(true, "FischMacroChristmas", out first)) {
            if (!first && !shots) { MessageBox.Show("Fisch Macro is already open.", "Fisch Macro"); return 0; }
            Application app = new Application();
            Ui ui = new Ui(new Engine(dir));
            if (shots) { Shots(ui, a[1]); return 0; }
            ui.Eng.Start();
            app.Run(ui.Win);
        }
        return 0;
    }

    static void Shots(Ui ui, string dir) {
        Cfg.CagesOn = true; ui.ShowCageSettings(); ui.Eng.Cages.Out = 20; ui.Win.Left = -4000; ui.Win.ShowActivated = false; ui.Win.ShowInTaskbar = false; ui.Win.Show();
        FrameworkElement root = (FrameworkElement)ui.Win.FindName("Root"), fish = (FrameworkElement)ui.Win.FindName("FishBody");
        foreach (Mood m in new Mood[] { Mood.Ready, Mood.Reeling, Mood.Placing, Mood.NeedSpot }) {
            ui.Show(m, ""); ui.Animate(1.0); ui.Win.UpdateLayout();
            ui.Shot(System.IO.Path.Combine(dir, m + ".png"), root, 380, 620, 1.5);
        }
        ui.ShowPage("CagesPage"); ui.Win.UpdateLayout(); ui.Shot(System.IO.Path.Combine(dir, "Cages.png"), root, 380, 620, 1.5);
        ui.ShowSettings(true); ui.Win.UpdateLayout();
        ui.Shot(System.IO.Path.Combine(dir, "Settings.png"), root, 380, 620, 1.5);
        foreach (int s in new int[] { 16, 24, 32, 48, 64, 256 }) ui.Shot(System.IO.Path.Combine(dir, "icon" + s + ".png"), fish, s, s, 1);
    }
}
