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
    string BG => light ? "#f1f5fb" : cfg.Theme == 5 ? "#000000" : "#090a11";
    string PanelBg => light ? "#ffffff" : cfg.Theme == 5 ? "#000000" : "#e5161822";
    string Line => light ? "#c5ceda" : cfg.Theme == 5 ? "#ffffff" : "#303340";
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
        var label = Row(14, Glyph(icon, active ? A : Muted), Txt(text, 14, active ? Ink : Muted, active));
        if (active)
        {
            b.Padding = new(0, 9);
            b.Content = Row(12, new Border { Width = 3, Height = 23, CornerRadius = new(2), Background = Fade(A, B) }, label);
        }
        else
            b.Content = label;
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
    int returnPage;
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
        Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        surface.Children.Add(frame);
        surface.Children.Add(outline);
        Opened += (_, _) => { mask = null; ShapeWindow(); };
        PropertyChanged += (_, ev) => { if (ev.Property == WindowStateProperty) ShapeWindow(); };
        surface.SizeChanged += (_, _) => ShapeWindow();
        ScalingChanged += (_, _) => ShapeWindow();
        Content = surface;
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
            if (dismiss != null)
            {
                k.Handled = true;
                return;
            }
            if (k.Key == Key.Escape)
                Go(0);
            if (k.Key == Key.R && page == 0)
                Intro();
            if (k.Key == Key.F5)
                Refresh();
            if (k.Key == Key.F3)
                Go(2);
        };
        AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (dismiss != null)
            {
                dismiss();
                e.Handled = true;
                return;
            }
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
            if (writing)
            {
                a.Cancel = true;
                return;
            }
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
        Closed += (_, _) => { timer.Stop(); dismiss?.Invoke(); };
        Go(0);
    }
    async void Refresh()
    {
        await Run(async () => { pc = await Task.Run(Machine.Get); Go(page); });
    }
    public async Task Start()
    {
        if (cfg.Motion)
            Intro();
        timer.Start();
        await Run(async () =>
        {
            string[] notes;
            try
            {
                notes = await Task.Run(engine.Recover);
            }
            catch (IOException) { notes = [L("Журнал занят. Обновите состояние перед применением.", "Journal busy. Refresh before applying.")]; }
            message = notes.Length > 0 || db.Warnings.Count > 0 ? L("Проверьте журнал восстановления и доступность настроек.", "Check recovery history and available settings.") : null;
            ready = true;
            Go(page, message);
            pc = await Task.Run(Machine.Get);
            if (page == 0 && !writing)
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
        var logo = emblem = new Image { Source = new Bitmap(AssetLoader.Open(new Uri("avares://OptiVerf.Studio/logo.png"))), Width = 37, Height = 37 };
        var word = new Shape { Data = Geometry.Parse(string.Join(" ", paths.Take(8))), Fill = Fade(A, B), Width = 107, Height = 27, Stretch = Stretch.Uniform, VerticalAlignment = V.Center };
        return Row(7, logo, word, Txt("v0.2", 12, Muted, true));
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
        return new Border { Child = panel, Padding = new(14, 24, 14, 18), Background = Brush(light ? "#edf3fc" : "#d50d121e"), BorderBrush = Brush(Line), BorderThickness = new(0, 0, 1, 0) };
    }
    public void Go(int index, string? note = null)
    {
        if (writing)
            return;
        int previousPage = page == 22 ? returnPage : page;
        page = index;
        RequestedThemeVariant = light ? ThemeVariant.Light : ThemeVariant.Dark;
        frame.Background = Brush(BG);
        Foreground = Brush(Ink);
        if (index == 22)
            returnPage = previousPage;
        var header = GridOf("*,Auto", Txt(Titles[index], 29, Ink, true), index >= 22 ? Btn(L("Назад", "Back"), () => Go(index == 22 ? returnPage : 6), false, 28) : Btn(L("Обновить", "Refresh"), Refresh, false, 22));
        body = Stack(index == 0 ? 13 : 16, Margin(header, 0, 0, 0, 7));
        if (!string.IsNullOrEmpty(note))
            Notify(note);
        var main = GridOf("207,*", Nav(), Scroll(Margin(body, 31, 30, 30, 30)));
        var root = new Grid { RowDefinitions = new("63,*") };
        root.Children.Add(Bar());
        Grid.SetRow(main, 1);
        root.Children.Add(main);
        if (!light && cfg.Theme != 5)
        {
            var backdrop = new Grid();
            backdrop.Children.Add(new Border { Background = Glow((0, "30" + A[1..]), (1, "00" + A[1..])), Margin = new(-610, -420, 500, 165) });
            backdrop.Children.Add(new Border { Background = Glow((0, "2b" + B[1..]), (1, "00" + B[1..])), Margin = new(565, 200, -540, -310) });
            Grid.SetRowSpan(backdrop, 2);
            root.Children.Insert(0, backdrop);
        }
        var dots = new Pattern(Brush(light ? "#cedaea" : "#242837"));
        Grid.SetRow(dots, 1);
        root.Children.Insert(root.Children.Count - 2, dots);
        frame.Content = cfg.Scale == 1 ? root : new LayoutTransformControl { Child = root, LayoutTransform = new ScaleTransform(cfg.Scale, cfg.Scale) };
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
        var checks = QuickIds.Select(id => db.Items[id]).Where(Available).Select(t => (t.Id, state: engine.Detect(t))).Where(pair => pair.state is "Active" or "Inactive").ToArray();
        var ids = checks.Select(x => x.Id).ToArray();
        var count = checks.Count(x => x.state == "Active");
        int score = scoreValue = ids.Length == 0 ? 0 : 100 * count / ids.Length;
        var meter = new Grid { Width = 126, Height = 126, HorizontalAlignment = H.Center };
        meter.Children.Add(ring = new Ring(score, Fade(A, B), Brush(light ? "#c7d7e8" : "#35455d")));
        scoreLabel = Txt(ids.Length == 0 ? "—" : score.ToString(), 39, Ink, true);
        scoreLabel.Foreground = Fade(A, B);
        scoreLabel.HorizontalAlignment = H.Center;
        var small = Txt(L("из 100", "of 100"), 12, Muted);
        small.HorizontalAlignment = H.Center;
        var digits = Stack(0, scoreLabel, small);
        digits.HorizontalAlignment = H.Center;
        digits.VerticalAlignment = V.Center;
        meter.Children.Add(digits);
        var included = new List<string>();
        if (ids.Contains("gaming.mode"))
            included.Add(L("игровой режим", "Game Mode"));
        if (ids.Contains("privacy.ads"))
            included.Add(L("без рекламного ID", "no advertising ID"));
        if (ids.Any(i => i.StartsWith("privacy.tips")))
            included.Add(L("без советов Windows", "no Windows tips"));
        string summary = string.Join(", ", included);
        if (summary.Length > 0)
            summary = char.ToUpper(summary[0]) + summary[1..] + ".";
        var info = Stack(7, Txt(L("Индекс оптимизации", "Optimization score"), 21, Ink, true, true), Hint(ids.Length == 0 ? L("Нет доступных рекомендаций", "No available recommendations") : summary));
        info.VerticalAlignment = V.Center;
        var hero = new Grid { MinHeight = 178 };
        var lines = Fade(A, B);
        lines.GradientStops.Insert(0, new(Color.Parse("#00" + A[1..]), 0));
        lines.GradientStops[1] = new(Color.Parse(A), .55);
        hero.Children.Add(new Wave(lines));
        var quick = Btn(QuickLabel, () => Quick(ids), true, 21);
        quick.IsEnabled = ready && ids.Length > 0 && count < ids.Length;
        if (ids.Length > 0 && count == ids.Length)
        {
            var last = engine.History().FirstOrDefault(t => t.Name == QuickName && t.Status is "Applied" or "Partial");
            if (last != null)
                quick = Btn(L("Отменить оптимизацию", "Undo optimization"), () => Commit(() => engine.Rollback(last.Id).Single()), true, 28);
            else
            {
                quick = Btn(L("Уже настроено", "Already set"), () => { }, false, 27);
                quick.IsEnabled = false;
            }
        }
        hero.Children.Add(Margin(GridOf("160,*,Auto", meter, Margin(info, 14, 0, 20), quick), 18, 18, 30, 18));
        var art = new Grid();
        if (cfg.Theme != 5)
            art.Children.Add(new Shimmer(A, B, cfg.Motion, light) { Opacity = .71, IsHitTestVisible = false });
        art.Children.Add(hero);
        Add(Card(art, 0, Brush(light ? "#f2f6ff" : cfg.Theme == 5 ? "#000000" : "#111424")));
        Control Tile(int i, string name, string value, string sub, string color) => Card(Stack(12, Row(9, Glyph(i, color), Txt(name, 13, Muted, true)), Stack(6, Txt(value, 16, Ink, true), Txt(sub, 12, Muted))), 17);
        var cpu = pc?.Cpu.Replace("AMD ", "").Replace("Intel(R) ", "").Split(" CPU")[0] ?? "—";
        var cards = GridOf("*,*,*,*", Tile(18, L("Процессор", "Processor"), cpu, L($"Потоков  {Environment.ProcessorCount}", $"Threads  {Environment.ProcessorCount}"), A), Tile(19, L("Видеокарта", "Graphics"), pc?.Gpu.Replace("NVIDIA ", "") ?? "—", L("Видеоадаптер", "Display adapter"), A), Tile(15, L("Оперативная память", "Memory"), pc == null ? "—" : $"{pc.Total / 1073741824d:F1} GB", pc == null ? "—" : $"{pc.Free / 1073741824d:F1} GB " + L("свободно", "free"), B), Tile(20, L("Накопитель", "Storage"), pc?.Disk ?? "—", L("Модель диска", "Drive model"), B));
        cards.ColumnSpacing = 14;
        Add(cards);
        Add(GridOf("*,Auto", Head(L("Быстрый доступ", "Shortcuts")), Btn(L("Все параметры Windows", "Windows settings"), () => Go(2), false, 14)));
        foreach (var item in Manual.Take(3))
            Add(ChoiceCard(item, true));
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
    public int Value { get; set; } = score;
    public override void Render(DrawingContext dc)
    {
        var score = Value;
        var p = new Point(63, 63);
        dc.DrawEllipse(null, new Pen(track, 9), p, 58, 58);
        Point P(double a, double r) => new(63 + r * Math.Cos(a + .75 * Math.PI), 63 + r * Math.Sin(a + .75 * Math.PI));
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
        dc.DrawGeometry(null, new Pen(brush, 9, lineCap: PenLineCap.Round), geo);
    }
}
class Wave(IBrush brush) : Control
{
    public override void Render(DrawingContext dc)
    {
        using var opacity = dc.PushOpacity(.23);
        double w = Bounds.Width, h = Bounds.Height;
        Point P(double x, double y) => new(w * (x - 239) / 947, h * (y - 159) / 188);
        for (int i = 0; i < 23; i++)
        {
            double k = i / 22.0;
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(P(556, 310 + 34 * k), false);
                ctx.CubicBezierTo(P(754, 273 + 86 * k), P(862, 386 - 48 * k), P(1040, 302 + 10 * k));
                ctx.CubicBezierTo(P(1099, 255 + 81 * k), P(1121, 246 + 16 * k), P(1186, 213 + 32 * k));
                ctx.EndFigure(false);
            }
            dc.DrawGeometry(null, new Pen(brush, .8), g);
        }
    }
}
