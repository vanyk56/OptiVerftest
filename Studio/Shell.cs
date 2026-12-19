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
    static readonly string[][] colors = [["#95d4ff", "#efafd2"], ["#9eabff", "#e1b4ff"], ["#fbfcff", "#acb4c4"], ["#8bf4c2", "#8ad8ff"], ["#176297", "#9e337b"], ["#00ffff", "#ffff00"]];
    string A => colors[cfg.Theme][0]; string B => colors[cfg.Theme][1];
    bool light => cfg.Theme == 4;
    string BG => light ? "#f1f5fb" : cfg.Theme == 5 ? "#000000" : "#101114";
    string PanelBg => light ? "#ffffff" : cfg.Theme == 5 ? "#000000" : "#17181c";
    string Line => light ? "#c5ceda" : cfg.Theme == 5 ? "#ffffff" : "#2c2e34";
    string Muted => light ? "#425065" : cfg.Theme == 5 ? "#ffffff" : "#a4a8b2";
    string Ink => light ? "#14182a" : "#f4f5f7";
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
    Border Card(Control c, double pad = 18, IBrush? fill = null) => new() { Child = c, Background = fill ?? Brush(PanelBg), BorderBrush = Brush(Line), BorderThickness = new(1), CornerRadius = new(7), Padding = new(pad), ClipToBounds = true };
    Shape Glyph(int i, string? color = null, double size = 17) => new() { Data = Geometry.Parse(paths[i]), Width = size, Height = size, Stretch = Stretch.Uniform, Stroke = Brush(color ?? A), StrokeThickness = 1.55, StrokeLineCap = PenLineCap.Round, VerticalAlignment = V.Center };
    Button Btn(string label, Action click, bool primary = false, int icon = 0)
    {
        string c = primary ? (light ? "#ffffff" : "#0c1222") : Ink;
        var b = new Button { Background = primary ? Brush(A) : Brush(light ? "#ffffff" : "#202126"), Foreground = Brush(c), Padding = new(primary ? 19 : 14, 9), BorderBrush = primary ? null : Brush(Line), BorderThickness = new(primary ? 0 : 1), CornerRadius = new(6), VerticalAlignment = V.Center, HorizontalContentAlignment = H.Center, MinHeight = primary ? 44 : 34, Cursor = new Cursor(StandardCursorType.Hand) };
        var text = Txt(label, primary ? 14 : 13, c, primary);
        b.Content = icon == 0 ? text : Row(10, Glyph(icon, c, 15), text);
        AutomationProperties.SetName(b, label);
        b.Click += (_, _) => Safe(click);
        return b;
    }
    Button Link(string name, Action click, bool active = false, int icon = 0)
    {
        var b = Btn(name, click);
        b.Background = Brushes.Transparent;
        b.BorderBrush = null;
        b.MinHeight = 32;
        b.Padding = new(10, 6);
        string color = active ? Ink : Muted;
        var text = Txt(name, 14, color, active);
        b.Content = icon == 0 ? text : Row(9, Glyph(icon, color, 15), text);
        return b;
    }
    Border Divider(bool vertical = false) => new() { Background = Brush(Line), Height = vertical ? double.NaN : 1, Width = vertical ? 1 : double.NaN };
    TextBox Input(string placeholder, string value = "") => new() { Text = value, Watermark = placeholder, CornerRadius = new(5), FontSize = 14, Padding = new(12, 9), Background = Brush(light ? "#ffffff" : "#15161a"), Foreground = Brush(Ink), BorderBrush = Brush(Line) };
    ScrollViewer Scroll(Control child) => new() { Content = child, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    static Control Space(double width) => new Border { Width = width };
    static new T Margin<T>(T c, double l, double t = 0, double r = 0, double b = 0) where T : Control
    {
        c.Margin = new(l, t, r, b);
        return c;
    }
    ScrollViewer viewport = null!;
    int returnPage;
    int page; string? message; Machine? pc;
    StackPanel body = null!; TextBlock? ram, ramInfo, status;
    readonly List<double> samples = [];
    Chart? line;
    ProgressBar? loadBar;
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
    TextBlock? memoryReading, memoryPercent;
    void MemoryTick(bool record = true)
    {
        var (total, free) = Machine.Memory();
        if (total == 0)
            return;
        var used = (total - free) / (double)total;
        if (record || samples.Count == 0)
            samples.Add(used);
        if (samples.Count > 56)
            samples.RemoveAt(0);
        if (loadBar != null)
            loadBar.Value = used;
        if (ram != null)
            ram.Text = $"{used * 100:F0}%";
        if (ramInfo != null)
            ramInfo.Text = $"{(total - free) / 1073741824d:F1} / {total / 1073741824d:F1} " + L("ГБ", "GB");
        if (memoryPercent != null && memoryReading != null)
        {
            memoryReading.Text = ramInfo?.Text;
            memoryPercent.Text = ram?.Text;
        }
        line?.InvalidateVisual();
    }
    string[] Titles => [L("Обзор", "Overview"), "Rust", "Windows", L("Память", "Memory"), L("История", "History"), L("Настройки", "Settings"), L("Профили", "Profiles"), L("Очистка", "Cleanup"), "Game Guard", L("Замеры", "Measurements"), L("Оборудование", "Hardware"), "AMD PBO", "BIOS", L("Службы", "Services"), L("Задачи", "Tasks"), L("Автозагрузка", "Startup"), "Appx", L("Сеть", "Network"), L("Питание", "Power"), L("События", "Events"), L("Паки", "Packs"), L("Устройства", "Devices"), L("План изменений", "Review plan"), L("Новый профиль", "New profile")];
    Control Brand()
    {
        var logo = emblem = new Image { Source = new Bitmap(AssetLoader.Open(new Uri("avares://OptiVerf.Studio/logo.png"))), Width = 36, Height = 36 };
        var word = new Shape { Data = Geometry.Parse(string.Join(" ", paths.Take(8))), Fill = Brush(Ink), Width = 95, Height = 25, Stretch = Stretch.Uniform, VerticalAlignment = V.Center };
        return Row(5, logo, word);
    }
    Button Tool(int icon, string name, Action action, bool selected = false)
    {
        var b = Link(name, action);
        b.Width = 36;
        b.Height = 36;
        b.Padding = new(0);
        b.Content = icon == 23 ? new Border { Width = 12, Height = 1, Background = Brush(Muted) } : Glyph(icon, selected ? A : Muted, icon >= 23 && icon <= 25 ? 12 : 17);
        ToolTip.SetTip(b, name);
        return b;
    }
    void ShowTools(Button trigger)
    {
        var menu = new Flyout { Placement = PlacementMode.Bottom };
        StackPanel Links(string title, params int[] pages)
        {
            var links = Stack(1, Margin(Txt(title, 12, Muted, true), 10, 8, 0, 7));
            foreach (int i in pages)
            {
                var item = Link(Titles[i], () => { menu.Hide(); Go(i); }, i == page);
                item.HorizontalAlignment = H.Stretch;
                item.HorizontalContentAlignment = H.Left;
                item.MinHeight = 35;
                links.Children.Add(item);
            }
            return links;
        }
        menu.Content = GridOf("200,1,220",
             Stack(12, Links(L("Приложение", "App"), 6, 7, 9, 8), Divider(), Links(L("Этот компьютер", "This PC"), 10, 21, 11, 12)),
             Divider(true),
             Margin(Stack(12, Links("Windows", 13, 14, 15, 16), Divider(), Links(L("Система", "System"), 17, 18, 19, 20)), 16));
        menu.ShowAt(trigger);
    }
    Control Bar()
    {
        var tabs = Row(cfg.Advanced ? 2 : 10);
        int current = page == 22 ? returnPage : page;
        if (!cfg.Advanced && current >= 6)
            current = current switch
            {
                6 or 7 or 23 => 2,
                8 or 9 => 1,
                20 => 5,
                _ => 0
            };
        foreach (var i in new[] { 0, 2, 1, 3, 4, 6 })
        {
            if (i == 6 && !cfg.Advanced)
                continue;
            bool selected = i == 6 ? current >= 6 : i == current;
            var title = i == 6 ? L("Инструменты", "Tools") : Titles[i];
            Button button = null!;
            button = Link(title, () => { if (i == 6) ShowTools(button); else Go(i); }, selected);
            button.Height = 42;
            if (i == 6)
                button.Content = Row(7, Txt(title, 14, selected ? Ink : Muted, selected), new Border { Child = Glyph(26, Muted, 10), RenderTransform = new RotateTransform(90) });
            var tab = new Grid { Height = 63 };
            tab.Children.Add(button);
            if (selected)
                tab.Children.Add(new Border { Height = 2, Margin = new(9, 0), VerticalAlignment = V.Bottom, Background = Brush(A) });
            tabs.Children.Add(tab);
        }
        var buttons = Row(3, Tool(22, L("Обновить", "Refresh"), Refresh), Tool(17, Titles[5], () => Go(5), page == 5),
            Margin(new Border { Height = 19, Width = 1, Background = Brush(Line) }, 9, 0, 9), Tool(23, L("Свернуть", "Minimize"), () => WindowState = WindowState.Minimized),
            Tool(24, L("Развернуть", "Maximize"), Maximize), Tool(25, L("Закрыть", "Close"), Close));
        var bar = new Border
        {
            Child = GridOf(cfg.Advanced ? "157,Auto,*,Auto" : "180,Auto,*,Auto", Brand(), tabs, Space(1), buttons),
            Background = Brush(light ? "#ffffff" : "#0d0e11"),
            BorderBrush = Brush(Line),
            BorderThickness = new(0, 0, 0, 1),
            Padding = new(20, 0, 12, 0)
        };
        bar.PointerPressed += (_, e) => { if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) { if (e.ClickCount == 2) Maximize(); else BeginMoveDrag(e); } };
        return bar;
    }
    string State() => guardState != "Off" ? "Guard · " + guardState : engine.Sim ? L("Песочница", "Sandbox") : L("Локальный режим", "Local mode");
    void Maximize() => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    Control Footer()
    {
        status = Txt(State(), 12, Muted);
        ram = Txt("—", 12, Ink, true);
        ramInfo = Txt("—", 12, Muted);
        loadBar = new ProgressBar { Minimum = 0, Maximum = 1, Height = 4, MinHeight = 0, MinWidth = 0, Width = 100, Foreground = Brush(A), Background = Brush(Line), VerticalAlignment = V.Center };
        var left = Row(10, new Border { Width = 6, Height = 6, CornerRadius = new(3), Background = Brush(engine.Sim ? B : A) }, status,
           Margin(new Border { Height = 14, Width = 1, Background = Brush(Line) }, 6, 0, 6), Txt("OptiVerf  0.3.0", 12, Muted));
        var right = Row(12, Txt(L("ОЗУ", "RAM"), 12, Muted), ram, loadBar, ramInfo);
        return new Border { Child = GridOf("*,Auto", left, right), BorderBrush = Brush(Line), BorderThickness = new(0, 1, 0, 0), Padding = new(29, 0), Background = Brush(light ? "#ffffff" : "#0d0e11") };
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
        line = null;
        memoryReading = memoryPercent = null;
        body = Stack(index == 0 ? 0 : 16);
        if (index != 0 && index != 2)
        {
            var title = Txt(Titles[index], 29, Ink, true);
            Control header = index >= 22 ? GridOf("*,Auto", title, Link(L("Назад", "Back"), () => Go(index == 22 ? returnPage : 6), false, 28)) : title;
            body.Children.Add(Margin(header, 0, 0, 0, 9));
        }
        if (!string.IsNullOrEmpty(note))
            Notify(note);
        var main = viewport = Scroll(new Border { MaxWidth = 1350, Padding = index == 0 ? new Thickness(0) : new Thickness(46, 32, 46, 36), Child = body });
        var root = new Grid { RowDefinitions = new("64,*,38") };
        root.Children.Add(Bar());
        Grid.SetRow(main, 1);
        root.Children.Add(main);
        var footer = Footer();
        Grid.SetRow(footer, 2);
        root.Children.Add(footer);
        frame.Content = cfg.Scale == 1 ? root : new LayoutTransformControl { Child = root, LayoutTransform = new ScaleTransform(cfg.Scale, cfg.Scale) };
        MemoryTick(false);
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
        var included = new List<string>();
        if (ids.Contains("gaming.mode"))
            included.Add(L("игровой режим", "Game Mode"));
        if (ids.Contains("privacy.ads"))
            included.Add(L("без рекламного ID", "no ad ID"));
        if (ids.Any(i => i.StartsWith("privacy.tips")))
            included.Add(L("без подсказок", "no tips"));
        string summary = string.Join(" · ", included);
        if (summary.Length > 0)
            summary = char.ToUpper(summary[0]) + summary[1..];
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
        bool complete = ids.Length > 0 && count == ids.Length;
        var progress = Row(5);
        foreach (var check in checks.OrderByDescending(c => c.state == "Active"))
        {
            progress.Children.Add(new Border { Width = 21, Height = 4, CornerRadius = new(1), Background = Brush(check.state == "Active" ? A : light ? "#b2bccb" : "#393e47") });
        }
        var caption = Row(14, progress, Txt(L($"Применено {count} из {ids.Length}", $"{count} of {ids.Length} applied"), 13, Muted));
        var title = Txt(complete ? L("Система настроена", "System configured") : L("Настройка Windows", "Windows setup"), 36, Ink, true, true);
        var details = Txt(ids.Length == 0 ? L("Нет доступных рекомендаций", "No available recommendations") : summary, 15, Muted, false, true);
        details.LineHeight = 23;
        quick.MinHeight = 46;
        quick.Padding = new(22, 11);
        var text = Stack(10, caption, Margin(title, 0, 10), details, Margin(quick, 0, 16));
        text.VerticalAlignment = V.Center;
        var hero = new Grid { MinHeight = 316, ClipToBounds = true };
        var mask = new LinearGradientBrush
        {
            StartPoint = new(0, 0, RelativeUnit.Relative),
            EndPoint = new(1, 0, RelativeUnit.Relative),
            GradientStops = [new(Colors.Transparent, .47), new(Colors.Black, .61)]
        };
        hero.Children.Add(new Circuit(A, B, light, paths) { IsHitTestVisible = false, OpacityMask = mask });
        hero.Children.Add(GridOf("52*,48*", text, Space(0)));
        Add(hero, Divider());
        var all = Link(L("Все настройки", "All settings"), () => Go(2));
        all.Content = Row(9, Txt(L("Все настройки", "All settings"), 14, Muted), Glyph(26, Muted, 12));
        var shortcuts = Stack(0, Margin(GridOf("*,Auto", Head(L("Быстрый доступ", "Shortcuts")), all), 0, 0, 0, 10));
        foreach (var item in Manual.Take(3))
            shortcuts.Children.Add(ChoiceCard(item, true));
        var hardware = Stack(0, Margin(GridOf("*,Auto", Head(L("Компьютер", "Computer")), Tool(26, Titles[10], () => Go(10))), 0, 0, 0, 10));
        void Part(int icon, string name, string? value)
        {
            var label = Txt(value ?? "…", 14, Ink);
            if (value != null)
                ToolTip.SetTip(label, value);
            var row = GridOf("32,132,*", Glyph(icon, Muted, 16), Txt(name, 13, Muted), label);
            hardware.Children.Add(new Border { MinHeight = 59, Child = row, BorderThickness = new(0, 1, 0, 0), BorderBrush = Brush(Line) });
        }
        Part(18, L("Процессор", "Processor"), pc?.Cpu.Replace("AMD ", "").Replace("Intel(R) ", "").Split(" CPU")[0]);
        Part(19, L("Видеокарта", "Graphics"), pc?.Gpu.Replace("NVIDIA ", ""));
        Part(15, L("Память", "Memory"), pc == null ? null : $"{pc.Total / 1073741824d:F1} " + L("ГБ", "GB"));
        Part(20, L("Накопитель", "Storage"), pc?.Disk);
        var columns = GridOf("55*,1,45*", Margin(shortcuts, 0, 0, 36), Divider(true), Margin(hardware, 36));
        void Fit(Size viewportSize)
        {
            bool compact = viewportSize.Height < 655;
            var pad = viewportSize.Width < 1100 ? 34 : 48;
            text.Margin = new Thickness(pad, compact ? 12 : 30, 0, compact ? 12 : 30);
            title.FontSize = viewportSize.Width < 1100 ? 31 : 36;
            hero.MinHeight = Math.Clamp(viewportSize.Height - 335, 235, 316);
            columns.Margin = new Thickness(pad, compact ? 19 : 33, pad, compact ? 10 : 24);
        }
        Fit(viewport.Bounds.Size);
        viewport.SizeChanged += (_, ev) => Fit(ev.NewSize);
        Add(columns);
    }
}
class Chart(List<double> data, IBrush brush, IBrush line) : Control
{
    public override void Render(DrawingContext dc)
    {
        double w = Bounds.Width, h = Bounds.Height;
        for (int i = 0; i <= 4; i++)
            dc.DrawLine(new Pen(line, 1), new(0, h * i / 4), new(w, h * i / 4));
        for (int i = 0; i <= 11; i++)
            dc.DrawLine(new Pen(line, 1), new(w * i / 11, 0), new(w * i / 11, h));
        Point P(int i) => new(w * (1 - (data.Count - 1 - i) / 55.0), h * (1 - data[i]));
        if (data.Count == 0)
            return;
        var shape = new StreamGeometry();
        using (var path = shape.Open())
        {
            path.BeginFigure(new(P(0).X, h), true);
            for (int i = 0; i < data.Count; i++)
                path.LineTo(P(i));
            path.LineTo(new(w, h));
            path.EndFigure(true);
        }
        using (dc.PushOpacity(.12))
            dc.DrawGeometry(brush, null, shape);
        for (int i = 1; i < data.Count; i++)
            dc.DrawLine(new Pen(brush, 2), P(i - 1), P(i));
        dc.DrawEllipse(brush, null, P(data.Count - 1), 3, 3);
    }
}
