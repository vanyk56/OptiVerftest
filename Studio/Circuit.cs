using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
namespace Studio;

public partial class Shell
{
    // One static board in the overview. Draw in board coordinates so traces,
    // component footprints and the stamp share the same projection at any DPI.
    sealed class Circuit(string a, string b, bool light, string[] paths) : Control
    {
        readonly Geometry left = Geometry.Parse(paths[9]), right = Geometry.Parse(paths[10]), star = Geometry.Parse(paths[11]);
        public override void Render(DrawingContext dc)
        {
            double w = Bounds.Width, h = Bounds.Height;
            double scale = Math.Min(w / 1080, h / 310);
            using var view = dc.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(.753 * w, .49 * h));
            var halo = Glow((0, "68" + a[1..]), (.58, "22" + a[1..]), (1, "00" + a[1..]));
            Bloom(dc, halo, 0, 20, 350, 240, .72);
            Matrix Plane(double y) => new(1.09, .405, -.78, .588, 0, y);
            using (dc.PushTransform(Plane(24)))
            {
                var trace = Brush(light ? "#869eb5" : "#50637a");
                for (int side = 0; side < 4; side++)
                {
                    using var turn = dc.PushTransform(Matrix.CreateRotation(side * Math.PI / 2));
                    for (int i = -15; i <= 15; i++)
                    {
                        double u = i * 5.7, step = 127 + (15 - Math.Abs(i)) * 3.6;
                        double reach = step + Math.Abs(i) * 3;
                        var p = new Point(u, step);
                        var q = new Point(u + i * 3, reach);
                        var end = new Point(q.X, reach + 25 + ((i + 15) * 41 + side * 23) % 121);
                        using var alpha = dc.PushOpacity(i % 7 == 0 ? .64 : .32);
                        var pen = new Pen(i % 7 == 0 ? Brush(a) : trace, i % 7 == 0 ? 1.35 : .9);
                        dc.DrawLine(pen, new(u, 99), p);
                        dc.DrawLine(pen, p, q);
                        dc.DrawLine(pen, q, end);
                        dc.DrawEllipse(null, pen, end, 2.1, 2.1);
                    }
                }
            }
            Bloom(dc, Glow((0, "ff04070d"), (.64, "e004070d"), (1, "0004070d")), 0, 34, 217, 126, light ? .45 : 1);
            // Stacked ceramic carrier and stepped machined heat spreader.
            void Plate(double size, int y, int depth, double radius, IBrush face, string edge, IBrush side)
            {
                for (int i = depth; i >= 0; i--)
                {
                    using var plane = dc.PushTransform(Plane(y + i));
                    dc.DrawRectangle(i == 0 ? face : side, i == 0 ? new Pen(Brush(edge), 1.2) : null, new Rect(-size, -size, size * 2, size * 2), radius, radius);
                }
            }
            var graphite = Fade("#242b37", "#10131a");
            var wall = Linear(-108, 0, 110, 0, (0, "080b11"), (.12, "394554"), (.55, "142133"), (.98, "354457"), (1, "0e141e"));
            Plate(105, 17, 7, 9, graphite, "#566374", wall);
            Plate(99, 13, 3, 7, Brush("#232e3b"), "#97a8c0", graphite);
            using (dc.PushTransform(Plane(12)))
            {
                var pin = Fade("#67849e", "#d4e4f2");
                for (int side = 0; side < 4; side++)
                {
                    using var turn = dc.PushTransform(Matrix.CreateRotation(side * Math.PI / 2));
                    for (int i = -15; i <= 15; i++)
                    {
                        double x = i * 5.7;
                        dc.DrawRectangle(pin, null, new Rect(x - 1.6, 89, 3.2, 8), .8, .8);
                        dc.DrawRectangle(Brush("#080d15"), null, new Rect(x - 1.6, 81, 3.2, 6));
                    }
                    dc.DrawEllipse(null, new Pen(Brush("#8092a7"), 1.3), new(92, 92), 3, 3);
                }
            }
            Plate(87, 6, 6, 6, Fade(a, b), "#8cabc5", graphite);
            Plate(83, 1, 5, 6, graphite, "#647487", Fade(a, b));
            Plate(80, -15, 15, 7, graphite, "#9baec0", wall);
            var metal = Linear(-76, -76, 78, 72, (0, "6b8095"), (.045, "41566f"), (.33, "263142"), (.6, "19212d"), (.92, "323e51"), (1, "536377"));
            Plate(77, -18, 3, 6, metal, "#98a9ba", graphite);
            using var top = dc.PushTransform(Plane(-18));
            dc.DrawRectangle(null, new Pen(Brush("#70687d95"), 1), new Rect(-72, -72, 144, 144), 4, 4);
            dc.DrawEllipse(Brush("#b5c7d6"), null, new(-63, -63), 2, 2);
            using (var mark = dc.PushTransform(Matrix.CreateTranslation(-59, -60) * Matrix.CreateScale(.85, .85)))
            {
                var arc = new StreamGeometry();
                using (var path = arc.Open())
                {
                    path.BeginFigure(new(67, 18.5), false);
                    path.ArcTo(new(102, 54), new Size(44.5, 44.5), 0, true, SweepDirection.CounterClockwise);
                    path.EndFigure(false);
                }
                var iridescent = Linear(16, 23, 99, 102, (0, "d6f6ff"), (.3, "91cfff"), (.75, "d2c2ff"), (1, "ffc4df"));
                dc.DrawGeometry(null, new Pen(iridescent, 11, lineCap: PenLineCap.Round), arc);
                dc.DrawGeometry(Brush("#acdfff"), null, left);
                dc.DrawGeometry(Brush("#e6dfff"), null, right);
                dc.DrawGeometry(Brush("#ffcee6"), null, star);
            }
            for (int i = 0; i < 16; i++)
                dc.DrawRectangle(Brush("#8193a6"), null, new Rect(24 + i * 2.6, 57, 1, 7 - i % 3));
        }
    }
}
