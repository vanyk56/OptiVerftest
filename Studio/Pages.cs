using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.Platform.Storage;
using Opti;
using System.Diagnostics;
using System.Text.Json;
namespace Studio;

public partial class Shell
{
    string Label(Tweak t) => t.Id switch
    {
        "rust.game-mode-on" or "gaming.mode" => L("Игровой режим", "Game Mode"),
        "rust.gpu-preference" => L("Видеокарта для Rust", "Graphics for Rust"),
        "rust.fso-off" => L("Полноэкранный режим", "Fullscreen mode"),
        "rust.hags-on" => L("Планирование графики", "GPU scheduling"),
        "rust.nagle-off" => L("Отправка пакетов TCP", "TCP packets"),
        _ => Manual.FirstOrDefault(c => c.Id == t.Id)?.Title ?? (cfg.English ? t.En ?? t.Title : t.Title)
    };
    string Description(Tweak t) => t.Id switch
    {
        "rust.game-mode-on" or "gaming.mode" => L("Windows отдаст игре приоритет при распределении ресурсов.", "Give the game priority when allocating system resources."),
        "rust.gpu-preference" => L("На компьютере с двумя видеокартами Windows будет выбирать для Rust более производительную.", "Prefer the faster graphics processor for Rust on dual-GPU computers."),
        "rust.fso-off" => L("Отключает оптимизацию полноэкранного режима только для Rust. Переключение между окнами может замедлиться.", "Disable fullscreen optimizations for Rust. Switching windows may take longer."),
        "rust.hags-on" => L("Передаёт видеокарте управление очередью задач во всей системе. Нужны совместимый драйвер и перезагрузка.", "Let the GPU schedule tasks system-wide. Requires driver support and a restart."),
        "rust.nagle-off" => L("Мелкие пакеты TCP будут отправляться сразу. На основной игровой трафик Rust по UDP это не влияет.", "Send small TCP packets immediately. This has no effect on Rust’s main UDP traffic."),
        "ai-recall.copilot" => L("Кнопка помощника исчезнет с панели задач. Само приложение останется.", "Hide the assistant on the taskbar without uninstalling the app."),
        "ai-recall.history" => L("Запрещает Recall сохранять снимки экрана для вашей учётной записи, если Windows поддерживает эту политику.", "Block Recall snapshots for your account on supported Windows editions."),
        "privacy.tips338389" => L("Windows перестанет предлагать советы по использованию системы.", "Hide tips on using Windows."),
        "privacy.tips338388" => L("В меню «Пуск» станет меньше рекомендованных приложений.", "Show fewer suggested apps in Start."),
        "privacy.tips338393" => L("В параметрах Windows станет меньше подсказок.", "Reduce suggestions in Windows Settings."),
        "privacy.ads" => L("Приложения не смогут использовать рекламный идентификатор для подбора рекламы.", "Prevent apps from using the advertising ID to personalize ads."),
        _ => Manual.FirstOrDefault(c => c.Id == t.Id)?.Help ?? (cfg.English ? t.DetailsEn ?? t.Description : t.Description)
    };
    string Friendly(string id) => id switch
    {
        QuickName => QuickLabel,
        "builtin.safe" => L("Базовые настройки", "Essentials"),
        "builtin.rust" => "Rust",
        "builtin.rust-competitive" => L("Rust для соревнований", "Competitive Rust"),
        "guard.rust" => "Game Guard",
        _ => db.Items.TryGetValue(id, out var item) ? Label(item) : db.Profiles.GetValueOrDefault(id)?.Name?.GetValueOrDefault(cfg.English ? "en" : "ru") ?? (id.StartsWith("user.") ? id[5..] : L("Изменения Windows", "Windows changes"))
    };
    string StatusText(string status) => status switch
    {
        "Applied" or "Verified" => L("Применено", "Applied"),
        "Restored" => L("Восстановлено", "Restored"),
        "Partial" => L("Частично восстановлено", "Partly restored"),
        "Corrupt" => L("Журнал повреждён", "Damaged journal"),
        "Conflict" or "RecoveryRequired" => L("Нужно проверить восстановление", "Check recovery"),
        "Unchanged" => L("Без изменений", "Unchanged"),
        _ => L("В процессе", "In progress")
    };
    string ExplainIssue(string issue)
    {
        if (issue.Contains("RustClient"))
            return L("Сначала выберите файл игры в разделе Rust.", "Select the game file in Rust first.");
        if (issue.Contains("питание"))
            return L("Подключите компьютер к сети питания.", "Connect the computer to AC power.");
        if (issue.Contains("Nagle"))
            return L("Сетевые параметры пропущены. Адаптер не выбран.", "Network settings skipped. No adapter selected.");
        if (issue.Contains("Конфликт"))
            return L("Две настройки требуют разных значений. Измените профиль.", "Two settings conflict. Edit this profile first.");
        if (issue.Contains("Совпадение"))
            return L("Повторяющиеся изменения объединены.", "Duplicate changes merged.");
        if (issue.Contains("отключён"))
            return L("Нужный набор отключён в настройках.", "A required pack is disabled.");
        return L("Не удалось проверить одно из условий. Подробности можно сохранить в отчёте.", "A requirement could not be verified. Save a report for more information.");
    }
    TextBlock Head(string s) => Txt(s, 18, Ink, true, true);
    void Section(string title, string text, params Control[] c) => Add(Card(Stack(12, Head(title), Hint(text), Stack(10, c))));
    void Confirm(string action, string info, Action yes)
    {
        var previous = page;
        Go(22);
        Section(action, info, Row(10, Btn(L("Подтвердить", "Confirm"), yes, true, 27), Btn(L("Отмена", "Cancel"), () => Go(previous))));
    }
    void PreviewProfile(string id) => Preview(id, db.Resolve(id));
    void PreviewOne(Tweak t, string? state = null) => Preview(t.Id, new() { { t.Id, state ?? t.Preferred } });
    void Preview(string id, Dictionary<string, string> entries)
    {
        Go(22);
        var target = body;
        var loading = Hint(L("Проверка условий…", "Checking conditions…"));
        Add(loading);
        _ = Run(async () =>
        {
            var p = await Task.Run(() => engine.Plan(id, entries));
            if (target != body)
                return;
            body.Children.Remove(loading);
            Add(GridOf("*,Auto", Head(Friendly(id)), Btn(L("Сохранить отчёт", "Save report"), () => Export("plan.json", p))));
            if (p.Reboot)
                Add(Txt(L("Потребуется перезагрузка. HAGS зависит от драйвера. Nagle затрагивает TCP, эффект в Rust не гарантирован.", "Reboot required. HAGS depends on drivers. Nagle only affects TCP."), 14, B, true, true));
            if (p.Steps.Any(s => s.Target.StartsWith("APPX|")))
                Add(Txt(L("При удалении данные приложения могут быть безвозвратно потеряны.", "Removing this app can permanently erase its data."), 15, B, true, true));
            foreach (var warning in p.Errors.Concat(p.Warnings).Select(ExplainIssue).Distinct())
                Add(Card(Txt(warning, 14, B, true, true)));
            foreach (var group in p.Steps.Where(s => s.Before != s.After).GroupBy(s => s.Id))
            {
                var t = db.Items[group.Key];
                var key = entries.GetValueOrDefault(t.Id, "ON");
                string action = key == t.Preferred ? Description(t) : StateLabel(key);
                if (t.Source != "OptiVerf" && t.States.Length > 1 && !t.Id.StartsWith("rust."))
                    action = StateLabel(key) + " · " + Description(t);
                Add(Card(GridOf("40,*", Glyph(27), Stack(5, Txt(Label(t), 16, Ink, true, true), Hint(action)))));
            }
            if (!p.Errors.Any() && p.Count > 0)
            {
                var apply = Btn(engine.Sim ? L("Применить в песочнице", "Apply in sandbox") : L("Применить изменения", "Apply changes"), () => { }, true, 27);
                apply.Click += async (_, _) => await Run(async () =>
                {
                    if (!ready)
                        throw new IOException("Recovery");
                    apply.IsEnabled = false;
                    try
                    {
                        var tx = await Task.Run(() => engine.Apply(p));
                        Go(4, StatusText(tx.Status));
                    }
                    catch { apply.IsEnabled = true; Notify(Failure); }
                });
                Add(Row(10, apply, Btn(L("Отмена", "Cancel"), () => Go(0))));
            }
            else if (p.Errors.Count == 0)
                Add(Head(L("Изменения не нужны", "No changes needed")));
        });
    }
    Control SettingLine(string name, Control action, string? help = null)
    {
        var heading = Txt(name, 15, Ink, true, true);
        var label = help == null ? Stack(0, heading) : Stack(6, heading, Hint(help));
        label.VerticalAlignment = VerticalAlignment.Center;
        return new Border { Child = GridOf("*,Auto", Margin(label, 0, 0, 24), action), BorderBrush = Brush(Line), BorderThickness = new(0, 1, 0, 0), Padding = new(4, 14), MinHeight = 68 };
    }
    void Group(string title, params Control[] rows)
    {
        var col = Stack(0, rows);
        var text = Txt(title, 16, Muted, true, true);
        text.VerticalAlignment = VerticalAlignment.Top;
        Add(GridOf("220,*", Margin(text, 0, 21, 20), Margin(col, 22)));
    }
    void Rust()
    {
        var exe = Input("RustClient.exe", cfg.Rust);
        var selected = Hint(string.IsNullOrEmpty(cfg.Rust) ? L("Поиск в библиотеках Steam", "Find in Steam libraries") : Path.GetFileName(cfg.Rust));
        var guid = Input(L("GUID адаптера для Nagle, необязательно", "Adapter GUID for Nagle, optional"), cfg.Adapter);
        void Save()
        {
            cfg.Rust = exe.Text?.Trim().Trim('"') ?? "";
            cfg.Adapter = guid.Text?.Trim() ?? "";
            db.Save();
        }
        var pick = Btn(L("Обзор…", "Browse…"), () => _ = Run(async () =>
        {
            var f = (await StorageProvider.OpenFilePickerAsync(new()
            {
                Title = "RustClient.exe",
                AllowMultiple = false
            })).FirstOrDefault();
            if (f != null)
            {
                exe.Text = f.TryGetLocalPath();
                selected.Text = Path.GetFileName(exe.Text);
                Save();
            }
        }));
        Group(L("Установка", "Installation"), new Border
        {
            BorderBrush = Brush(Line),
            BorderThickness = new(0, 1, 0, 0),
            Padding = new(4, 18),
            Child = GridOf("*,Auto", Stack(6, Txt(L("Файл игры", "Game file"), 15, Ink, true), selected), Row(8, pick, Btn(L("Найти в Steam", "Find in Steam"), () => { exe.Text = ""; Save(); Go(1); })))
        });
        Group(L("Профиль Windows", "Windows profile"),
            SettingLine(L("Игровой режим и видеокарта", "Game Mode and graphics"), Btn(L("Посмотреть план", "Review plan"), () => PreviewProfile("builtin.rust"), true),
                L("Для Rust будет выбрана производительная видеокарта. Подключите питание. Совместимость с античитом не проверена.", "Prefer the faster GPU for Rust. Connect AC power. Anti-cheat compatibility has not been tested.")));
        if (cfg.Advanced)
            Group(L("Для соревнований", "Competitive"),
                SettingLine(L("Полноэкранный режим и графика", "Fullscreen and graphics"), Btn(L("Расширенный план", "Extended plan"), () => { Save(); PreviewProfile("builtin.rust-competitive"); }),
                  L("Потребуются точка восстановления и перезагрузка. Сетевые параметры меняются только при выборе адаптера.", "Requires a restore point and restart. Network changes require an adapter.")), guid);
        Group(L("Дополнительно", "More"),
            SettingLine(L("Настройки на время игры", "Temporary settings"), Link("Game Guard", () => Go(8), false, 26), L("Возвращает прежний план питания после выхода из игры.", "Restore your power plan when you exit the game.")),
            SettingLine(L("Сравнение производительности", "Performance comparison"), Link(Titles[9], () => Go(9), false, 26), L("Сопоставьте частоту кадров до и после изменений.", "Compare frame rates before and after the changes.")));
    }
    void Backup()
    {
        var search = Input(L("Поиск по истории", "Search history"));
        var list = Stack(10);
        var tx = engine.History();
        void Undo(string id) => Confirm(L("Откатить изменения", "Restore changes"), L("Исходные значения будут восстановлены в обратном порядке. Внешние изменения сохранятся.", "Restores in reverse order. External edits are preserved."), () => _ = Run(async () =>
        {
            var result = await Task.Run(() => engine.Rollback(id));
            Go(4, string.Join(", ", result.Select(x => StatusText(x.Status)).Distinct()));
        }));
        void Fill()
        {
            list.Children.Clear();
            foreach (var t in tx.Where(t => (Friendly(t.Name) + " " + StatusText(t.Status) + " " + t.Started.LocalDateTime.ToString("g")).Contains(search.Text ?? "", StringComparison.OrdinalIgnoreCase)))
            {
                var info = Stack(6, Txt(Friendly(t.Name), 15, Ink, true, true), Hint(StatusText(t.Status)));
                var actions = Row(10);
                if (t.Status is not ("Restored" or "Corrupt"))
                    actions.Children.Add(Btn(L("Откат", "Restore"), () => Undo(t.Id), false, 28));
                if (t.Status == "RecoveryRequired")
                    info.Children.Add(Hint(L("Часть значений не удалось вернуть. Сохраните отчёт для проверки.", "Some values could not be restored. Save a report to review them.")));
                list.Children.Add(new Border
                {
                    Padding = new(4, 15),
                    BorderThickness = new(0, 1, 0, 0),
                    BorderBrush = Brush(Line),
                    Child = GridOf("210,*,Auto", Hint(t.Started.LocalDateTime.ToString(cfg.English ? "yyyy-MM-dd   HH:mm" : "dd.MM.yyyy   HH:mm")), info, actions)
                });
            }
        }
        var tools = Row(10, Btn(L("Откатить всё", "Restore all"), () => Undo("all"), false, 28), Btn(L("Экспорт JSON", "Export JSON"), () => Export("history.json", tx)));
        tools.Children[0].IsEnabled = tx.Any(t => t.Status is not ("Restored" or "Corrupt"));
        Add(GridOf("*,Auto", Hint(L("Здесь сохраняются исходные значения параметров перед изменением.", "Original values are saved here before each change.")), tools));
        if (!engine.Sim)
            Add(Btn(L("Создать точку восстановления Windows", "Create Windows restore point"), () => _ = Run(async () => { await Task.Run(Opti.Windows.RestorePoint); Notify(L("Точка создана", "Restore point created")); })));
        if (tx.Length == 0)
            Add(Divider(), Margin(Txt(L("Изменений пока нет", "No changes yet"), 18, Muted), 0, 34));
        else
        {
            Add(search, list);
            search.TextChanged += (_, _) => Fill();
            Fill();
        }
    }
    void Export(string name, object value) => _ = Run(async () =>
    {
        var dest = await StorageProvider.SaveFilePickerAsync(new()
        {
            SuggestedFileName = name
        });
        if (dest?.TryGetLocalPath() is string path)
        {
            Files.Save(path, value);
            Notify(L("Файл сохранён", "File saved"));
        }
    });
    void Profiles()
    {
        Add(Row(10, Btn(L("Создать", "New"), () => Go(23), true, 29), Btn(L("Импорт", "Import"), () => Import(true))));
        foreach (var p in db.Profiles.Values)
        {
            var name = Friendly(p.Id);
            var buttons = Row(8, Btn(L("План", "Plan"), () => PreviewProfile(p.Id), true), Btn(L("Копия", "Copy"), () => { Go(23); edit.Text = Files.Encode(new Profile("user.copy", db.Resolve(p.Id))); }), Btn("JSON", () => Export(p.Id + ".ovprofile.json", new Profile("user.copy", db.Resolve(p.Id)))));
            if (p.Id.StartsWith("user."))
            {
                buttons.Children.Add(Btn(L("Изменить", "Edit"), () => { Go(23); edit.Text = Files.Encode(p); }));
                buttons.Children.Add(Btn(L("Удалить", "Delete"), () => Confirm("Delete", p.Id, () => { db.Delete(p.Id); Go(6); })));
            }
            Add(Card(GridOf("*,Auto", Stack(7, Head(name), Hint(L("Настроек в профиле", "Settings in profile") + "  " + db.Resolve(p.Id).Count)), buttons)));
        }
    }
    TextBox edit = null!;
    void Editor()
    {
        edit = Input("JSON", Files.Encode(new Profile("user.personal", db.Resolve("safe"))));
        edit.AcceptsReturn = true;
        edit.MinHeight = 260;
        edit.TextWrapping = TextWrapping.Wrap;
        Section(L("Редактор профиля", "Profile editor"), L("ID начинается с user. Используйте существующие идентификаторы настроек и их состояния.", "Start ID with user. Use existing tweak IDs and states."), edit, Btn(L("Сохранить", "Save"), () => { db.Install(Files.Parse<Profile>(edit.Text!)); Go(6); }, true));
    }
    void Import(bool profile) => _ = Run(async () =>
    {
        var path = (await StorageProvider.OpenFilePickerAsync(new()
        {
            Title = "JSON"
        })).FirstOrDefault()?.TryGetLocalPath();
        if (path == null)
            return;
        if (profile)
            db.Install(Files.Read<Profile>(path));
        else
            db.LoadCustom(path, true);
        Go(page, L("Импорт завершён", "Imported"));
    });
    void Packs()
    {
        Add(Row(10, Btn(L("Импортировать твик", "Import tweak"), () => Import(false), true),
            Btn(L("Создать твик", "Create tweak"), () =>
            {
                Go(20);
                var template = db.Items["gaming.mode"] with
                {
                    Id = "user.mode",
                    Source = "User",
                    Pack = "user",
                    Risk = "Review"
                };
                var input = Input("JSON", Files.Encode(template));
                input.AcceptsReturn = true;
                input.TextWrapping = TextWrapping.Wrap;
                input.Height = 260;
                var panel = Stack(10, Head(L("Редактор твика", "Tweak editor")), Hint(L("Разрешены только известные цели и значения HKCU. Измените идентификатор и название.", "Only known HKCU targets and values are allowed. Change the ID and title.")), input, Row(10,
                    Btn(L("Проверить", "Validate"), () =>
                    {
                        var copy = new Catalog(engine.Root);
                        copy.AddCustom(Files.Parse<Tweak>(input.Text!), false);
                        Notify(L("Проверка пройдена", "Valid"));
                    }),
                    Btn(L("Сохранить", "Save"), () =>
                    {
                        db.AddCustom(Files.Parse<Tweak>(input.Text!), true);
                        Go(20, L("Сохранено", "Saved"));
                    }, true)));
                body.Children.Insert(2, Card(panel));
            })));
        string PackName(string name) => name switch
        {
            "ai-recall" => L("Функции ИИ", "AI features"),
            "core" => L("Проводник и система", "Explorer and system"),
            "privacy" => L("Конфиденциальность", "Privacy"),
            "performance" => L("Производительность", "Performance"),
            "appearance" => L("Внешний вид", "Appearance"),
            "gaming" => L("Игры", "Gaming"),
            "cleanup" => Titles[7],
            "network" => Titles[17],
            "security" => L("Безопасность", "Security"),
            "bios-safe" => "BIOS",
            "rust" => "Rust",
            "pbo" => "AMD PBO",
            "debloat" => L("Приложения", "Applications"),
            "services" => Titles[13],
            "power" => Titles[18],
            _ => L("Мои настройки", "My settings")
        };
        foreach (var g in db.Items.Values.GroupBy(x => x.Pack).OrderBy(g => g.Key))
        {
            bool off = cfg.Disabled.Contains(g.Key);
            Add(Card(GridOf("*,Auto", Head(PackName(g.Key)), Switch(PackName(g.Key), !off, on => { if (on) cfg.Disabled.Remove(g.Key); else cfg.Disabled.Add(g.Key); db.Save(); }))));
        }
    }
    void Preferences()
    {
        void Save()
        {
            db.Save();
            Go(5);
        }
        var theme = Row(12);
        var names = new[] { "Aurora", "Nebula", "Mono", "Mint", L("Светлая", "Light"), L("Контраст", "Contrast") };
        for (int i = 0; i < names.Length; i++)
        {
            int j = i;
            var button = Btn(names[i], () => { cfg.Theme = j; Save(); });
            button.Content = new Border
            {
                Child = j == cfg.Theme ? Glyph(27, j == 4 ? "#ffffff" : "#101114", 16) : null,
                Width = 40,
                Height = 27,
                CornerRadius = new(4),
                Background = Fade(colors[j][0], colors[j][1])
            };
            button.Padding = new(3);
            button.Background = Brushes.Transparent;
            button.BorderBrush = Brush(cfg.Theme == j ? Ink : "Transparent");
            ToolTip.SetTip(button, names[i]);
            theme.Children.Add(button);
        }
        var locale = new ComboBox { ItemsSource = new[] { "Русский", "English" }, SelectedIndex = cfg.English ? 1 : 0, MinWidth = 152 };
        locale.SelectionChanged += (_, _) => { if (locale.SelectedIndex >= 0) { cfg.English = locale.SelectedIndex == 1; Save(); } };
        Control Toggle(string title, bool initial, Action<bool> apply, string? explanation = null) => SettingLine(title, Switch(title, initial, apply), explanation);
        Group(L("Оформление", "Appearance"),
            SettingLine(L("Цветовая тема", "Color theme"), theme, names[cfg.Theme]),
            SettingLine(L("Язык", "Language"), locale),
            SettingLine(L("Анимация", "Animation"), Row(14, Link(L("Посмотреть заставку", "Play intro"), Intro), Switch(L("Анимация", "Animation"), cfg.Motion, on => { cfg.Motion = on; Save(); })), L("Заставка при запуске и подсветка переключателей.", "Startup animation and switch lighting.")));
        Group(L("Приложение", "Application"),
            Toggle(L("Продвинутый режим", "Advanced mode"), cfg.Advanced, on => { cfg.Advanced = on; Save(); }, L("Добавляет меню «Инструменты» и полный каталог Windows.", "Adds the Tools menu and the full Windows catalog.")),
            Toggle(L("При закрытии сворачивать в трей", "Minimize to tray on close"), cfg.Tray, on => { cfg.Tray = on; db.Save(); }),
            SettingLine(L("Наборы настроек", "Settings packs"), Link(L("Управление", "Manage"), () => Go(20), false, 26)));
        Group("OptiVerf 0.3.0", SettingLine(L("Данные хранятся на компьютере", "Your data stays on this PC"), Btn(L("Выход", "Exit"), () => { cfg.Tray = false; Close(); }), L("Предварительная версия без цифровой подписи.", "Unsigned preview build.")));
    }
    void MemoryPage()
    {
        memoryReading = Txt("—", 32, Ink, true);
        memoryPercent = Txt("—", 28, A, true);
        line = new Chart(samples, Brush(A), Brush(Line)) { Height = 208 };
        Add(GridOf("*,Auto", memoryReading, memoryPercent), line,
            GridOf("*,Auto", Hint(L("Загрузка физической памяти", "Physical memory usage")), Hint(L("Обновление каждые 2 секунды", "Updates every 2 seconds"))));
        MemoryTick(false);
        if (OperatingSystem.IsWindows())
            Inspect("memory");
    }
    void Clean()
    {
        var target = body;
        var progress = Hint(L("Сканирование…", "Scanning…"));
        Add(progress);
        _ = Run(async () =>
        {
            var candidates = await Task.Run(() => engine.Sim ? [] : Cleanup.Scan());
            if (body != target)
                return;
            progress.Text = L("Только незанятые .tmp старше 7 дней в корне LocalAppData\\Temp. Удаление необратимо.", "Only unused .tmp files older than 7 days directly in LocalAppData\\Temp. Permanent deletion.");
            var selected = new HashSet<Candidate>();
            var btn = Btn(L("Удалить выбранное", "Delete selected"), () =>
            {
                if (selected.Count == 0)
                    return;
                Confirm(L("Удалить файлы", "Delete files"), $"{selected.Count} · {selected.Sum(f => f.Bytes) / 1048576d:F2} MB", () => _ = Run(async () =>
                {
                    long bytes = await Task.Run(() => Cleanup.Delete(selected));
                    Go(7, $"{bytes} bytes");
                }));
            });
            Add(Head($"{candidates.Length}   /   {candidates.Sum(c => c.Bytes) / 1048576d:F2} MB"), btn);
            foreach (var f in candidates.Take(200))
            {
                var check = new CheckBox { Content = Path.GetFileName(f.FileName) + "   ·   " + f.Bytes };
                check.IsCheckedChanged += (_, _) => { if (check.IsChecked == true) selected.Add(f); else selected.Remove(f); };
                Add(check);
            }
        });
    }
    void GuardPage()
    {
        bool active = watch is { IsCompleted: false };
        var button = Btn(active ? L("Остановить", "Stop") : L("Включить Guard", "Arm Guard"), () =>
        {
            if (active)
            {
                guard?.Cancel();
                return;
            }
            if (engine.Sim || !ready)
                throw new InvalidOperationException("Windows only");
            guard = new();
            watch = Task.Run(() => new Guard(engine).Watch(guard.Token, s => Dispatcher.UIThread.Post(() => { guardState = s; if (status != null) status.Text = State(); })));
            Go(8);
            _ = Run(async () => { try { await watch; } finally { if (page == 8) Go(8); } });
        }, true, 16);
        Section("RustClient.exe   /   Rust.exe", L("От сети Guard включает схему высокой производительности и игровой режим. Откат через 5 секунд после выхода, при отключении питания или остановке Guard. Закрытие приложения завершает сессию.", "AC only. Temporarily sets High Performance and Game Mode. Reverts 5 seconds after exit, on battery or Guard shutdown. Keep Studio open."), button);
        Section(L("База приложений", "Application database"), "OpenBoosterX · 11 813 · MIT", Filter(Files.Resource<JsonElement[]>("NameExeList.json").Select(x => x.GetProperty("Profile") + " · " + x.GetProperty("Exe")).ToArray()));
    }
    Control Filter(string[] rows)
    {
        var search = Input(L("Поиск", "Search"));
        var data = Stack(6);
        int limit = 50;
        void Fill()
        {
            data.Children.Clear();
            var q = rows.Where(x => x.Contains(search.Text ?? "", StringComparison.OrdinalIgnoreCase)).ToArray();
            data.Children.Add(Hint(q.Length.ToString()));
            foreach (var r in q.Take(limit))
                data.Children.Add(Card(Hint(r), 12));
            if (q.Length > limit)
                data.Children.Add(Btn(L("Ещё", "More"), () => { limit += 50; Fill(); }));
        }
        Fill();
        search.TextChanged += (_, _) => { limit = 50; Fill(); };
        return Stack(10, search, data);
    }
    void Inspect(string what)
    {
        var dest = body;
        var loading = Hint(L("Чтение…", "Loading…"));
        Add(loading);
        _ = Run(async () =>
        {
            var rows = await Task.Run(() => what == "pbo" ? [Machine.Pbo()] : Machine.Inventory(what));
            if (dest != body)
                return;
            dest.Children.Remove(loading);
            if (what == "memory")
            {
                Add(Margin(Head(L("Модули памяти", "Memory modules")), 0, 20));
                foreach (var module in rows)
                    Add(Divider(), Hint(module));
                return;
            }
            if (what == "apps")
            {
                Section(L("Удаление для текущего пользователя", "Current-user removal"), L("Сначала выберите соответствующий подписанный установщик .appx. Для отката сохраняются установщик и манифест. Данные приложения могут быть потеряны.", "Select a matching signed .appx first. Backup includes the installer and manifest. App data may be lost."));
                foreach (var item in db.Items.Values.Where(t => t.Enabled && t.Pack == "debloat" && rows.Any(row => row.StartsWith(t.Title + " ·"))))
                {
                    Add(Card(GridOf("*,Auto", Hint(item.Title), Row(8, Btn(".appx", () => _ = Run(async () =>
                    {
                        if (engine.Sim)
                            throw new InvalidOperationException("Windows only");
                        var file = (await StorageProvider.OpenFilePickerAsync(new()
                        {
                            Title = item.Title
                        })).FirstOrDefault()?.TryGetLocalPath();
                        if (file != null)
                            Notify(await Task.Run(() => Opti.Windows.CacheInstaller(item.Title, file)));
                    })), Btn(L("План", "Plan"), () => PreviewOne(item))))));
                }
            }
            if (what is "services" or "tasks" or "power" or "network")
            {
                foreach (var t in db.Items.Values.Where(x => x.Enabled && what switch { "services" => x.Steps[0].Kind.StartsWith("SERVICE"), "tasks" => x.Steps[0].Kind == "TASK", "network" => x.Steps[0].Kind == "TCP", _ => x.Steps[0].Kind is "POWER" or "CPU_AC" }))
                    Add(Btn(Label(t), () => PreviewOne(t)));
            }
            if (what == "services")
                rows = rows.Concat(Files.Resource<JsonElement[]>("allServices.json").Select(s => "OpenBoosterX · " + s.GetProperty("ServiceName"))).ToArray();
            Add(Filter(rows));
        });
    }
    void Hardware()
    {
        pc ??= Machine.Get();
        Section(pc.OS, pc.Cpu + "\n" + pc.Gpu + "\n" + pc.Board + "\n" + pc.Bios + "\n" + pc.Disk, Btn("JSON", () => Export("hardware.json", pc)));
        Section("LibreHardwareMonitor", L("Отдельный процесс. Доступ к датчикам может потребовать драйвер и конфликтовать с античитом. Закройте игры.", "Separate process. Hardware access may need a driver and conflict with anti-cheat. Close games first."), Btn(L("Считать датчики", "Read sensors"), () => _ = Run(async () =>
        {
            if (engine.Sim)
                throw new IOException("Windows only");
            var sensors = Files.Parse<JsonElement[]>(await Task.Run(Machine.Sensors));
            Add(Filter(sensors.Select(x => $"{x.GetProperty("device")} · {x.GetProperty("sensor")}   {x.GetProperty("value")}   {x.GetProperty("unit")}").ToArray()));
        })));
    }
    void Bios()
    {
        Section("BIOS / UEFI", pc?.Board + "\n" + pc?.Bios + "\n" + L("Только чтение. Перед изменениями в UEFI сохраните ключ восстановления BitLocker и профиль прошивки.", "Read only. Back up your BitLocker key and firmware profile before UEFI changes."));
        foreach (var t in db.Items.Values.Where(t => t.Pack == "bios-safe"))
            Section(t.Title, t.Description + " · " + t.Group);
    }
    void Bench()
    {
        var exe = Input("PresentMon.exe");
        var process = Input("Process", "RustClient.exe");
        var folder = Input("CSV", Path.Combine(engine.Root, "baseline"));
        Section("PresentMon", L("Путь к доверенной копии PresentMon и папка для нового CSV. Сохраняйте одинаковую сцену.", "Select a trusted PresentMon binary and destination folder. Repeat the same scene."), exe, process, folder, Btn(L("Записать 60 секунд", "Capture 60 seconds"), () => _ = Run(async () =>
        {
            if (engine.Sim)
                throw new IOException("Windows only");
            string path = exe.Text!, name = process.Text!, dir = folder.Text!;
            Notify(L("Идёт запись…", "Recording…"));
            var r = await Task.Run(() => Opti.Measure.Capture(path, name, 60, dir));
            Notify($"{r.Fps:F1} FPS   ·   1% low {r.Low1:F1}   ·   p99 {r.P99:F2} ms");
        })));
        var a = Input("A", Path.Combine(engine.Root, "baseline"));
        var b = Input("B", Path.Combine(engine.Root, "after"));
        var scene = Input(L("Сцена, сервер, онлайн, тикрейт, день вайпа", "Scene, server, players, tick rate, wipe day"));
        Section("A / B", L("Укажите две папки CSV. Минимум три прогона для каждого режима, одинаковые условия. Для Rust сравните baseline, safe и extended попарно.", "Choose two CSV folders. At least three runs per condition. For Rust compare baseline, safe and extended pairwise."), a, b, scene, Btn(L("Сравнить и сохранить отчёт", "Compare and save report"), () => _ = Run(async () =>
        {
            string x = a.Text!, y = b.Text!, s = scene.Text!, dest = Path.Combine(engine.Root, "reports", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            var r = await Task.Run(() => Opti.Measure.Folders(x, y, s));
            Opti.Measure.Report(r, dest);
            Notify($"{r.Verdict}  {r.DeltaPercent:F2}%   ·   95% CI [{r.Lower95:F2}, {r.Upper95:F2}]%\n{dest}");
        }), true, 34));
    }
}
