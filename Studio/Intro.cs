using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Layout;
using Avalonia.Threading;
using System.Diagnostics;
using System.Runtime.InteropServices;
using static System.Math;
namespace Studio;

public partial class Shell
{
    readonly Grid surface = new();
    readonly Border outline = new() { BorderThickness = new(1), BorderBrush = Brush("#35dbebff"), IsHitTestVisible = false };
    readonly ContentControl frame = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
    Action? dismiss;
    Aurora? sky;
    Wordmark? word;
    Image? emblem;
    Ring? ring;
    TextBlock? scoreLabel;
    int scoreValue;
    double introTime = 10;
    static double Unit(double x) => Clamp(x, 0, 1);
    static double Ease(double a, double b, double t)
    {
        double u = Unit((t - a) / (b - a));
        return u * u * (3 - 2 * u);
    }
    [DllImport("gdi32.dll")] static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int width, int height);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr handle);
    [DllImport("user32.dll")] static extern int SetWindowRgn(IntPtr window, IntPtr region, bool redraw);
    (int, int, int, int, int)? mask;
    void ShapeWindow()
    {
        double w = surface.Bounds.Width, h = surface.Bounds.Height;
        if (w <= 0 || h <= 0)
            return;
        double q = 1 - Ease(7.73, 8.85, introTime);
        double x = w * 200 / 1220 * q, y = h * 150 / 804 * q;
        double r = WindowState == WindowState.Maximized && q == 0 ? 0 : 26;
        var bounds = new Rect(x, y, w - 2 * x, h - 2 * y);
        int Px(double amount) => (int)Round(amount * RenderScaling);
        var next = (Px(x), Px(y), Px(w - x) + 1, Px(h - y) + 1, Px(2 * r));
        if (mask == next)
            return;
        surface.Clip = new RectangleGeometry(bounds, r, r);
        outline.Margin = new Thickness(x, y);
        outline.CornerRadius = new CornerRadius(r);
        if (OperatingSystem.IsWindows() && this.TryGetPlatformHandle() is { HandleDescriptor: "HWND" } handle)
        {
            // Mirror the Direct2D window region for native hit testing, including remote desktops.
            var region = r == 0 ? IntPtr.Zero : CreateRoundRectRgn(next.Item1, next.Item2, next.Item3, next.Item4, next.Item5, next.Item5);
            if (region == IntPtr.Zero && r != 0)
                return;
            if (SetWindowRgn(handle.Handle, region, true) == 0 && region != IntPtr.Zero)
                DeleteObject(region);
        }
        mask = next;
    }
    public void Intro() => PlayIntro(true);
    internal void PlayIntro(bool animate)
    {
        if (dismiss != null)
            return;
        sky = new Aurora();
        word = new Wordmark(paths);
        surface.Children.Insert(0, sky);
        surface.Children.Add(word);
        frame.IsHitTestVisible = false;
        frame.IsEnabled = false;

        var watch = Stopwatch.StartNew();
        var tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        dismiss = () =>
        {
            tick.Stop();
            IntroFrame(10);
            surface.Children.Remove(sky);
            surface.Children.Remove(word);
            frame.IsHitTestVisible = true;
            frame.IsEnabled = true;

            sky = null;
            word = null;
            dismiss = null;
        };
        IntroFrame(0);
        tick.Tick += (_, _) =>
        {
            double t = watch.Elapsed.TotalSeconds;
            if (t >= 9.76)
                dismiss?.Invoke();
            else
                IntroFrame(t);
        };
        if (animate)
            tick.Start();
    }
    internal void IntroFrame(double t)
    {
        introTime = t;
        if (sky == null || word == null)
            return;
        ShapeWindow();
        outline.Opacity = Ease(.1, .82, t);
        sky.Time = word.Time = t;
        sky.InvalidateVisual();
        word.InvalidateVisual();
        frame.Opacity = Ease(7.84, 8.77, t);
        if (t >= 7.84)
            frame.IsEnabled = true;
        if (emblem != null)
            emblem.Opacity = Ease(8.76, 8.91, t);
        if (page == 0 && ring != null && scoreLabel != null)
        {
            ring.Value = (int)Round(scoreValue * Ease(8.46, 9.76, t));
            ring.InvalidateVisual();
            if (scoreLabel.Text != "—")
                scoreLabel.Text = ring.Value.ToString();
        }
    }

    // Reference coordinates, gradients and easing from OptiVerf_UI/main.cpp.
    static LinearGradientBrush Linear(double x, double y, double u, double v, params (double offset, string color)[] stops)
    {
        var b = new LinearGradientBrush { StartPoint = new(x, y, RelativeUnit.Absolute), EndPoint = new(u, v, RelativeUnit.Absolute) };
        foreach (var (pos, color) in stops)
            b.GradientStops.Add(new(Color.Parse("#" + color), pos));
        return b;
    }
    static RadialGradientBrush Glow(params (double offset, string color)[] stops)
    {
        var b = new RadialGradientBrush();
        foreach (var (pos, color) in stops)
            b.GradientStops.Add(new(Color.Parse("#" + color), pos));
        return b;
    }
    static void Bloom(DrawingContext dc, IBrush glow, double x, double y, double rx, double ry, double intensity)
    {
        if (intensity <= 0)
            return;
        using var opacity = dc.PushOpacity(intensity);
        dc.DrawRectangle(glow, null, new Rect(x - rx, y - ry, 2 * rx, 2 * ry));
    }
    sealed class Aurora : Control
    {
        internal double Time;
        readonly IBrush blue = Glow((0, "98e7ff"), (.36, "ad55baff"), (.68, "385868fa"), (1, "005868fa"));
        readonly IBrush pink = Glow((0, "ffb5d7"), (.36, "a6ff77b5"), (.68, "38bd61ee"), (1, "00bd61ee"));
        readonly IBrush shade = Glow((0, "000000"), (.26, "f2010109"), (.65, "8f030414"), (1, "00010208"));
        readonly FormattedText by = new("by Vanyk56", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI, DejaVu Sans"), 17, Brush("#f5ebff"));
        public override void Render(DrawingContext dc)
        {
            using var scale = dc.PushTransform(Matrix.CreateScale(Bounds.Width / 1220, Bounds.Height / 804));
            double t = Time, l = .5 - .5 * Cos(PI * (t + .45) / 3.85), r = .5 - .5 * Cos(PI * (t + .9) / 4.15);
            dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, 1220, 804));
            using var light = dc.PushOpacity(Ease(.12, 1.47, t));
            dc.DrawRectangle(Brush("#070715"), null, new Rect(0, 0, 1220, 804));
            Bloom(dc, blue, 167 + 112 * l, 200 + 372 * l, 510 + 75 * l, 415 + 60 * l, .98);
            Bloom(dc, pink, 1036 - 102 * r, 604 - 380 * r, 510 + 75 * r, 415 + 60 * r, .98);
            Bloom(dc, shade, 610, 402, 569, 370, 1);
            double credit = Ease(4.65, 5.55, t);
            using var alpha = dc.PushOpacity(credit * (1 - Ease(7.73, 8.15, t)));
            dc.DrawText(by, new Point(610 - by.Width / 2, 607 + (1 - credit) * 23 - by.Height / 2));
        }
    }
    sealed class Wordmark(string[] paths) : Control
    {
        internal double Time;
        readonly IBrush tint = Linear(0, 0, 420, 84, (0, "91dfff"), (.27, "cfe8ff"), (.49, "ffffff"), (.71, "f5ddff"), (1, "ffa4ce"));
        readonly Geometry[] letters = paths.Take(12).Select(Geometry.Parse).ToArray();
        readonly IBrush shine = Glow((0, "c9fffaff"), (.28, "5cc9dcff"), (1, "00ba9cff"));
        readonly IBrush arc = Linear(13, 32, 105, 91, (0, "90e9ff"), (.34, "89c5ff"), (.65, "bda9ff"), (1, "ffa9d7"));
        readonly IBrush ice = Linear(38, 46, 56, 81, (0, "b8eeff"), (.49, "73beff"), (1, "694bad"));
        readonly IBrush rose = Linear(47, 88, 88, 32, (0, "95bbff"), (.48, "e9dcff"), (1, "ffb8db"));
        static double Mix(double x, double y, double p) => x + (y - x) * p;
        static Matrix Move(double x, double y) => Matrix.CreateTranslation(x, y);
        static Matrix Zoom(double k) => Matrix.CreateScale(k, k);
        // Keep corresponding control points on both halves of the V during the fold.
        static StreamGeometry Fold(double v, bool right)
        {
            var g = new StreamGeometry();
            using var c = g.Open();
            Point P(double x, double y, double a, double b) => new(Mix(x - 150, a, v), Mix(y + 15, b, v));
            if (!right)
            {
                c.BeginFigure(P(211, 3.5, 31.4, 47.8), true);
                c.QuadraticBezierTo(P(211, 3.5, 30.5, 46), P(211, 3.5, 32.5, 46));
                c.LineTo(P(226, 3.5, 43.3, 46));
                c.QuadraticBezierTo(P(226, 3.5, 46.4, 46), P(226, 3.5, 47.8, 48.8));
                c.LineTo(P(245.5, 61, 62.5, 76.4));
                c.LineTo(P(239.2, 78.5, 56.6, 87.8));
                c.QuadraticBezierTo(P(237.5, 78.5, 53.3, 87.8), P(237.5, 78.5, 51.4, 84.4));
            }
            else
            {
                c.BeginFigure(P(237.5, 78.5, 52.4, 85.8), true);
                c.LineTo(P(245.5, 61, 75.6, 43.1));
                c.QuadraticBezierTo(P(266, 3.5, 77.7, 39.4), P(266, 3.5, 81.8, 39.4));
                c.LineTo(P(281, 3.5, 91, 39.4));
                c.QuadraticBezierTo(P(281, 3.5, 93, 39.4), P(281, 3.5, 92.1, 41.1));
                c.LineTo(P(281, 3.5, 65.6, 84.2));
                c.QuadraticBezierTo(P(253, 78.5, 63.6, 87.8), P(253, 78.5, 59.4, 87.8));
                c.LineTo(P(253, 78.5, 56.6, 87.8));
                c.QuadraticBezierTo(P(237.5, 78.5, 54, 87.8), P(237.5, 78.5, 52.4, 85.8));
            }
            c.EndFigure(true);
            return g;
        }
        public override void Render(DrawingContext dc)
        {
            double t = Time, fly = Ease(7.73, 8.85, t), fade = Ease(5.85, 6.24, t);
            double k = Mix(.82 * Min(Bounds.Width / 1220, Bounds.Height / 804), .34, fly);
            using var m = dc.PushTransform(Move(-210, -45) * Zoom(k) * Move(Mix(Bounds.Width / 2, 38, fly), Mix(Bounds.Height / 2, 32, fly * (1.55 - .55 * fly))));
            using var finish = dc.PushOpacity(1 - Ease(8.76, 8.91, t));
            for (int i = 0; i < 8 && fade < 1; i++)
            {
                if (t >= 5.85 && (i == 0 || i == 4))
                    continue;
                double r = Unit((t - 1.89 - i * .125) / .78);
                if (r == 0)
                    continue;
                using var offset = dc.PushTransform(Move(0, 112 * Pow(1 - r, 4) + 14 * fade));
                using var alpha = dc.PushOpacity(Unit(2 * r) * (1 - fade));
                dc.DrawGeometry(tint, null, letters[i]);
            }
            if (t >= 5.85)
            {
                double p = Ease(6.05, 6.95, t), q = Ease(6.3, 7, t);
                double x = Mix(39, 207.853, p), y = Mix(41, 47.091, p) + 9 * Sin(PI * p);
                double rx = Mix(31, 44.5, p), ry = Mix(32.4, 44.5, p), a = -.77 - .59835 * q;
                Point At(double angle) => new(57.853 + rx * Cos(angle), 62.091 + ry * Sin(angle));
                var circle = new StreamGeometry();
                using (var c = circle.Open())
                {
                    c.BeginFigure(At(a), false);
                    c.ArcTo(At(a + .0001 + 1.21058 * q), new Size(rx, ry), 0, true, SweepDirection.CounterClockwise);
                    c.EndFigure(false);
                }
                using (dc.PushTransform(Move(x - 57.853, y - 62.091)))
                    dc.DrawGeometry(null, new Pen(arc, 13.45 - .95 * p, lineCap: PenLineCap.Round), circle);
                double v = Ease(6.19, 7.09, t), loft = Sin(PI * v);
                using var at = dc.PushTransform(Move(150 + 17 * loft, -15 - 24 * loft));
                for (int j = 0; j < 2; j++)
                {
                    var geo = v == 1 ? letters[9 + j] : Fold(v, j == 1);
                    if (v < 1)
                        dc.DrawGeometry(Brush("#fdf1ff"), null, geo);
                    using var color = dc.PushOpacity(v);
                    dc.DrawGeometry(j == 0 ? ice : rose, null, geo);
                }
            }
            double rise = Unit((t - 2.265) / .78), u = Ease(5.95, 7.31, t), glint = Sin(PI * u), flash = Ease(3.56, 4.58, t), pulse = Sin(PI * flash);
            double sx = Mix(195.75, 246, u) + 26 * glint, sy = Mix(8, 3.5, u) - 64 * glint + 112 * Pow(1 - rise, 4);
            using var pos = dc.PushTransform(Move(sx, sy));
            double glow = Unit(2 * rise) * (1 - Ease(7.1, 7.46, t));
            Bloom(dc, shine, 0, 0, 27 + 36 * pulse, 27 + 36 * pulse, .74 * glow);
            Bloom(dc, shine, 0, 0, 60, 1.8, pulse * glow);
            using var star = dc.PushTransform(Move(-94, -22) * Zoom((1 + .29 * u + .14 * glint + .34 * pulse) * .632) * Matrix.CreateRotation(PI / 2 * (flash + u)));
            using var appear = dc.PushOpacity(Unit(2 * rise));
            dc.DrawGeometry(new SolidColorBrush(Color.FromRgb((byte)Mix(243, 255, u), (byte)Mix(250, 199, u), (byte)Mix(255, 228, u))), null, letters[11]);
        }
    }
}
