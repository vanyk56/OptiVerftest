using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.Media;
using System.Diagnostics;
namespace Studio;

public partial class Shell
{
    Action? dismiss;
    public void FirstVisit()
    {
        var marker = Path.Combine(engine.Root, "welcome");
        if (page == 0 && !File.Exists(marker) && string.IsNullOrEmpty(message))
        {
            try
            {
                File.WriteAllText(marker, "0.1");
                Intro();
            }
            catch (IOException) { }
        }
    }
    public void Intro()
    {
        if (Content is not Grid root || dismiss != null)
            return;
        var brand = Brand();
        var logo = new Viewbox { Child = brand, Width = 420, HorizontalAlignment = HorizontalAlignment.Center, Stretch = Stretch.Uniform };
        var caption = Txt(L("Настройки Windows и игровых профилей", "Windows settings and game profiles"), 17, Muted);
        caption.HorizontalAlignment = HorizontalAlignment.Center;
        var center = Stack(28, logo, caption);
        center.VerticalAlignment = VerticalAlignment.Center;
        var overlay = new Grid { Background = Brush(BG) };
        overlay.Children.Add(new Wave(Fade(A, B)));
        overlay.Children.Add(center);
        var skip = Btn(L("Пропустить", "Skip"), () => dismiss?.Invoke());
        skip.HorizontalAlignment = HorizontalAlignment.Right;
        skip.VerticalAlignment = VerticalAlignment.Bottom;
        skip.Margin = new(24);
        overlay.Children.Add(skip);
        Grid.SetRowSpan(overlay, 2);
        root.Children.Add(overlay);
        var watch = Stopwatch.StartNew();
        var tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
        dismiss = () => { tick.Stop(); root.Children.Remove(overlay); dismiss = null; };
        overlay.PointerPressed += (_, _) => dismiss?.Invoke();
        tick.Tick += (_, _) =>
        {
            double t = watch.Elapsed.TotalSeconds;
            if (cfg.Motion)
            {
                logo.Opacity = Math.Clamp(t * 2.7, 0, 1);
                logo.Width = 380 + 40 * Math.Min(1, t);
                caption.Opacity = Math.Clamp((t - .35) * 2.5, 0, 1);
                overlay.Opacity = Math.Clamp((2.3 - t) * 3, 0, 1);
            }
            if (t >= (cfg.Motion ? 2.3 : 1.0))
                dismiss?.Invoke();
        };
        tick.Start();
        skip.Focus();
    }
}
