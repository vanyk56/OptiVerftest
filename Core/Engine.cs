namespace Opti;

public interface IProvider
{
    int Build
    {
        get;
    }
    bool OnAC
    {
        get;
    }
    string Read(string target);
    void Write(string target, string expected, string value);
}
public class Sandbox(string directory) : IProvider
{
    public int Build { get; set; } = 26100; public bool OnAC { get; set; } = true;
    string FileName => Path.Combine(directory, "sandbox.json");
    Dictionary<string, string> Values() => File.Exists(FileName) ? Files.Read<Dictionary<string, string>>(FileName) : [];
    public string Read(string target) => Values().GetValueOrDefault(target.ToUpperInvariant()) ?? target.Split('|')[0] switch
    {
        "POWER" => "381b4222-f694-41f0-9685-ff5bb260df2e",
        "SERVICE" => "2",
        "TASK" => "1",
        "APPX" => "installed",
        "SERVICE_STATE" => "0",
        "TCP" => "disabled",
        "CPU_AC" => "100",
        _ => "-"
    };
    public virtual void Write(string target, string expected, string value)
    {
        if (Read(target) != expected)
            throw new IOException("Состояние изменилось");
        var map = Values();
        map[target.ToUpperInvariant()] = value;
        Files.Save(FileName, map);
    }
}
public record Change(string Id, string Target, string Before, string After, string Source, string Risk, bool Reboot)
{
    public string Status { get; set; } = "Planned";
    public string? Error
    {
        get; set;
    }
}
public record Plan(string Name, List<Change> Steps, List<string> Warnings, List<string> Errors, bool AC = false)
{
    public int Count => Steps.Count(s => s.Before != s.After);
    public bool Reboot => Steps.Any(s => s.Reboot && s.Before != s.After);
}
public record Transaction(string Id, string Name, DateTimeOffset Started, List<Change> Steps, bool Temporary = false)
{
    public string Status { get; set; } = "Pending";
    public string? Error
    {
        get; set;
    }
    public DateTimeOffset? Finished
    {
        get; set;
    }
    public string? Checksum
    {
        get; set;
    }
    // Catches accidental damage. This checksum is not an authenticity signature.
    public string Hash() => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
        System.Text.Encoding.UTF8.GetBytes(Files.Encode(this with
        {
            Checksum = null
        }))));
    public string User { get; init; } = Environment.UserName;
    public string Version { get; init; } = "0.1.0";
}
public class Engine
{
    public readonly Catalog Catalog;
    public readonly IProvider Host;
    public string Root => Catalog.Root;
    public bool Sim => Host is Sandbox;
    public Engine(Catalog catalog, IProvider host)
    {
        Catalog = catalog;
        Host = host;
        Directory.CreateDirectory(Journal);
    }
    public static Engine Open(bool sim, bool emergency = false)
    {
        string path = Files.Root(sim);
        return new(new(path, !emergency), sim ? new Sandbox(path) : new Windows());
    }
    public Options Options => new(Catalog.Settings.Rust, Catalog.Settings.Adapter);
    public Plan Plan(string name, Dictionary<string, string> entries, Options? options = null, bool inspect = false)
    {
        options ??= Options;
        var plan = new Plan(name, [], [], [], entries.Keys.Any(i => i.StartsWith("rust.", StringComparison.OrdinalIgnoreCase)) || name == "guard.rust");
        if (plan.AC && !Host.OnAC && !inspect)
            plan.Errors.Add("Требуется питание от сети.");
        Dictionary<string, Change> unique = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> visiting = new(StringComparer.OrdinalIgnoreCase), done = new(StringComparer.OrdinalIgnoreCase);
        void Visit(string id, string state)
        {
            if (done.Contains(id))
                return;
            if (!visiting.Add(id))
                throw new InvalidDataException("Цикл зависимостей " + id);
            if (!Catalog.Items.TryGetValue(id, out var t))
                throw new InvalidDataException("Неизвестный id " + id);
            if (Catalog.Settings.Disabled.Contains(t.Pack) || t.Pack == "rust" && Catalog.Settings.Disabled.Contains("gaming"))
                throw new InvalidOperationException("Пак отключён: " + t.Pack);
            if (t.Incompatible(Host.Build) is string reason)
                throw new InvalidOperationException(reason);
            if (!inspect && t.Id == "rust.nagle-off" && string.IsNullOrWhiteSpace(options.IfGuid))
            {
                plan.Warnings.Add("Nagle пропущен. Не выбран GUID адаптера.");
                visiting.Remove(id);
                done.Add(id);
                return;
            }
            if (!t.Enabled && !inspect)
                throw new InvalidOperationException("Только справка");
            if (!t.Complete || t.Steps.Length == 0)
                throw new InvalidOperationException("Нет полного провайдера");
            foreach (var dep in t.Requires ?? [])
                Visit(dep, entries.GetValueOrDefault(dep, "ON"));
            if ((t.Conflicts ?? []).Any(x => entries.ContainsKey(x) || done.Contains(x)))
                throw new InvalidOperationException("Конфликт " + id);
            foreach (var step in t.Steps)
            {
                if (!step.Values.TryGetValue(state, out var value))
                    throw new InvalidDataException("Нет состояния " + state);
                string target = step.Target;
                if (step.Kind == "CPU_AC")
                {
                    target = target.Replace("{active}", Host.Read("POWER|system|active"));
                    if (entries.Keys.Any(k => Catalog.Items.TryGetValue(k, out var other) && other.Steps.Any(x => x.Kind == "POWER")))
                        throw new InvalidOperationException("Сначала выберите схему и примените её отдельно.");
                }
                if (target.Contains("{{param:gameExePath}}"))
                {
                    var path = Sim ? @"C:\Steam\steamapps\common\Rust\RustClient.exe" : Windows.RustPath(options.Exe);
                    if (path == null)
                        throw new InvalidOperationException("Выберите RustClient.exe или Rust.exe");
                    target = target.Replace("{{param:gameExePath}}", path);
                }
                if (target.Contains("{{param:ifGuid}}"))
                {
                    if (string.IsNullOrWhiteSpace(options.IfGuid))
                    {
                        plan.Warnings.Add("Nagle пропущен. Не выбран GUID адаптера.");
                        break;
                    }
                    if (!Guid.TryParse(options.IfGuid, out var guid))
                        throw new InvalidOperationException("Неверный GUID");
                    target = target.Replace("{{param:ifGuid}}", guid.ToString("B"));
                }
                string before = Host.Read(target);
                if (before.StartsWith("S:") && step.Kind == "REG" && value.StartsWith("D:") && step.Path.StartsWith(@"HKLM\"))
                    throw new InvalidDataException("REG_SZ");
                if (step.Kind == "APPX" && !Sim && !inspect)
                    Windows.CheckBackup(before);
                if (t.Id == "rust.gpu-preference" && state == "ON" && before.StartsWith("S:"))
                {
                    value = "S:GpuPreference=2;" + string.Concat(before[2..].Split(';', StringSplitOptions.RemoveEmptyEntries).Where(x => !x.Trim().StartsWith("GpuPreference=", StringComparison.OrdinalIgnoreCase)).Select(x => x + ";"));
                }
                if (t.Id == "rust.fso-off" && before.StartsWith("S:"))
                {
                    var flags = before[2..].Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(x => x != "~" && x != "DISABLEDXMAXIMIZEDWINDOWEDMODE").ToList();
                    if (state == "ON")
                        flags.Add("DISABLEDXMAXIMIZEDWINDOWEDMODE");
                    value = flags.Count > 0 ? "S:~ " + string.Join(" ", flags) : "-";
                }
                if (unique.TryGetValue(target, out var old))
                {
                    if (old.After != value)
                        plan.Errors.Add($"Конфликт: {old.Id} ↔ {id} · {target}");
                    else
                        plan.Warnings.Add("Совпадение целей: " + old.Id + " + " + id);
                    continue;
                }
                if (step.Kind == "SERVICE" && before is not ("2" or "3" or "4") || step.Kind == "REG" && step.Path.StartsWith(@"HKLM\") && before is not ("-" or "D:0" or "D:1" or "D:2"))
                    throw new InvalidDataException("Нет безопасного обратного преобразования");
                var change = new Change(t.Id, target, before, value, t.Source, t.Risk, t.Reboot);
                unique.Add(target, change);
                plan.Steps.Add(change);
            }
            visiting.Remove(id);
            done.Add(id);
        }
        foreach (var (id, state) in entries.OrderBy(x => x.Key, StringComparer.Ordinal))
            try
            {
                Visit(id, state);
            }
            catch (Exception e) { plan.Errors.Add(id + ": " + e.Message); }
        return plan;
    }
    public string Detect(Tweak t)
    {
        if (t.Incompatible(Host.Build) != null || Catalog.Settings.Disabled.Contains(t.Pack))
            return "NotApplicable";
        if (t.Pack == "debloat" && t.Id.StartsWith("appx.") && !Sim)
            return Windows.AppInstalled(t.Title);
        if (!t.Complete || t.States.Length == 0)
            return "Unknown";
        var p = Plan(t.Id, new() { { t.Id, t.Preferred } }, inspect: true);
        return p.Errors.Count > 0 || p.Steps.Count == 0 ? "Unknown" : p.Count == 0 ? "Active" : p.Count == p.Steps.Count ? "Inactive" : "Partial";
    }
    string Journal => Path.Combine(Root, "journal");
    FileStream Lock() => new(Path.Combine(Root, "lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    void Save(Transaction tx)
    {
        tx.Checksum = tx.Hash();
        Files.Save(Path.Combine(Journal, Files.Slug(tx.Id) + ".json"), tx);
        try
        {
            var dir = Path.Combine(Root, "logs");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, tx.Temporary ? "guard.jsonl" : "engine.jsonl");
            if (File.Exists(path) && new FileInfo(path).Length > 2_000_000)
                File.Move(path, path + ".1", true);
            var entry = new
            {
                time = DateTimeOffset.UtcNow,
                tx.Id,
                tx.Status,
                count = tx.Steps.Count,
                stage = tx.Steps.LastOrDefault()?.Status
            };
            File.AppendAllText(path, System.Text.Json.JsonSerializer.Serialize(entry) + Environment.NewLine);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
    public Transaction[] History() => Directory.EnumerateFiles(Journal, "*.json").Select(f =>
    {
        try
        {
            var tx = Files.Read<Transaction>(f);
            if (tx.Id != Path.GetFileNameWithoutExtension(f) || tx.Steps == null || tx.Checksum != tx.Hash())
                throw new InvalidDataException();
            return tx;
        }
        catch { return new Transaction(Path.GetFileNameWithoutExtension(f), "Повреждён журнал", DateTimeOffset.MinValue, []) { Status = "Corrupt" }; }
    }).OrderByDescending(t => t.Started).ToArray();
    public Transaction Apply(Plan plan, bool temporary = false)
    {
        using var l = Lock();
        if (plan.Errors.Count > 0)
            throw new InvalidOperationException(string.Join("\n", plan.Errors));
        if (plan.AC && !Host.OnAC)
            throw new InvalidOperationException("Нет питания от сети");
        var pending = History().Where(t => t.Status is "Pending" or "RollingBack" or "RecoveryRequired" or "Corrupt" || t.Temporary && t.Status == "Applied").ToArray();
        if (pending.Length > 0)
            throw new InvalidOperationException("Сначала завершите сессию или восстановление " + pending[0].Id);
        foreach (var s in plan.Steps)
            if (Host.Read(s.Target) != s.Before)
                throw new IOException("План устарел: " + s.Target);
        if (!Sim && plan.Steps.Any(s => s.Id == "rust.hags-on" && s.Before != s.After))
            Windows.RestorePoint();
        var tx = new Transaction(Guid.NewGuid().ToString("N"), plan.Name, DateTimeOffset.UtcNow, [], temporary);
        if (plan.Count == 0)
            return tx with
            {
                Status = "Unchanged",
                Finished = DateTimeOffset.UtcNow
            };
        try
        {
            foreach (var s in plan.Steps.Where(s => s.Before != s.After))
            {
                if (plan.AC && !Host.OnAC)
                    throw new IOException("Отключено питание от сети");
                var intent = s with
                {
                    Status = "Intent"
                };
                tx.Steps.Add(intent);
                Save(tx);
                Host.Write(s.Target, s.Before, s.After);
                if (Host.Read(s.Target) != s.After)
                    throw new IOException("Verify: " + s.Target);
                intent.Status = "Verified";
                Save(tx);
            }
            tx.Status = "Applied";
            tx.Finished = DateTimeOffset.UtcNow;
            Save(tx);
            return tx;
        }
        catch (Exception e) { tx.Error = e.Message; Undo(tx); throw new IOException($"{e.Message} · {tx.Status}"); }
    }
    void Undo(Transaction tx, string? tweak = null)
    {
        tx.Status = "RollingBack";
        Save(tx);
        foreach (var s in tx.Steps.AsEnumerable().Reverse().Where(x => x.Status != "Restored" && (tweak == null || x.Id == tweak)))
        {
            try
            {
                string now = Host.Read(s.Target);
                if (now != s.Before)
                {
                    if (now != s.After)
                        throw new IOException("Внешнее изменение, значение сохранено.");
                    Host.Write(s.Target, now, s.Before);
                    if (Host.Read(s.Target) != s.Before)
                        throw new IOException("Ошибка проверки отката");
                }
                s.Status = "Restored";
                s.Error = null;
            }
            catch (Exception e) { s.Status = "Conflict"; s.Error = e.Message; }
            Save(tx);
        }
        tx.Status = tx.Steps.All(s => s.Status == "Restored") ? "Restored" : tx.Steps.Any(s => s.Status == "Conflict") ? "RecoveryRequired" : "Partial";
        tx.Finished = DateTimeOffset.UtcNow;
        Save(tx);
    }
    public List<Transaction> Rollback(string selector = "last", string? tweak = null, DateTimeOffset? since = null)
    {
        using var l = Lock();
        var list = new List<Transaction>();
        foreach (var t in History().Where(t => t.Status != "Restored" && (since == null || t.Started >= since)))
        {
            if (t.Temporary && selector != t.Id)
            {
                try
                {
                    using var probe = new FileStream(Path.Combine(Root, "guard.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                }
                catch (IOException) { continue; }
            }
            if (selector == "pending" && !(t.Status is "Pending" or "RollingBack" || t.Temporary && t.Status == "Applied"))
                continue;
            if (selector is not ("all" or "last" or "pending") && selector != t.Id && selector != t.Name)
                continue;
            if (tweak != null && !t.Steps.Any(s => s.Id == tweak && s.Status != "Restored"))
                continue;
            if (t.Status == "Corrupt")
            {
                list.Add(t);
                continue;
            }
            Undo(t, tweak);
            list.Add(t);
            if (selector == "last" || t.Status == "RecoveryRequired")
                break;
        }
        return list;
    }
    public string[] Recover()
    {
        var recovered = Rollback("pending");
        return recovered.Select(t => t.Name + " · " + t.Status).Concat(History().Where(t => t.Status is "Corrupt" or "RecoveryRequired").Select(t => t.Id + " · " + t.Status)).Distinct().ToArray();
    }
}
