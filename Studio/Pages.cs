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
    string Label(Tweak t) => cfg.English ? t.En ?? t.Title : t.Title;
    string Description(Tweak t) => cfg.English ? t.DetailsEn ?? t.Description : t.Description;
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
            var info = $"{id}   ·   " + L($"Изменений  {p.Count}   /   Проверено  {p.Steps.Count}", $"Changes  {p.Count}   /   Checked  {p.Steps.Count}");
            Add(Head(info));
            if (p.Reboot)
                Add(Txt(L("Потребуется перезагрузка. HAGS зависит от драйвера. Nagle затрагивает TCP, эффект в Rust не гарантирован.", "Reboot required. HAGS depends on drivers. Nagle only affects TCP."), 14, B, true, true));
            if (p.Steps.Any(s => s.Target.StartsWith("APPX|")))
                Add(Txt(L("При удалении данные приложения могут быть безвозвратно потеряны.", "Removing this app can permanently erase its data."), 15, B, true, true));
            foreach (var w in p.Errors.Concat(p.Warnings))
                Add(Card(Txt(w, 14, B, true, true)));
            foreach (var group in p.Steps.GroupBy(s => s.Id))
            {
                var t = db.Items[group.Key];
                var content = Stack(9, Head(Label(t)), Hint(Description(t)), Txt($"{t.Source}   /   {t.Pack}   /   {t.Risk}", 12, A));
                foreach (var s in group)
                {
                    content.Children.Add(Hint(s.Target));
                    content.Children.Add(Txt(s.Before + "    →    " + s.After, 14, s.Before == s.After ? Muted : B, true, true));
                }
                Add(Card(content));
            }
            if (!p.Errors.Any() && p.Count > 0)
            {
                var apply = Btn(engine.Sim ? L("Применить в песочнице", "Apply in sandbox") : L("Применить изменения", "Apply changes"), () => { }, true, 27);
                apply.Click += async (_, _) => await Run(async () =>
                {
                    if (!ready)
                        throw new IOException("Recovery");
                    apply.IsEnabled = false;
                    var tx = await Task.Run(() => engine.Apply(p));
                    Go(4, tx.Name + " · " + tx.Status);
                });
                Add(Row(10, apply, Btn(L("Отмена", "Cancel"), () => Go(0))));
            }
            else if (p.Errors.Count == 0)
                Add(Head(L("Изменения не нужны", "No changes needed")));
        });
    }
    void Rust()
    {
        var exe = Input("RustClient.exe", cfg.Rust);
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
                exe.Text = f.TryGetLocalPath();
        }));
        Section("Rust  /  Steam 252490", L("При пустом пути OptiVerf ищет игру в библиотеках Steam. Изменения выполняются только от сети. Файлы игры и память процесса не затрагиваются.", "Leave empty to search Steam libraries. AC power required. No game files or memory access."), GridOf("*,Auto", exe, Margin(pick, 10)), guid, Row(10, Btn(L("Сохранить", "Save"), () => { Save(); Go(1, L("Сохранено", "Saved")); }), Btn("Game Guard", () => { Save(); Go(8); }), Btn(Titles[9], () => Go(9))));
        Section(L("Безопасный профиль", "Safe profile"), L("Игровой режим и выбор GPU для одного приложения. Без перезагрузки. Совместимость с текущей версией EAC не проверена.", "Game Mode and per-app GPU. No reboot. Compatibility with current EAC is unverified."), Btn(L("Посмотреть план", "Review plan"), () => { Save(); PreviewProfile("builtin.rust"); }, true, 13));
        Section(L("Соревновательный", "Competitive"), L("Вручную. FSO может изменить Alt+Tab. HAGS требует перезагрузки. Nagle применяется только с GUID. Перед изменением HAGS требуется создание точки восстановления через UAC.", "Manual. FSO may affect Alt+Tab. HAGS needs reboot. Nagle requires GUID. Changing HAGS requires a restore point via UAC."), Btn(L("Расширенный план", "Extended plan"), () => { Save(); PreviewProfile("builtin.rust-competitive"); }));
    }
    void CatalogPage()
    {
        var search = Input(L("Поиск по названию, источнику, паку или ID", "Search titles, sources, packs or IDs"));
        var writable = new CheckBox { Content = L("Для применения", "Writable"), IsChecked = true, VerticalAlignment = VerticalAlignment.Center };
        var list = Stack(10);
        var count = Hint("");
        int limit = 24;
        void Fill()
        {
            var q = search.Text?.Trim() ?? "";
            list.Children.Clear();
            var data = db.Items.Values.Where(t => (writable.IsChecked != true || t.Enabled) && $"{t.Title} {t.Id} {t.En} {t.Description} {t.Source} {t.Group} {t.Pack} {t.Risk}".Contains(q, StringComparison.OrdinalIgnoreCase)).OrderByDescending(t => t.Source == "OptiVerf").ThenBy(t => t.Pack).ToArray();
            count.Text = $"{data.Length} / {db.Items.Count}";
            foreach (var t in data.Take(limit))
            {
                var more = Stack(8);
                bool open = false;
                var detail = Btn(L("Детали", "Details"), () =>
                {
                    more.Children.Clear();
                    open = !open;
                    if (!open)
                        return;
                    var state = Txt("…", 13, A, true);
                    more.Children.Add(state);
                    _ = Run(async () => state.Text = (await Task.Run(() => engine.Detect(t))) + "   " + t.Incompatible(engine.Host.Build));
                    more.Children.Add(Hint(Description(t)));
                    more.Children.Add(Hint(t.Id));
                    foreach (var s in t.Steps)
                        more.Children.Add(Hint(s.Target + "  ·  " + string.Join("  ", s.Values.Select(x => x.Key + "=" + x.Value))));
                    if (t.Enabled)
                    {
                        var panel = new WrapPanel();
                        foreach (var key in t.States)
                            panel.Children.Add(Margin(Btn(key, () => PreviewOne(t, key), key == t.Preferred), 0, 0, 8, 6));
                        more.Children.Add(panel);
                    }
                });
                string badge = t.Enabled ? t.Risk : L("Справка", "Reference");
                var name = Stack(6, Txt(Label(t), 15, Ink, true), Txt($"{t.Pack}   /   {t.Source}   /   {badge}", 12, Muted));
                list.Children.Add(Card(Stack(6, GridOf("*,Auto", name, detail), more), 15));
            }
            if (limit < data.Length)
                list.Children.Add(Btn(L("Показать ещё", "More"), () => { limit += 24; Fill(); }));
        }
        search.TextChanged += (_, _) => { limit = 24; Fill(); };
        writable.IsCheckedChanged += (_, _) => Fill();
        Add(Row(8, Btn(Titles[6], () => Go(6), true, 29), Btn(Titles[20], () => Go(20)), Btn(Titles[7], () => Go(7))), GridOf("*,Auto,Auto", search, Margin(writable, 15), Margin(count, 15)), list);
        Fill();
    }
    void Backup()
    {
        var search = Input(L("Поиск по истории", "Search history"));
        var list = Stack(10);
        var tx = engine.History();
        void Undo(string id) => Confirm(L("Откатить изменения", "Restore changes"), id + " · " + L("Исходные значения будут восстановлены в обратном порядке. Внешние изменения сохранятся.", "Restores in reverse order. External edits are preserved."), () => _ = Run(async () =>
        {
            var result = await Task.Run(() => engine.Rollback(id));
            Go(4, string.Join(", ", result.Select(x => x.Status)));
        }));
        void Fill()
        {
            list.Children.Clear();
            foreach (var t in tx.Where(t => Files.Encode(t).Contains(search.Text ?? "", StringComparison.OrdinalIgnoreCase)))
            {
                var diff = Stack(7);
                bool expanded = false;
                var btns = Row(10, Btn(L("Детали", "Details"), () =>
                {
                    expanded = !expanded;
                    diff.Children.Clear();
                    if (!expanded)
                        return;
                    diff.Children.Add(Hint(t.Id + " · " + t.User + " · " + t.Error));
                    foreach (var s in t.Steps)
                        diff.Children.Add(Hint($"{s.Id} · {s.Status}   {s.Error}\n{s.Target}\n{s.Before}  →  {s.After}"));
                }));
                if (t.Status is not ("Restored" or "Corrupt"))
                    btns.Children.Add(Btn(L("Откат", "Restore"), () => Undo(t.Id)));
                list.Children.Add(Card(Stack(10, GridOf("*,Auto", Stack(7, Head(t.Name), Hint($"{t.Started.LocalDateTime:g}   /   {t.Status}   /   {t.Steps.Count}")), btns), diff)));
            }
        }
        Section(L("Снимки и восстановление", "Snapshots and recovery"), L("Перед каждой записью сохраняется исходное значение. В журнале только операции OptiVerf.", "Every change saves its original value. Only OptiVerf actions are tracked."), Row(10, Btn(L("Откатить всё", "Restore all"), () => Undo("all"), false, 28), Btn(L("Экспорт JSON", "Export JSON"), () => Export("history.json", tx))));
        if (!engine.Sim)
            Add(Btn(L("Создать точку восстановления Windows", "Create Windows restore point"), () => _ = Run(async () => { await Task.Run(Opti.Windows.RestorePoint); Notify(L("Точка создана", "Restore point created")); })));
        if (tx.Length == 0)
            Add(Hint(L("Здесь появятся снимки после первого изменения.", "Snapshots appear after the first change.")));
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
            Notify(path);
        }
    });
    void Profiles()
    {
        Add(Row(10, Btn(L("Создать", "New"), () => Go(23), true, 29), Btn(L("Импорт", "Import"), () => Import(true))));
        foreach (var p in db.Profiles.Values)
        {
            var name = p.Name?.GetValueOrDefault(cfg.English ? "en" : "ru") ?? p.Id;
            var buttons = Row(8, Btn(L("План", "Plan"), () => PreviewProfile(p.Id), true), Btn(L("Копия", "Copy"), () => { Go(23); edit.Text = Files.Encode(new Profile("user.copy", db.Resolve(p.Id))); }), Btn("JSON", () => Export(p.Id + ".ovprofile.json", new Profile("user.copy", db.Resolve(p.Id)))));
            if (p.Id.StartsWith("user."))
            {
                buttons.Children.Add(Btn(L("Изменить", "Edit"), () => { Go(23); edit.Text = Files.Encode(p); }));
                buttons.Children.Add(Btn(L("Удалить", "Delete"), () => Confirm("Delete", p.Id, () => { db.Delete(p.Id); Go(6); })));
            }
            Add(Card(GridOf("*,Auto", Stack(7, Head(name), Hint(p.Id + " · " + string.Join(", ", p.Entries.Keys))), buttons)));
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
        Go(page, path);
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
        foreach (var g in db.Items.Values.GroupBy(x => x.Pack).OrderBy(g => g.Key))
        {
            bool off = cfg.Disabled.Contains(g.Key);
            Add(Card(GridOf("*,Auto", Stack(6, Head(g.Key + "  ·  " + g.Count()), Hint(string.Join(", ", g.Select(x => x.Source + (x.Source is "User" or "OptiVerf" ? "" : " (MIT)")).Distinct()) + "   /   " + L("Для применения", "Writable") + "  " + g.Count(t => t.Enabled))), Btn(off ? L("Включить", "Enable") : L("Отключить", "Disable"), () => { if (off) cfg.Disabled.Remove(g.Key); else cfg.Disabled.Add(g.Key); db.Save(); Go(20); }))));
        }
    }
    void Preferences()
    {
        void Save()
        {
            db.Save();
            Go(5);
        }
        var theme = new WrapPanel();
        var list = new[] { "Aurora", "Nebula", "Mono", "Mint", L("Светлая", "Light"), L("Контраст", "Contrast") };
        for (int i = 0; i < 6; i++)
        {
            int j = i;
            theme.Children.Add(Margin(Btn(list[i], () => { cfg.Theme = j; Save(); }, cfg.Theme == i), 0, 0, 8, 6));
        }
        Section(L("Оформление", "Appearance"), "OptiVerf • Studio", theme, Row(10, Btn("Русский", () => { cfg.English = false; Save(); }, !cfg.English), Btn("English", () => { cfg.English = true; Save(); }, cfg.English)));
        Add(Row(10, Btn(L("Посмотреть заставку", "Play intro"), Intro), Btn((cfg.Motion ? "✓  " : "") + L("Анимация", "Animation"), () => { cfg.Motion = !cfg.Motion; Save(); })));
        Section(L("Режим работы", "Workspace"), L("В расширенном меню доступны инструменты диагностики, замеры, каталог паков и профили.", "Advanced navigation includes diagnostics, measurements, packs and profiles."),
          Row(10, Btn(L("Просто", "Simple"), () => { cfg.Advanced = false; Save(); }, !cfg.Advanced), Btn(L("Продвинутый", "Advanced"), () => { cfg.Advanced = true; Save(); }, cfg.Advanced)),
          Btn((cfg.Tray ? "✓  " : "") + L("Сворачивать в трей при закрытии", "Minimize to tray on close"), () => { cfg.Tray = !cfg.Tray; Save(); }));
        Section(L("Хранилище", "Storage"), engine.Root + "\n" + L("Работает локально. Данные не отправляются. Ранний выпуск без цифровой подписи.", "Local only. No data uploads. Unsigned preview build."), Row(10, Btn(Titles[20], () => Go(20)), Btn(L("Выход", "Exit"), () => { cfg.Tray = false; Close(); })));
    }
    void MemoryPage()
    {
        var (total, free) = Machine.Memory();
        Section($"{(total - free) / 1073741824d:F1} / {total / 1073741824d:F1} GB", L("Физическая память. Обновление графика каждые две секунды.", "Physical memory. Chart updates every two seconds."), line = new Chart(samples, Fade(A, B)) { Height = 170 });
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
