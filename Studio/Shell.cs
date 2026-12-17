using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Automation;
using Opti;
using Shape = Avalonia.Controls.Shapes.Path;
using H = Avalonia.Layout.HorizontalAlignment;
using V = Avalonia.Layout.VerticalAlignment;
using System.Diagnostics;
namespace Studio;

public partial class Shell : Window
{
    readonly Engine engine;
    Catalog db => engine.Catalog;
    Settings cfg => db.Settings;
    readonly string[] paths = Files.Resource<string[]>("icons.json");
    static readonly string[][] colors = [["#8ddcff", "#ffabd5"], ["#9eabff", "#e1b4ff"], ["#fbfcff", "#acb4c4"], ["#8bf4c2", "#8ad8ff"], ["#176297", "#9e337b"], ["#00ffff", "#ffff00"]];
    string A => colors[cfg.Theme][0]; string B => colors[cfg.Theme][1];
    bool light => cfg.Theme == 4;
    string BG => light ? "#f1f5fb" : cfg.Theme == 5 ? "#000000" : "#0b0d16";
    string PanelBg => light ? "#ffffff" : cfg.Theme == 5 ? "#000000" : "#ef161925";
    string Line => light ? "#c5ceda" : cfg.Theme == 5 ? "#ffffff" : "#343747";
    string Muted => light ? "#425065" : cfg.Theme == 5 ? "#ffffff" : "#acb7ce";
    string Ink => light ? "#14182a" : "#f3f6ff";
    string L(string ru, string en) => cfg.English ? en : ru;
    static IBrush Brush(string c) => Avalonia.Media.Brush.Parse(c);
    static LinearGradientBrush Fade(string a, string b) => new() { StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, .25, RelativeUnit.Relative), GradientStops = [new(Color.Parse(a), 0), new(Color.Parse(b), 1)] };
    TextBlock Txt(string s, double size = 14, string? color = null, bool bold = false, bool wrap = false) => new() { Text = s, FontSize = size, Foreground = Brush(color ?? Ink), FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal, VerticalAlignment = V.Center, TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis };
    TextBlock Hint(string s) => Txt(s, 13, Muted, false, true);
    static StackPanel Stack(double gap, params Control[] c)
    {
        var v = new StackPanel { Spacing = gap };
        foreach (var i in c)
            v.Children.Add(i);
        return v;
    }
    static StackPanel Row(double gap, params Control[] c)
    {
        var r = Stack(gap, c);
        r.Orientation = Orientation.Horizontal;
        r.VerticalAlignment = V.Center;
        return r;
    }
    static Grid GridOf(string columns, params Control[] c)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions(columns) };
        for (int i = 0; i < c.Length; i++)
        {
            Grid.SetColumn(c[i], i);
            g.Children.Add(c[i]);
        }
        return g;
    }
    Border Card(Control c, double pad = 18, IBrush? fill = null) => new() { Child = c, Background = fill ?? Brush(PanelBg), BorderBrush = Brush(Line), BorderThickness = new(1), CornerRadius = new(17), Padding = new(pad), ClipToBounds = true };
    Shape Glyph(int i, string? color = null, double size = 17) => new() { Data = Geometry.Parse(paths[i]), Width = size, Height = size, Stretch = Stretch.Uniform, Stroke = Brush(color ?? A), StrokeThickness = 1.55, StrokeLineCap = PenLineCap.Round, VerticalAlignment = V.Center };
    Button Btn(string label, Action click, bool primary = false, int icon = 0)
    {
        string c = primary ? (light ? "#ffffff" : "#0c1222") : Ink;
        var b = new Button { Background = primary ? Fade(A, B) : Brush(light ? "#eff3fa" : "#242836"), Foreground = Brush(c), Padding = new(primary ? 19 : 14, 9), BorderBrush = primary ? null : Brush(Line), BorderThickness = new(primary ? 0 : 1), CornerRadius = new(11), VerticalAlignment = V.Center, HorizontalContentAlignment = H.Center, MinHeight = primary ? 44 : 34, Cursor = new Cursor(StandardCursorType.Hand) };
        var text = Txt(label, 13, c, true);
        b.Content = icon == 0 ? text : Row(10, Glyph(icon, c, 15), text);
        AutomationProperties.SetName(b, label);
        b.Click += (_, _) => Safe(click);
        return b;
    }
    Button Flat(string text, Action click, int icon = 0, bool active = false)
    {
        var b = Btn(text, click, false, icon);
        b.HorizontalAlignment = H.Stretch;
        b.HorizontalContentAlignment = H.Left;
        b.MinHeight = 44;
        b.Background = active ? Fade(light ? "#dceefa" : "#223349", light ? "#ffeafb" : "#2d273b") : Brush("Transparent");
        b.BorderBrush = active ? Brush(Line) : null;
        b.Foreground = Brush(active ? Ink : Muted);
        b.Content = Row(14, Glyph(icon, active ? A : Muted), Txt(text, 14, active ? Ink : Muted, active));
        return b;
    }
    TextBox Input(string placeholder, string value = "") => new() { Text = value, Watermark = placeholder, CornerRadius = new(9), FontSize = 14, Padding = new(12, 9), Background = Brush(light ? "#ffffff" : "#101422"), Foreground = Brush(Ink), BorderBrush = Brush(Line) };
    ScrollViewer Scroll(Control child) => new() { Content = child, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    static Control Space(double width) => new Border { Width = width };
    static new T Margin<T>(T c, double l, double t = 0, double r = 0, double b = 0) where T : Control
    {
        c.Margin = new(l, t, r, b);
        return c;
    }
    int page; string? message; Machine? pc;
    StackPanel body = null!; TextBlock? ram, ramInfo, status;
    readonly List<double> samples = [];
    Chart? line;
    CancellationTokenSource? guard; Task? watch;
    string guardState = "Off";
    bool ready, closing;
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(2) };
    public Shell(Engine e)
    {
        engine = e;
        Title = "OptiVerf • Studio";
        Width = 1220;
        Height = 804;
        MinWidth = 980;
        MinHeight = 680;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        SystemDecorations = SystemDecorations.None;
        CanResize = true;
        Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://OptiVerf.Studio/app.ico")));
        FontFamily = new FontFamily("Segoe UI, DejaVu Sans, sans-serif");
        KeyDown += (_, k) =>
        {
            if (dismiss != null && k.Key is Key.Escape or Key.Enter or Key.Space)
            {
                dismiss();
                k.Handled = true;
                return;
            }
            if (k.Key == Key.Escape)
                Go(0);
            if (k.Key == Key.F5)
                Refresh();
            if (k.Key == Key.F3)
                Go(2);
        };
        AddHandler(PointerPressedEvent, (_, e) =>
        {
            var point = e.GetPosition(this);
            if (WindowState == WindowState.Normal && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                WindowEdge? edge = (point.X < 5, point.X > Bounds.Width - 5, point.Y < 5, point.Y > Bounds.Height - 5) switch
                {
                    (true, _, true, _) => WindowEdge.NorthWest,
                    (true, _, _, true) => WindowEdge.SouthWest,
                    (_, true, true, _) => WindowEdge.NorthEast,
                    (_, true, _, true) => WindowEdge.SouthEast,
                    (true, _, _, _) => WindowEdge.West,
                    (_, true, _, _) => WindowEdge.East,
                    (_, _, true, _) => WindowEdge.North,
                    (_, _, _, true) => WindowEdge.South,
                    _ => null
                };
                if (edge.HasValue)
                {
                    e.Handled = true;
                    BeginResizeDrag(edge.Value, e);
                }
            }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        Closing += async (_, a) =>
        {
            if (closing)
                return;
            if (cfg.Tray && OperatingSystem.IsWindows())
            {
                a.Cancel = true;
                Hide();
                return;
            }
            if (watch is { IsCompleted: false })
            {
                a.Cancel = true;
                guard?.Cancel();
                try
                {
                    await watch;
                }
                catch { }
                closing = true;
                Close();
            }
        };
        timer.Tick += (_, _) => MemoryTick();
        Closed += (_, _) => timer.Stop();
        Go(0);
    }
    async void Refresh()
    {
        await Run(async () => { pc = await Task.Run(Machine.Get); Go(page); });
    }
    public async Task Start()
    {
        timer.Start();
        await Run(async () =>
        {
            string[] notes;
            try
            {
                notes = await Task.Run(engine.Recover);
            }
            catch (IOException) { notes = [L("Журнал занят. Обновите состояние перед применением.", "Journal busy. Refresh before applying.")]; }
            message = string.Join("\n", notes.Concat(db.Warnings));
            ready = true;
            Go(page, message);
            pc = await Task.Run(Machine.Get);
            if (page == 0)
                Go(0, message);
        });
    }
    void Safe(Action a)
    {
        try
        {
            a();
        }
        catch (Exception e) { Notify(e.Message); }
    }
    void Notify(string msg)
    {
        body.Children.Insert(0, Card(Txt(msg, 14, B, true, true), 14));
    }
    async Task Run(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception e) { Notify(e.Message); }
    }
    void MemoryTick()
    {
        var (total, free) = Machine.Memory();
        if (total == 0)
            return;
        var used = (total - free) / (double)total;
        samples.Add(used);
        if (samples.Count > 56)
            samples.RemoveAt(0);
        if (ram != null)
            ram.Text = used.ToString("P0");
        if (ramInfo != null)
            ramInfo.Text = $"{(total - free) / 1073741824d:F1} / {total / 1073741824d:F1} GB";
        line?.InvalidateVisual();
    }
    string[] Titles => [L("Обзор", "Overview"), "Rust", "Windows", L("Память", "Memory"), L("Бэкап", "Backup"), L("Настройки", "Settings"), L("Профили", "Profiles"), L("Очистка", "Cleanup"), "Game Guard", L("Замеры", "Measurements"), L("Оборудование", "Hardware"), "AMD PBO", "BIOS", L("Службы", "Services"), L("Задачи", "Tasks"), L("Автозагрузка", "Startup"), "Appx", L("Сеть", "Network"), L("Питание", "Power"), L("События", "Events"), L("Паки", "Packs"), L("Устройства", "Devices"), L("План изменений", "Review plan"), L("Новый профиль", "New profile")];
    static int[] icons = [12, 13, 14, 15, 16, 17, 29, 35, 16, 34, 18, 18, 31, 30, 29, 21, 31, 14, 21, 29, 31, 19];
    Control Brand()
    {
        var logo = new Image { Source = new Bitmap(AssetLoader.Open(new Uri("avares://OptiVerf.Studio/logo.png"))), Width = 37, Height = 37 };
        var word = new Shape { Data = Geometry.Parse(string.Join(" ", paths.Take(8))), Fill = Fade(A, B), Width = 107, Height = 27, Stretch = Stretch.Uniform, VerticalAlignment = V.Center };
        return Row(7, logo, word, Txt("v0.1", 12, Muted, true));
    }
    Control Bar()
    {
        Button Box(int icon, string name, Action a)
        {
            var b = Btn(name, a);
            b.Padding = new(10);
            b.Content = icon == 23 ? new Border { Width = 12, Height = 1, Background = Brush(Ink) } : Glyph(icon, Ink, 12);
            b.Background = null;
            b.BorderBrush = null;
            return b;
        }
        status = Txt(State(), 13, Muted, true);
        var tools = Row(6, Txt("●", 13, A), status, Space(5), Box(22, L("Заставка", "Intro"), Intro), Space(6), Box(23, "Minimize", () => WindowState = WindowState.Minimized), Box(24, "Maximize", Maximize), Box(25, "Close", Close));
        var bar = new Border { Child = GridOf("*,Auto", Brand(), tools), Background = Brush(light ? "#ffffff" : "#0d1019"), BorderBrush = Brush(Line), BorderThickness = new(0, 0, 0, 1), Padding = new(19, 0, 12, 0) };
        bar.PointerPressed += (_, e) => { if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) { if (e.ClickCount == 2) Maximize(); else BeginMoveDrag(e); } };
        return bar;
    }
    string State() => guardState != "Off" ? "Guard · " + guardState : engine.Sim ? L("Песочница", "Sandbox") : L("Локальный режим", "Local mode");
    void Maximize() => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    Control Nav()
    {
        var nav = Stack(7);
        void Add(int i) => nav.Children.Add(Flat(Titles[i], () => Go(i), icons[i], page == i));
        for (int i = 0; i < 5; i++)
            Add(i);
        if (cfg.Advanced)
        {
            nav.Children.Add(Margin(Txt(L("ИНСТРУМЕНТЫ", "TOOLS"), 11, Muted, true), 14, 15, 0, 4));
            for (int i = 6; i <= 21; i++)
                Add(i);
        }
        ram = Txt("—", 13, A, true);
        ramInfo = Txt("—", 13, Muted, true);
        line = new Chart(samples, Fade(A, B)) { Height = 40 };
        var live = Card(Stack(10, GridOf("*,Auto", Txt(L("Загрузка ОЗУ", "Memory"), 12, Muted, true), ram), line, ramInfo), 13);
        var bottom = Stack(12, live, new Border { Height = 1, Background = Brush(Line) }, Flat(Titles[5], () => Go(5), 17, page == 5));
        var panel = new Grid { RowDefinitions = new("*,Auto") };
        panel.Children.Add(Scroll(nav));
        Grid.SetRow(bottom, 1);
        panel.Children.Add(bottom);
        return new Border { Child = panel, Padding = new(14, 24, 14, 18), Background = Brush(light ? "#edf3fc" : "#101421"), BorderBrush = Brush(Line), BorderThickness = new(0, 0, 1, 0) };
    }
    public void Go(int index, string? note = null)
    {
        dismiss?.Invoke();
        page = index;
        RequestedThemeVariant = light ? ThemeVariant.Light : ThemeVariant.Dark;
        Background = Brush(BG);
        Foreground = Brush(Ink);
        var header = GridOf("*,Auto", Txt(Titles[index], 29, Ink, true), index >= 22 ? Btn(L("Назад", "Back"), () => Go(2), false, 28) : Btn(L("Обновить", "Refresh"), Refresh, false, 22));
        body = Stack(16, Margin(header, 0, 0, 0, 9));
        if (!string.IsNullOrEmpty(note))
            Notify(note);
        var main = GridOf("207,*", Nav(), Scroll(Margin(body, 31, 30, 30, 30)));
        var root = new Grid { RowDefinitions = new("63,*") };
        root.Children.Add(Bar());
        Grid.SetRow(main, 1);
        root.Children.Add(main);
        var dots = new Pattern(Brush(light ? "#cedaea" : "#252d41"));
        Grid.SetRow(dots, 1);
        root.Children.Insert(0, dots);
        Content = cfg.Scale == 1 ? root : new LayoutTransformControl { Child = root, LayoutTransform = new ScaleTransform(cfg.Scale, cfg.Scale) };
        MemoryTick();
        Safe(() =>
        {
            switch (index)
            {
                case 0:
                    Overview();
                    break;
                case 1:
                    Rust();
                    break;
                case 2:
                    CatalogPage();
                    break;
                case 3:
                    MemoryPage();
                    break;
                case 4:
                    Backup();
                    break;
                case 5:
                    Preferences();
                    break;
                case 6:
                    Profiles();
                    break;
                case 7:
                    Clean();
                    break;
                case 8:
                    GuardPage();
                    break;
                case 9:
                    Bench();
                    break;
                case 10:
                    Hardware();
                    break;
                case 11:
                    Inspect("pbo");
                    break;
                case 12:
                    Bios();
                    break;
                case 20:
                    Packs();
                    break;
                case 21:
                    Inspect("devices");
                    break;
                case 22:
                    break;
                case 23:
                    Editor();
                    break;
                default:
                    Inspect(new[] { "services", "tasks", "startup", "apps", "network", "power", "events" }[index - 13]);
                    break;
            }
        });
    }
    void Add(params Control[] controls)
    {
        foreach (var c in controls)
            body.Children.Add(c);
    }
    void Overview()
    {
        var checks = new[] { "gaming.mode", "privacy.ads", "privacy.tips338389", "gaming.dvr", "gaming.capture", "core.extensions", "privacy.sync", "appearance.transparency" }.Select(id => db.Items[id]).Select(t => (t, s: engine.Detect(t))).Where(x => x.s is "Active" or "Inactive" or "Partial").ToArray();
        var need = checks.Where(x => x.s != "Active").ToArray();
        int score = checks.Length == 0 ? 0 : 100 * (checks.Length - need.Length) / checks.Length;
        var meter = new Grid { Width = 126, Height = 126, HorizontalAlignment = H.Center };
        meter.Children.Add(new Ring(score, Fade(A, B), Brush(light ? "#c7d7e8" : "#35455d")));
        var digits = Stack(0, Txt(checks.Length == 0 ? "—" : score.ToString(), 39, Ink, true), Txt(L("из 100", "of 100"), 12, Muted));
        digits.HorizontalAlignment = H.Center;
        digits.VerticalAlignment = V.Center;
        meter.Children.Add(digits);
        var info = Stack(7, Txt(L("Индекс оптимизации", "Optimization score"), 20, Ink, true), Hint(L($"Выполнено рекомендаций  {checks.Length - need.Length} из {checks.Length}", $"Recommendations met  {checks.Length - need.Length} of {checks.Length}")));
        info.VerticalAlignment = V.Center;
        var hero = new Grid { MinHeight = 184 };
        hero.Children.Add(new Wave(Fade(A, B)));
        hero.Children.Add(Margin(GridOf("160,*,Auto", meter, Margin(info, 14), Btn(L("Быстрая оптимизация", "Quick optimization"), () => PreviewProfile("builtin.safe"), true, 21)), 18, 18, 30, 18));
        Add(Card(hero, 0, Fade(light ? "#d8edf8" : "#203044", light ? "#fae3f3" : "#38283e")));
        Control Tile(int i, string name, string value, string sub, string color) => Card(Stack(12, Row(9, Glyph(i, color), Txt(name, 13, Muted, true)), Stack(6, Txt(value, 16, Ink, true), Txt(sub, 12, Muted))), 17);
        var cpu = pc?.Cpu.Replace("AMD ", "").Replace("Intel(R) ", "").Split(" CPU")[0] ?? "—";
        var cards = GridOf("*,*,*,*", Tile(18, L("Процессор", "Processor"), cpu, L($"Потоков  {Environment.ProcessorCount}", $"Threads  {Environment.ProcessorCount}"), A), Tile(19, L("Видеокарта", "Graphics"), pc?.Gpu.Replace("NVIDIA ", "") ?? "—", L("Видеоадаптер", "Display adapter"), A), Tile(15, L("Оперативная память", "Memory"), pc == null ? "—" : $"{pc.Total / 1073741824d:F1} GB", pc == null ? "—" : $"{pc.Free / 1073741824d:F1} GB " + L("свободно", "free"), B), Tile(20, L("Накопитель", "Storage"), pc?.Disk ?? "—", Path.GetPathRoot(AppContext.BaseDirectory) ?? "—", B));
        cards.ColumnSpacing = 14;
        Add(cards);
        var list = Stack(2, Margin(Row(14, Txt(L("Рекомендации", "Recommendations"), 18, Ink, true), Txt(need.Length.ToString(), 15, B, true)), 0, 0, 0, 6));
        foreach (var x in need.Take(3))
        {
            var t = x.t;
            list.Children.Add(Margin(GridOf("20,*,110,Auto", Txt("●", 13, B), Txt(Label(t), 14, Ink, true), Txt(t.Pack, 13, Muted), Btn(L("Проверить", "Review"), () => PreviewOne(t))), 5, 10, 5, 10));
            if (x != need.Take(3).Last())
                list.Children.Add(new Border { Height = 1, Background = Brush(Line) });
        }
        if (need.Length == 0)
            list.Children.Add(Hint(checks.Length == 0 ? "—" : L("Все доступные рекомендации выполнены.", "All available recommendations met.")));
        Add(Card(list, 22));
    }
}
class Pattern(IBrush brush) : Control
{
    public override void Render(DrawingContext dc)
    {
        for (double x = 9; x < Bounds.Width; x += 16)
            for (double y = 8; y < Bounds.Height; y += 16)
                dc.DrawEllipse(brush, null, new(x, y), 1, 1);
    }
}
class Chart(List<double> data, IBrush brush) : Control
{
    public override void Render(DrawingContext dc)
    {
        Point P(int i) => new(i * Bounds.Width / Math.Max(1, data.Count - 1), Bounds.Height * (1 - data[i]));
        for (int i = 1; i < data.Count; i++)
            dc.DrawLine(new Pen(brush, 1.8), P(i - 1), P(i));
    }
}
class Ring(int score, IBrush brush, IBrush track) : Control
{
    public override void Render(DrawingContext dc)
    {
        var p = new Point(63, 63);
        dc.DrawEllipse(null, new Pen(track, 9), p, 58, 58);
        Point P(double a, double r) => new(63 - r * Math.Cos(a), 63 - r * Math.Sin(a));
        for (int i = 0; i < 60; i++)
            dc.DrawLine(new Pen(track, 1.5), P(i * Math.PI / 30, 48), P(i * Math.PI / 30, 50));
        if (score == 0)
            return;
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(P(0, 58), false);
            for (int i = 1; i <= score * 3; i++)
                ctx.LineTo(P(i * Math.PI / 150, 58));
            ctx.EndFigure(false);
        }
        dc.DrawGeometry(null, new Pen(brush, 9), geo);
    }
}
class Wave(IBrush brush) : Control
{
    public override void Render(DrawingContext dc)
    {
        using var opacity = dc.PushOpacity(.31);
        double w = Bounds.Width, h = Bounds.Height;
        for (int i = 0; i < 22; i++)
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(new(w * .34, h - 35 + 2 * i), false);
                ctx.CubicBezierTo(new(w * .64, h + 32 - 2 * i), new(w * .83, h - 63 + 3 * i), new(w + 10, h * .24 + i * 1.6));
                ctx.EndFigure(false);
            }
            dc.DrawGeometry(null, new Pen(brush, .8), g);
        }
    }
}
