using System.Globalization;
using System.Runtime.InteropServices;

// Draw the launch transition and the resting library artwork from the same curves.
internal sealed class LibraryWaves : Control
{
    internal const double Duration = 1.76;
    internal double Elapsed => time;
    const double Sidebar = 311;
    const string Mark = "M2 1 H59 C78 1 89 12 89 26 C89 36 84 43 76 46 C88 49 94 58 94 70 C94 87 81 99 61 99 H2 V76 H55 V63 H2 V40 H55 V27 H2 Z";
    readonly Geometry symbol = Geometry.Parse(Mark);
    readonly FormattedText whiteWord, restWord;
    readonly LinearGradientBrush[] bands;
    readonly LinearGradientBrush blue = Gradient("#3C4FF2", "#263ADE", "#2533B9");
    readonly IBrush ink = Brush.Parse("#2964ED");
    readonly IBrush pale = Brush.Parse("#BADFFF");
    readonly bool motion;
    TimeSpan? origin, lastFrame;
    double time, tilt, target;
    bool pending, manual;

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    static extern bool SystemParametersInfo(uint action, uint param, out int value, uint flags);

    public LibraryWaves(bool dark, bool intro, FontFamily font)
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
        motion = !OperatingSystem.IsWindows() || !SystemParametersInfo(0x1042, 0, out int enabled, 0) || enabled != 0;
        time = intro && motion ? 0 : Duration;
        var face = new Typeface(font, FontStyle.Normal, FontWeight.ExtraBold);
        FormattedText Word(IBrush color) => new("Blank", CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight, face, 30, color);
        whiteWord = Word(Brushes.White);
        restWord = Word(Brush.Parse(dark ? "#F0F1F4" : "#20232A"));
        bands =
        [
            Gradient(dark ? "#282860" : "#C9D9FF", dark ? "#4D3F97" : "#C0BCFE", dark ? "#232C60" : "#E1DAFF"),
            Gradient("#6C67F7", "#AD86FF", "#EDADFF"),
            Gradient("#5266FD", "#868CFF", "#AFBCFF"),
            Gradient("#3056F0", "#5FCBFF", "#8E96FF"),
            Gradient("#384DF1", "#3C72FF", "#564BFA"),
            Gradient("#1924A2", "#253DE5", "#412ECD"),
            Gradient("#0C1451", "#182287", "#271975")
        ];
        AttachedToVisualTree += (_, _) => Schedule();
        DetachedFromVisualTree += (_, _) => manual = true;
    }

    static LinearGradientBrush Gradient(string a, string b, string c) => new()
    {
        StartPoint = new RelativePoint(0, .08, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, .48, RelativeUnit.Relative),
        GradientStops = new GradientStops
        {
            new GradientStop(Color.Parse(a), 0), new GradientStop(Color.Parse(b), .56), new GradientStop(Color.Parse(c), 1)
        }
    };

    void Schedule()
    {
        if (pending || manual || !motion || (time >= Duration && tilt == target)) return;
        if (TopLevel.GetTopLevel(this) is not { } top) return;
        pending = true;
        top.RequestAnimationFrame(Tick);
    }

    void Tick(TimeSpan timestamp)
    {
        pending = false;
        if (manual) return;
        origin ??= timestamp;
        if (time < Duration) time = Math.Min(Duration, (timestamp - origin.Value).TotalSeconds);
        var dt = Math.Clamp((timestamp - (lastFrame ?? timestamp)).TotalSeconds, .001, .04);
        lastFrame = timestamp;
        tilt += (target - tilt) * (1 - Math.Exp(-dt * 8));
        if (Math.Abs(target - tilt) < .002) tilt = target;
        InvalidateVisual();
        Schedule();
    }

    internal bool Skip()
    {
        if (time >= Duration) return false;
        time = Duration;
        InvalidateVisual();
        return true;
    }

    internal void Hover(Point p)
    {
        if (!motion || time < Duration) return;
        target = p.X >= 0 && p.X < Sidebar && p.Y > Bounds.Height - ArtHeight
            ? Math.Clamp((p.X / Sidebar - .5) * 2, -1, 1) : 0;
        Schedule();
    }

    internal void Seek(double seconds)
    {
        manual = true;
        time = Math.Clamp(seconds, 0, Duration);
        InvalidateVisual();
    }

    double ArtHeight => Math.Clamp((Bounds.Height - 315) * .83, 0, 360);
    static double Ease(double x)
    {
        x = Math.Clamp(x, 0, 1);
        return x * x * x * (x * (x * 6 - 15) + 10);
    }
    double Phase(double start, double end) => Ease((time - start) / (end - start));
    static double Mix(double a, double b, double t) => a + (b - a) * t;

    public override void Render(DrawingContext dc)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w <= 0 || h <= 0) return;
        if (time < Duration)
        {
            // The crest leading the wipe moves faster than the trailing indigo.
            var t = Math.Clamp((time - .73) / 1.02, 0, 1);
            var travel = t * t * (3 - 2 * t);
            for (int i = bands.Length - 1; i >= -1; i--)
            {
                var s = (i + 1) / (double)bands.Length;
                var y = h * (Mix(-.36, 1.88, travel) - .68 * s);
                var amp = h * (.25 + .14 * Math.Sin(Math.PI * travel));
                Ribbon(dc, i < 0 ? blue : bands[i], w, h, y, amp, s, 1 - travel * 2);
            }
        }
        if (time > 1.06 && ArtHeight > 0)
        {
            var settle = Phase(1.06, Duration);
            using var clip = dc.PushClip(new Rect(0, 310, Sidebar, Math.Max(0, h - 310)));
            for (int i = 0; i < bands.Length; i++)
            {
                double s = i / (bands.Length - 1.0);
                var y = h - ArtHeight * (1.2 * settle - .53 - s * .47);
                Ribbon(dc, bands[i], Sidebar, h, y, ArtHeight * .56, s, tilt * .45 - (1 - settle));
            }
        }
        Logo(dc, w, h);
    }

    // A pair of cubics with a shared tangent keeps the ribbon continuous at the fold.
    static void Ribbon(DrawingContext dc, IBrush brush, double w, double h, double y, double a, double s, double bend)
    {
        var geometry = new StreamGeometry();
        using (var path = geometry.Open())
        {
            double x = w * (.46 + .12 * s + .10 * bend);
            double m = y + a * (.08 * bend - .18 * Math.Sin(s * Math.PI));
            double slope = a * (.34 - .46 * s + .1 * bend);
            path.BeginFigure(new(0, y + a * (.14 + .33 * Math.Cos(s * Math.PI) + .24 * bend)), true);
            path.CubicBezierTo(new(w * .18, y + a * (.65 - .43 * s)), new(x - w * .18, m + slope), new(x, m));
            path.CubicBezierTo(new(x + w * .18, m - slope), new(w * .87, y - a * (.8 - s * .66 + .30 * bend)),
                new(w, y + a * (-.52 + .8 * s - .22 * bend)));
            path.LineTo(new(w, h + a * 2));
            path.LineTo(new(0, h + a * 2));
            path.EndFigure(true);
        }
        dc.DrawGeometry(brush, null, geometry);
    }

    void Logo(DrawingContext dc, double w, double h)
    {
        double join = Phase(0, .45), name = Phase(.30, .77), fly = Phase(.77, 1.24);
        double scale = Mix(2.16, 1, fly);
        double x = Mix(w * .5 - (13 + (restWord.Width + 13) * name / 2) * scale, 32, fly);
        double y = Mix(h * .5, 52, fly) - 35 * Math.Sin(fly * Math.PI);
        using var place = dc.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(x, y));
        var color = Phase(1.23, 1.36);
        void Half(bool upper)
        {
            double dir = upper ? 1 : -1;
            using var offset = dc.PushTransform(Matrix.CreateTranslation(dir * 26 * (1 - join), -dir * 15 * (1 - join)));
            using var transform = dc.PushTransform(Matrix.CreateScale(.275, .275) * Matrix.CreateTranslation(0, -13.75));
            using var cut = dc.PushClip(new Rect(-1, upper ? -1 : 51, 100, 53));
            using var fade = dc.PushOpacity(.16 + .84 * join);
            if (color < 1) dc.DrawGeometry(upper ? Brushes.White : pale, null, symbol);
            if (color > 0) { using var accent = dc.PushOpacity(color); dc.DrawGeometry(ink, null, symbol); }
        }
        Half(true); Half(false);
        if (name <= 0) return;
        using var reveal = dc.PushClip(new Rect(31, -24, (restWord.Width + 15) * name, 48));
        var p = new Point(32 - (1 - name) * 9, -restWord.Height / 2);
        if (color < 1) { using var white = dc.PushOpacity(1 - color); dc.DrawText(whiteWord, p); }
        if (color > 0) { using var text = dc.PushOpacity(color); dc.DrawText(restWord, p); }
        double pop = Phase(.60, .86);
        dc.DrawEllipse(color > .5 ? ink : pale, null, new(p.X + restWord.Width + 5, 8), 3.2 * pop, 3.2 * pop);
    }
}
