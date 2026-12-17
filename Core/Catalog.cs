using System.Text.Json;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;
using System.Reflection;
namespace Opti;

public static class Files
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    public static string Encode<T>(T value) => JsonSerializer.Serialize(value, Json);
    public static T Parse<T>(string text) => JsonSerializer.Deserialize<T>(text, Json) ?? throw new InvalidDataException("Пустой JSON");
    public static T Read<T>(string file) => Parse<T>(File.ReadAllText(file));
    public static T Resource<T>(string name)
    {
        var lib = typeof(Files).Assembly;
        using var stream = lib.GetManifestResourceStream("Core.Data." + name) ?? throw new FileNotFoundException(name);
        using var r = new StreamReader(stream);
        return Parse<T>(r.ReadToEnd());
    }
    public static void Save<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temp = path + "." + Guid.NewGuid() + ".tmp";
        using (var f = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(f, value, Json);
            f.Flush(true);
        }
        File.Move(temp, path, true);
    }
    public static string Root(bool sandbox) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OptiVerf", sandbox ? (Environment.GetEnvironmentVariable("OPTIVERF_SANDBOX_ID") is { Length: > 0 } id ? "Test-" + Slug(id) : "Sandbox") : "Live");
    public static string Slug(string id) => Regex.IsMatch(id, @"\A[a-z0-9][a-z0-9._-]{0,80}\z") && !id.Contains("..") && !id.EndsWith('.') ? id : throw new ArgumentException("Некорректный id");
}
public record Step(string Kind, string Path, string Name, Dictionary<string, string> Values)
{
    public string Target => Kind + "|" + Path + "|" + Name;
}
public record Tweak(string Id, string Title, string Description, string Pack, string Source, string Group, Step[] Steps, bool Enabled = false, string Risk = "Review", int MinBuild = 17763, int MaxBuild = 99999, bool Reboot = false, string[]? Flags = null, bool Complete = true, string? En = null, string? DetailsEn = null, string[]? Requires = null, string[]? Conflicts = null)
{
    public string[] States => Steps.Length == 0 ? [] : Steps[0].Values.Keys.Where(k => Steps.All(s => s.Values.ContainsKey(k))).ToArray();
    public string Preferred => new[] { "OPTIMAL", "BEST", "ON", "OFF", "DEFAULT" }.FirstOrDefault(States.Contains) ?? States.FirstOrDefault() ?? "ON";
    public string? Incompatible(int build)
    {
        if (build < MinBuild || build > MaxBuild)
            return $"Windows build {MinBuild}–{MaxBuild}";
        foreach (var f in Flags ?? [])
        {
            if (f == "W10" && build < 22000 || f == "W11" && build >= 22000 || f.StartsWith("WINBUILD_") && build < int.Parse(f.Split('_')[1]) || f.StartsWith("WINBUILDMAX_") && build > int.Parse(f.Split('_')[1]))
                return "NoSupport " + f;
            if (f != "W10" && f != "W11" && !f.StartsWith("WINBUILD"))
                return "Не подтверждено условие " + f;
        }
        return null;
    }
}
public record Profile(string Id, Dictionary<string, string> Entries, string? Extends = null, string SchemaVersion = "1.0", Dictionary<string, string>? Name = null, Dictionary<string, string>? PackVersions = null);
public record Options(string? Exe = null, string? IfGuid = null);
public class Settings
{
    public bool English
    {
        get; set;
    }
    public int Theme
    {
        get; set;
    }
    public bool Advanced
    {
        get; set;
    }
    public bool Motion { get; set; } = true;
    public bool Tray
    {
        get; set;
    }
    public double Scale { get; set; } = 1;
    public string Rust { get; set; } = ""; public string Adapter { get; set; } = "";
    public HashSet<string> Disabled { get; set; } = [];
}
public class Catalog
{
    public readonly Dictionary<string, Tweak> Items = new(StringComparer.OrdinalIgnoreCase);
    public readonly Dictionary<string, Profile> Profiles = new(StringComparer.OrdinalIgnoreCase);
    public readonly List<string> Warnings = [];
    public readonly string Root;
    public Settings Settings;
    public void Save() => Files.Save(Path.Combine(Root, "settings.json"), Settings);
    public Catalog(string root, bool loadUser = true)
    {
        Root = root;
        Settings = new();
        foreach (var t in Files.Resource<Tweak[]>("catalog.json"))
            Items.Add(t.Id, t);
        foreach (var t in Items.Values.Where(t => t.Id.StartsWith("appx.") && Windows.OptionalApps.Contains(t.Title)).ToArray())
            Items[t.Id] = t with
            {
                Enabled = true,
                Risk = "High",
                Steps = [new("APPX", "CurrentUser", t.Title, new() { { "ON", "-" } })],
                Description = "Удаление для текущего пользователя. Требуется точная подписанная копия .appx. При откате восстановится приложение, его данные могут быть потеряны.",
                DetailsEn = "Remove for current user. Requires an exact signed offline .appx. Restore reinstalls the app only. App data may be lost."
            };
        Builtins();
        foreach (var id in new[] { "rust", "rust-competitive" })
        {
            var p = Files.Resource<Profile>("rust." + id + ".ovprofile.json");
            Profiles.Add(p.Id, p);
        }
        if (!loadUser)
            return;
        try
        {
            if (File.Exists(Path.Combine(root, "settings.json")))
                Settings = Files.Read<Settings>(Path.Combine(root, "settings.json"));
            if (Settings.Rust == null || Settings.Adapter == null || Settings.Disabled == null || Settings.Theme is < 0 or > 5 || Settings.Scale is < 0.8 or > 2)
                throw new InvalidDataException("settings");
        }
        catch (Exception e) { Settings = new(); Warnings.Add(e.Message); }
        foreach (var folder in new[] { "user", "profiles" })
        {
            var dir = Path.Combine(root, folder);
            Directory.CreateDirectory(dir);
            foreach (var f in Directory.GetFiles(dir, "*.json").Order())
                try
                {
                    if (folder == "user")
                        LoadCustom(f, false);
                    else
                    {
                        var p = Files.Read<Profile>(f);
                        Validate(p);
                        Profiles.Add(p.Id, p);
                    }
                }
                catch (Exception e) { Warnings.Add(Path.GetFileName(f) + " " + e.Message); }
        }
    }
    public void Validate(Profile p)
    {
        if (p.SchemaVersion != "1.0" || !Files.Slug(p.Id).StartsWith("user.") || p.Entries == null || p.Entries.Count is 0 or > 500)
            throw new InvalidDataException("profile.id = user.*, schemaVersion = 1.0, entries = 1…500");
        foreach (var (id, state) in p.Entries)
            if (!Items.TryGetValue(id, out var t) || !t.Enabled || !t.States.Contains(state))
                throw new InvalidDataException($"entries.{id} = {state}");
        foreach (var (pack, v) in p.PackVersions ?? [])
            if (v != "1.0.0" || !Items.Values.Any(t => t.Pack == pack))
                throw new InvalidDataException($"packVersions.{pack}");
    }
    public void Install(Profile p)
    {
        Validate(p);
        var old = Profiles.GetValueOrDefault(p.Id);
        Profiles[p.Id] = p;
        try
        {
            Resolve(p.Id);
            Files.Save(Path.Combine(Root, "profiles", p.Id + ".json"), p);
        }
        catch { Profiles.Remove(p.Id); if (old != null) Profiles.Add(old.Id, old); throw; }
    }
    public void Delete(string id)
    {
        if (!Files.Slug(id).StartsWith("user.") || Profiles.Values.Any(x => x.Extends == id))
            throw new InvalidOperationException("Встроенный или используемый профиль");
        File.Delete(Path.Combine(Root, "profiles", id + ".json"));
        Profiles.Remove(id);
    }
    public void LoadCustom(string file, bool install)
    {
        if (new FileInfo(file).Length > 262144)
            throw new InvalidDataException("Размер > 256 КБ");
        AddCustom(Files.Read<Tweak>(file), install);
    }
    public void AddCustom(Tweak t, bool install)
    {
        if (!Files.Slug(t.Id).StartsWith("user.") || string.IsNullOrWhiteSpace(t.Title) || t.Steps is not { Length: > 0 and <= 20 })
            throw new InvalidDataException("id = user.*, title, steps[1…20]");
        foreach (var s in t.Steps)
        {
            if (s.Kind != "REG" || s.Values.Count == 0 || !Items.Values.Where(x => x.Source == "OptiVerf" && x.Pack != "rust").SelectMany(x => x.Steps).Any(x => x.Path.StartsWith(@"HKCU\") && x.Target == s.Target && s.Values.Values.All(x.Values.ContainsValue)))
                throw new InvalidDataException("steps: разрешены только известные параметры HKCU и значения OptiVerf");
        }
        if (t.States.Length == 0 || t.Steps.SelectMany(s => s.Values.Keys).Any(k => k is not ("ON" or "OFF" or "DEFAULT" or "BEST" or "OPTIMAL" or "CUSTOM")))
            throw new InvalidDataException("steps.values");
        t = t with
        {
            Enabled = true,
            Source = "User",
            Pack = "user",
            Risk = "Review",
            Group = "User",
            Flags = null,
            Requires = null,
            Conflicts = null,
            Complete = true
        };
        if (Items.ContainsKey(t.Id))
            throw new InvalidDataException("Дубликат " + t.Id);
        if (install)
            Files.Save(Path.Combine(Root, "user", t.Id + ".json"), t);
        Items.Add(t.Id, t);
    }
    public Dictionary<string, string> Resolve(string id)
    {
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string> result = new(StringComparer.OrdinalIgnoreCase);
        void Add(string key)
        {
            if (!seen.Add(key) || seen.Count > 32)
                throw new InvalidDataException("Цикл профилей " + key);
            if (!Profiles.TryGetValue(key, out var p))
                throw new InvalidDataException("Профиль не найден " + key);
            if (p.Extends != null)
                Add(p.Extends);
            foreach (var entry in p.Entries)
                result[entry.Key] = entry.Value;
        }
        Add(Profiles.ContainsKey(id) ? id : "builtin." + id);
        return result;
    }
    void Builtins()
    {
        const string win = @"HKCU\Software\Microsoft\Windows\CurrentVersion\", explorer = win + @"Explorer\", adv = explorer + "Advanced", cm = win + "ContentDeliveryManager";
        void Put(string id, string ru, string en, string path, string key, string v = "D:0", string off = "D:1", string note = "Вступает в силу после перезапуска приложения или входа в Windows.", int min = 17763, bool reboot = false, string kind = "REG", string risk = "Safe")
        {
            var t = new Tweak(id, ru, note, id.Split('.')[0], "OptiVerf", key, [new(kind, path, key, new() { { "ON", v }, { "OFF", off }, { "DEFAULT", kind == "REG" ? "-" : off } })], true, risk, min, Reboot: reboot, En: en, DetailsEn: en + ". You may need to sign in again.");
            Items.Add(id, t);
        }
        Put("gaming.mode", "Включить игровой режим", "Enable Game Mode", @"HKCU\Software\Microsoft\GameBar", "AutoGameModeEnabled", "D:1", "D:0", "Windows будет отдавать игре приоритет при распределении ресурсов.");
        Put("gaming.dvr", "Отключить запись Xbox Game DVR", "Disable Game DVR", win + "GameDVR", "AppCaptureEnabled", note: "Запись игровых клипов через Game Bar станет недоступна.");
        Put("gaming.capture", "Отключить фоновую запись", "Disable background capture", @"HKCU\System\GameConfigStore", "GameDVR_Enabled", note: "Буфер последних секунд игры не будет записываться.");
        Put("privacy.ads", "Отключить рекламный идентификатор", "Disable advertising ID", win + "AdvertisingInfo", "Enabled", note: "Реклама останется, персонализация уменьшится.");
        Put("privacy.sync", "Убрать советы в Проводнике", "Hide Explorer suggestions", adv, "ShowSyncProviderNotifications", note: "Часть сообщений облачных сервисов больше не появится.");
        Put("privacy.tracking", "Отключить историю запуска программ", "Disable app launch tracking", adv, "Start_TrackProgs", note: "Список часто используемых программ перестанет обновляться.");
        Put("privacy.recent", "Не показывать недавние документы", "Hide recent files", adv, "Start_TrackDocs");
        Put("privacy.feedback", "Отключить запросы отзывов", "Disable feedback requests", @"HKCU\Software\Microsoft\Siuf\Rules", "NumberOfSIUFInPeriod");
        Put("privacy.web", "Отключить веб-подсказки поиска", "Disable web suggestions", @"HKCU\Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", "D:1", "D:0", "Может скрыть историю поисковых запросов в Проводнике.", 19041);
        foreach (var (n, ru, en) in new[] { ("338388", "предложения в меню «Пуск»", "Start suggestions"), ("338389", "советы Windows", "Windows tips"), ("338393", "подсказки параметров", "Settings tips"), ("353694", "рекомендации программ", "suggested apps"), ("353696", "подсказки учётной записи", "account tips"), ("310093", "приветствие после обновлений", "welcome screen") })
            Put("privacy.tips" + n, "Скрыть " + ru, "Hide " + en, cm, "SubscribedContent-" + n + "Enabled");
        Put("privacy.lock", "Скрыть советы на экране блокировки", "Hide lock screen tips", cm, "RotatingLockScreenOverlayEnabled");
        Put("ai-recall.copilot", "Скрыть кнопку Copilot", "Hide Copilot button", adv, "ShowCopilotButton", min: 22621);
        Put("ai-recall.history", "Запретить снимки Recall для пользователя", "Disable Recall snapshots", @"HKCU\Software\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", "D:1", "D:0", "Требуется поддерживаемая редакция Windows. Политика может управляться организацией.", 26100);
        Put("appearance.transparency", "Убрать прозрачность окон", "Disable transparency", win + @"Themes\Personalize", "EnableTransparency");
        Put("appearance.dark", "Тёмный режим приложений", "Dark apps", win + @"Themes\Personalize", "AppsUseLightTheme");
        Put("core.extensions", "Показывать расширения файлов", "Show file extensions", adv, "HideFileExt");
        Put("core.hidden", "Показывать скрытые файлы", "Show hidden files", adv, "Hidden", "D:1", "D:2");
        Put("performance.menu", "Ускорить открытие меню", "Shorten menu delay", @"HKCU\Control Panel\Desktop", "MenuShowDelay", "S:150", "S:400", "Сокращает задержку подменю до 150 мс.");
        Put("performance.anim", "Убрать анимацию сворачивания", "Reduce animations", @"HKCU\Control Panel\Desktop\WindowMetrics", "MinAnimate", "S:0", "S:1");
        Put("security.names", "Отображать полный путь в заголовке", "Show full path", explorer + "CabinetState", "FullPath", "D:1", "D:0");
        foreach (var (id, ru, en, guid) in new[] { ("high", "Высокая производительность", "High performance", "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c"), ("balanced", "Сбалансированная", "Balanced", "381b4222-f694-41f0-9685-ff5bb260df2e"), ("quiet", "Экономия энергии", "Power saver", "a1841308-3541-4fab-bc81-f71556f20b4a") })
            Put("power." + id, ru, en, "system", "active", guid, "381b4222-f694-41f0-9685-ff5bb260df2e", "Меняет активную схему. Влияет на нагрев, шум и автономность.", kind: "POWER", risk: "Review");
        Put("network.tcp", "Обычное масштабирование окна TCP", "Normal TCP receive tuning", "internet", "autotuninglevel", "normal", "restricted", "Изменяет настройку приёма TCP. Смену применяйте отдельно и сравните пропускную способность.", kind: "TCP", risk: "Review");
        Put("network.rss", "Распределять сетевую нагрузку (RSS)", "Receive-side scaling", "global", "rss", "enabled", "disabled", "Требует поддержки драйвера. Может изменить нагрузку процессора и задержку.", kind: "TCP", risk: "Review");
        Put("power.cpu-max", "Ограничить максимум CPU от сети до 99%", "Limit AC processor state to 99%", "{active}", "bc5038f7-23e0-4960-96da-33abaf5935ec", "99", "100", "Только текущая схема, питание от сети. Может выключить ускорение CPU и снизить FPS.", kind: "CPU_AC", risk: "Review");
        Put("power.cpu-min", "Снизить минимум CPU от сети до 5%", "Set minimum AC state to 5%", "{active}", "893dee8e-2bef-41e0-89c6-b55d0929964c", "5", "10", "Влияет на частоту CPU в простое и время выхода из энергосбережения.", kind: "CPU_AC", risk: "Review");
        foreach (var s in new[] { "Fax", "MapsBroker", "WMPNetworkSvc", "RetailDemo", "XblGameSave", "WSearch" })
            Put("services.state-" + s, "Запустить службу · " + s, "Start service · " + s, "SCM", s, "1", "0", "При выключении служба остановится. Недоступны связанные функции Windows. При активных зависимостях операция блокируется.", kind: "SERVICE_STATE", risk: "Review");
        foreach (var s in new[] { "Fax", "MapsBroker", "WMPNetworkSvc", "RetailDemo", "XblGameSave", "WSearch" })
            Put("services." + s, "Запуск вручную · " + s, "Manual startup · " + s, "SCM", s, "3", "2", "Служба перестанет автоматически запускаться. Текущий процесс не завершается.", kind: "SERVICE", risk: "Review");
        foreach (var s in new[] { @"\Microsoft\Windows\Customer Experience Improvement Program\Consolidator", @"\Microsoft\Windows\Customer Experience Improvement Program\UsbCeip", @"\Microsoft\Windows\Maps\MapsUpdateTask" })
            Put("services." + s.Split('\\').Last(), "Приостановить задачу · " + s.Split('\\').Last(), "Disable task · " + s.Split('\\').Last(), "Scheduler", s, "0", "1", "Остановится запланированный сбор статистики или обновление карт.", kind: "TASK", risk: "Review");
        Items.Add("pbo.status", new("pbo.status", "AMD Precision Boost Overdrive", "SMU / Curve Optimizer", "pbo", "OptiVerf", "AMD", []));
        Items.Add("network.adapters", new("network.adapters", "Сетевые интерфейсы", "TCP/IP", "network", "OptiVerf", "TCP", []));
        void Preset(string id, string ru, string en, string entries, string? parent = null) => Profiles.Add("builtin." + id, new("builtin." + id, entries.Split(' ').ToDictionary(k => k, k => "ON"), parent, Name: new() { { "ru", ru }, { "en", en } }));
        Preset("safe", "Безопасный", "Safe", "gaming.mode privacy.ads privacy.tips338389");
        Preset("gaming", "Игровой", "Gaming", "gaming.dvr gaming.capture", "builtin.safe");
        Preset("maximum", "Максимум производительности", "Performance", "power.high performance.anim appearance.transparency", "builtin.gaming");
        Preset("quiet", "Энергосбережение", "Power saver", "power.quiet appearance.transparency");
        Preset("privacy", "Приватность", "Privacy", string.Join(" ", Items.Keys.Where(x => x.StartsWith("privacy."))));
        Preset("clean", "Чистая система", "Clean", "privacy.sync privacy.tips338388 privacy.tips338393 privacy.lock");
        Preset("work", "Рабочая станция", "Workstation", "core.extensions security.names power.balanced");
    }
}
