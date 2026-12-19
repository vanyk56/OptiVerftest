using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Opti;
using System.Diagnostics;
namespace Studio;

public partial class Shell
{
    static readonly string[] QuickIds = ["gaming.mode", "privacy.ads", "privacy.tips338389", "privacy.tips338388", "privacy.tips338393"];
    const string QuickName = "studio.quick";
    bool writing;
    record Choice(string Id, string Title, string Help);
    Choice[] Manual => [
        new("gaming.dvr",L("Без записи клипов","Disable game clips"),L("Game Bar перестанет записывать новые клипы.","Stop Game Bar from recording gameplay. Existing clips stay on disk.")),
        new("performance.menu",L("Быстрые меню","Faster menus"),L("Подменю откроется через 150 мс после наведения.","Open submenus 150 ms after you point to them.")),
        new("core.extensions",L("Расширения файлов","File extensions"),L("Проводник покажет расширения вроде .pdf и .exe.","See endings like .pdf and .exe in File Explorer.")),
        new("privacy.recent",L("Скрыть недавние файлы","Hide recent files"),L("Документы исчезнут из списка недавних в меню «Пуск». Сами файлы сохранятся.","Keep documents out of the Start menu’s recent list without deleting files.")),
        new("performance.anim",L("Мгновенное сворачивание","Instant minimize"),L("Окна будут сворачиваться и разворачиваться без анимации.","Skip the animation when minimizing and restoring windows.")),
        new("appearance.transparency",L("Непрозрачные панели","Solid panels"),L("Фон меню «Пуск» и панели задач станет однотонным.","Give the taskbar and Start menu a solid background.")),
        new("appearance.dark",L("Тёмные приложения","Dark apps"),L("Приложения с поддержкой темы Windows перейдут на тёмный фон.","Use dark backgrounds in apps that follow the Windows theme.")),
        new("core.hidden",L("Скрытые файлы","Hidden files"),L("Проводник покажет скрытые файлы и папки. Защищённые системные файлы останутся скрыты.","Show hidden files and folders in Explorer. Protected system files stay hidden."))
    ];
    string QuickLabel => L("Быстрая оптимизация", "Quick optimization");
    bool Available(Tweak t) => t.Enabled && !cfg.Disabled.Contains(t.Pack) && t.Incompatible(engine.Host.Build) == null;
    string Failure => L("Не удалось применить настройки. Проверьте раздел «История» и обновите страницу.", "Could not apply settings. Check History and refresh the page.");
    void Commit(Func<Transaction> change, Action? refresh = null)
    {
        if (writing || !ready || dismiss != null)
            return;
        writing = true;
        var target = body;
        target.IsEnabled = false;
        _ = Run(async () =>
        {
            Transaction? result = null;
            try
            {
                result = await Task.Run(change);
            }
            catch (Exception) { /* Reload the verified state even if the provider failed. */ }
            finally { writing = false; target.IsEnabled = true; }
            if (refresh != null)
                refresh();
            else
                Go(page);
            if (result == null || result.Status == "RecoveryRequired")
                Notify(Failure);
        });
    }
    void Quick(string[] ids)
    {
        var entries = ids.ToDictionary(id => id, _ => "ON");
        Commit(() => engine.Apply(engine.Plan(QuickName, entries)));
    }
    void ChangeSetting(Tweak tweak, bool enable, string? expected, Action? refresh)
    {
        Commit(() =>
        {
            var plan = engine.Plan(tweak.Id, new() { { tweak.Id, enable ? "ON" : "OFF" } });
            if (plan.Errors.Count != 0 || plan.Steps.Count != 1 || plan.Steps[0].Before != expected)
                throw new IOException("Stale setting");
            if (!enable)
            {
                var current = plan.Steps[0];
                // Restore an absent key or a custom value instead of guessing its default.
                var owner = engine.History().FirstOrDefault(t => t.Steps.Any(s => s.Target == current.Target && s.Status != "Restored"));
                if (owner is { Temporary: false, Status: "Applied" or "Partial" } &&
                    owner.Steps.Any(s => s.Id == tweak.Id && s.Status == "Verified" && s.After == current.Before && s.Before != s.After))
                    return engine.Rollback(owner.Id, tweak.Id).Single();
            }
            return engine.Apply(plan);
        }, refresh);
    }
    ToggleSwitch Switch(string title, bool on, Action<bool> changed)
    {
        var toggle = new ToggleSwitch
        {
            IsChecked = on,
            OnContent = null,
            OffContent = null,
            MinWidth = 0,
            Width = 48,
            Cursor = new Cursor(StandardCursorType.Hand),
            VerticalAlignment = VerticalAlignment.Center
        };
        foreach (var suffix in new[] { "", "PointerOver", "Pressed" })
        {
            toggle.Resources["ToggleSwitchFillOn" + suffix] = Fade(A, B);
            toggle.Resources["ToggleSwitchKnobFillOn" + suffix] = Brush(light ? "#ffffff" : "#101523");
            toggle.Resources["ToggleSwitchFillOff" + suffix] = Brush(light ? "#e0e5ef" : "#363a49");
            toggle.Resources["ToggleSwitchStrokeOff" + suffix] = Brush(light ? "#758197" : "#64697a");
            toggle.Resources["ToggleSwitchKnobFillOff" + suffix] = Brush(light ? "#546077" : "#e6e9ff");
        }
        AutomationProperties.SetName(toggle, title);
        toggle.IsCheckedChanged += (_, _) => Safe(() => changed(toggle.IsChecked == true));
        return toggle;
    }
    Border ChoiceCard(Choice item, bool compact = false)
    {
        var t = db.Items[item.Id];
        string? expected = null;
        string Read()
        {
            if (!Available(t))
                return "NotApplicable";
            var p = engine.Plan(t.Id, new() { { t.Id, "ON" } }, inspect: true);
            if (p.Errors.Count != 0 || p.Steps.Count != 1)
                return "Unknown";
            expected = p.Steps[0].Before;
            return p.Count == 0 ? "Active" : "Inactive";
        }
        string state = Read();
        bool enabled = state == "Active";
        var desc = Hint(item.Help);
        var label = Txt(item.Title, compact ? 15 : 16, Ink, true, true);
        var names = Stack(6, label, desc);
        names.VerticalAlignment = VerticalAlignment.Center;
        var grid = new Grid();
        var box = new Border { Child = grid, BorderBrush = Brush(Line), BorderThickness = new(0, 1, 0, 0), ClipToBounds = true };
        var glow = new Shimmer(A, B, cfg.Motion && cfg.Theme != 5, light) { IsVisible = enabled, IsHitTestVisible = false };
        bool updating = false;
        void Paint(bool active)
        {
            glow.IsVisible = active;
            desc.Foreground = Brush(active && !light ? "#c1c6d0" : Muted);
            label.Foreground = Brush(active ? A : Ink);
        }
        Paint(enabled);
        ToggleSwitch toggle = null!;
        toggle = Switch(item.Title, enabled, on =>
        {
            if (updating || writing || !ready || dismiss != null || on == enabled)
                return;
            ChangeSetting(t, on, expected, () =>
            {
                string actual = Read();
                enabled = actual == "Active";
                updating = true;
                toggle.IsChecked = enabled;
                updating = false;
                toggle.IsEnabled = actual is "Active" or "Inactive";
                Paint(enabled);
            });
        });
        toggle.IsEnabled = ready && state is "Active" or "Inactive";
        if (state is not ("Active" or "Inactive"))
            desc.Text = L("Сейчас недоступно. Проверьте версию Windows и включённые наборы.", "Unavailable. Check your Windows version and enabled packs.");
        AutomationProperties.SetHelpText(toggle, item.Help);
        grid.Children.Add(glow);
        var row = GridOf("*,Auto", names, Margin(toggle, 18));
        row.Margin = new Thickness(10, 10, 5, 10);
        grid.Children.Add(row);
        box.MinHeight = compact ? 79 : 72;
        return box;
    }
    void CatalogPage()
    {
        string[] labels = [L("Все параметры", "All settings"), L("Быстродействие", "Games and speed"), L("Проводник", "File Explorer"), L("Оформление", "Appearance")];
        int[][] groups = [[0, 1, 2, 3, 4, 5, 6, 7], [0, 1, 4], [2, 3, 7], [5, 6]];
        var rail = Stack(4);
        var list = Stack(0);
        var options = Manual;
        void Select(int selected)
        {
            rail.Children.Clear();
            list.Children.Clear();
            for (int i = 0; i < labels.Length; i++)
            {
                int index = i;
                bool active = selected == i;
                var b = Link(labels[i], () => Select(index), active);
                b.HorizontalAlignment = HorizontalAlignment.Stretch;
                b.HorizontalContentAlignment = HorizontalAlignment.Left;
                b.Height = 40;
                b.Padding = new(14, 0);
                if (active)
                {
                    b.Background = Brush(light ? "#dceafa" : "#22262c");
                    b.Content = Txt(labels[i], 14, A, true);
                }
                rail.Children.Add(b);
            }
            rail.Children.Add(Margin(Divider(), 0, 17, 0, 13));
            void Shortcut(string title, Action click, int icon)
            {
                var b = Link(title, click, false, icon);
                b.HorizontalAlignment = HorizontalAlignment.Stretch;
                b.HorizontalContentAlignment = HorizontalAlignment.Left;
                b.Padding = new(14, 10);
                rail.Children.Add(b);
            }
            Shortcut(Titles[6], () => Go(6), 29);
            Shortcut(Titles[7], () => Go(7), 35);
            if (cfg.Advanced)
                Shortcut(L("Все настройки", "All settings catalog"), ExtendedCatalog, 30);
            foreach (int i in groups[selected])
                list.Children.Add(ChoiceCard(options[i]));
            Fit(viewport.Bounds.Height);
        }
        void Fit(double height)
        {
            foreach (var row in list.Children)
                row.MinHeight = height < 650 ? 63 : 72;
        }
        viewport.SizeChanged += (_, ev) => Fit(ev.NewSize.Height);
        Select(0);
        var left = Stack(26, Txt("Windows", 30, Ink, true), rail);
        Add(GridOf("235,*,Auto", left, Margin(list, 58, 0, 0), Space(0)));
    }
    string StateLabel(string key) => key switch
    {
        "ON" => L("Включить", "Enable"),
        "OFF" => L("Выключить", "Disable"),
        "DEFAULT" => L("По умолчанию", "Default"),
        "OPTIMAL" => L("Оптимально", "Optimal"),
        "BEST" => L("Максимум", "Maximum"),
        _ => key
    };
    void ExtendedCatalog()
    {
        Go(2);
        body.Children.Clear();
        var search = Input(L("Найти настройку", "Find a setting"));
        var references = new CheckBox { Content = L("Включая справку", "Include reference"), VerticalAlignment = VerticalAlignment.Center };
        var list = Stack(12);
        int limit = 16;
        void Fill()
        {
            var q = search.Text?.Trim() ?? "";
            list.Children.Clear();
            var data = db.Items.Values.Where(t => (references.IsChecked == true || t.Enabled) && $"{t.Title} {t.Id} {t.En} {t.Description} {t.Source} {t.Group} {t.Pack}".Contains(q, StringComparison.OrdinalIgnoreCase)).OrderByDescending(t => t.Source == "OptiVerf").ThenBy(t => t.Pack).ToArray();
            foreach (var t in data.Take(limit))
            {
                // Only built-in, single-value user settings can bypass review.
                if (Available(t) && t.Source == "OptiVerf" && t.Risk == "Safe" && t.Steps.Length == 1 &&
                    t.Steps[0].Target.StartsWith(@"REG|HKCU\") && t.Preferred == "ON" && t.States.Contains("OFF"))
                {
                    var item = Manual.FirstOrDefault(c => c.Id == t.Id) ?? new Choice(t.Id, Label(t), Description(t));
                    var tile = ChoiceCard(item, true);
                    if (t.States.Contains("DEFAULT"))
                    {
                        var reset = new MenuItem { Header = L("Вернуть значение по умолчанию", "Reset to default") };
                        reset.Click += (_, _) => PreviewOne(t, "DEFAULT");
                        tile.ContextMenu = new ContextMenu { ItemsSource = new[] { reset } };
                    }
                    list.Children.Add(tile);
                    continue;
                }
                var c = Stack(7, Head(Label(t)), Hint(Description(t)));
                if (Available(t) && t.States.Length > 0)
                {
                    var states = t.States;
                    var select = new ComboBox { ItemsSource = states.Select(StateLabel).ToArray(), SelectedIndex = Array.IndexOf(states, t.Preferred), MinWidth = 160, IsVisible = states.Length > 1 };
                    c.Children.Add(Row(10, select, Btn(L("Посмотреть план", "Review plan"), () => PreviewOne(t, states[select.SelectedIndex]), false, 29)));
                }
                else
                    c.Children.Add(Hint(t.Enabled ? L("Недоступно", "Unavailable") : L("Только справка", "Read only")));
                list.Children.Add(Card(c));
            }
            if (data.Length == 0)
                list.Children.Add(Hint(L("Ничего не найдено", "No matches")));
            if (data.Length > limit)
                list.Children.Add(Btn(L("Показать ещё", "More"), () => { limit += 16; Fill(); }));
        }
        search.TextChanged += (_, _) => { limit = 16; Fill(); };
        references.IsCheckedChanged += (_, _) => Fill();
        Add(GridOf("Auto,*,Auto", Btn(L("Основные", "Essentials"), () => Go(2)), Margin(search, 12, 0, 12), references), list);
        Fill();
    }

    sealed class Shimmer : Control
    {
        readonly IBrush blue, pink;
        readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(42) };
        readonly bool motion, light;
        public Shimmer(string a, string b, bool animate, bool isLight)
        {
            motion = animate;
            light = isLight;
            IBrush Spot(string color) => Glow((0, color[1..]), (.45, "80" + color[1..]), (1, "00" + color[1..]));
            blue = Spot(a);
            pink = Spot(b);
            timer.Tick += (_, _) => InvalidateVisual();
            AttachedToVisualTree += (_, _) => Sync();
            DetachedFromVisualTree += (_, _) => timer.Stop();
            PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) Sync(); };
        }
        void Sync()
        {
            if (motion && IsVisible && TopLevel.GetTopLevel(this) != null)
                timer.Start();
            else
                timer.Stop();
        }
        public override void Render(DrawingContext dc)
        {
            double w = Bounds.Width, h = Bounds.Height;
            double t = motion ? Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency : 0;
            double u = .5 - .5 * Math.Cos(Math.PI * t / 3.85), v = .5 - .5 * Math.Cos(Math.PI * (t + .6) / 4.15);
            Bloom(dc, blue, w * (.02 + .32 * u), h * u, w * .68, h * 1.7, light ? .11 : .125);
            Bloom(dc, pink, w * (.98 - .32 * v), h * (1 - v), w * .68, h * 1.7, light ? .095 : .1);
        }
    }
}
