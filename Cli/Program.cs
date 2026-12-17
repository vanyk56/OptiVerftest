using Opti;
using System.Text;
Console.OutputEncoding = Encoding.UTF8;
bool Flag(string key) => args.Contains("--" + key);
string? Arg(string key, string? fallback = null)
{
    int i = Array.IndexOf(args, "--" + key);
    return i < 0 ? fallback : i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[i + 1] : throw new ArgumentException("--" + key);
}
string Need(string key) => Arg(key) ?? throw new ArgumentException("Нужен --" + key);
void Confirm() { if (!Flag("yes")) throw new InvalidOperationException("Для изменения требуется --yes"); }
void Show(object o) => Console.WriteLine(Files.Encode(o));
string command = args.FirstOrDefault() ?? "help";
if (command is "help" or "--help")
{
    Console.WriteLine("""
 OptiVerf • Studio   /   Windows x64
 list [--pack gaming] [--search text] [--enabled]   show --id gaming.mode
 detect [--id ID]    plan | apply --profile gaming | --id ID [--state ON] | --pack NAME
 rollback [--tx last|all|ID] [--profile NAME] [--id ID] [--since ISO]   --safe-reset
 history   report [--out file]   profile [--import file | --export file --profile NAME | --delete user.id]
 pack [--import file | --disable NAME | --enable NAME]   doctor   pbo   sensors
 inventory --section apps|services|startup|tasks|power|events|network|devices|memory|cpu
 measure --csv FILE | --a DIR --b DIR [--out DIR] [--scene TEXT] | --presentmon FILE --seconds 60 --out DIR
 appx-backup --name NAME --file signed.appx   [apply --allow-removal]
 guard   cleanup   •   --exe RustClient.exe   --guid GUID   --process RustClient.exe
 --sandbox = изолированное хранилище   --yes = подтвердить   --dry-run = только план   --json = JSON по умолчанию
 """);
    return 0;
}
try
{
    bool sim = Flag("sandbox") || !OperatingSystem.IsWindows();
    var engine = Engine.Open(sim, command is "safe-reset" or "--safe-reset");
    var cat = engine.Catalog;
    var id = Arg("id");
    var profile = Arg("profile");
    var pack = Arg("pack");
    var query = cat.Items.Values.Where(t => (pack == null || pack == t.Pack) && (id == null || t.Id == id) && (!Flag("enabled") || t.Enabled) && ($"{t.Id} {t.Title} {t.Group} {t.Description}").Contains(Arg("search", "")!, StringComparison.OrdinalIgnoreCase));
    if (Flag("dry-run") && command is not ("plan" or "apply" or "cleanup"))
        throw new ArgumentException("--dry-run: plan, apply, cleanup");
    switch (command)
    {
        case "list":
            Show(query.Select(x => new { x.Id, x.Title, x.Source, x.Pack, x.Enabled, x.Risk, x.States }));
            break;
        case "show":
            Show(cat.Items[Need("id")]);
            break;
        case "detect":
            Show(query.Select(t => new { t.Id, state = engine.Detect(t), reason = t.Incompatible(engine.Host.Build) }));
            break;
        case "plan":
        case "apply":
            {
                if (new[] { id, profile, pack }.Count(x => x != null) != 1)
                    throw new ArgumentException("--profile | --id | --pack");
                var entries = profile != null ? cat.Resolve(profile) : id != null ? new() { { id, Arg("state", cat.Items[id].Preferred)! } } : query.Where(x => x.Enabled).ToDictionary(x => x.Id, x => x.Preferred);
                if (entries.Count == 0)
                    throw new ArgumentException("Нет операций");
                var plan = engine.Plan(profile == null ? id ?? pack! : cat.Profiles.ContainsKey(profile) ? profile : "builtin." + profile, entries, new(Arg("exe", cat.Settings.Rust), Arg("guid", cat.Settings.Adapter)));
                if (command == "plan" || Flag("dry-run") || plan.Errors.Count > 0)
                {
                    Show(new
                    {
                        sandbox = sim,
                        plan
                    });
                    return plan.Errors.Count > 0 ? 3 : 0;
                }
                if (plan.Steps.Any(s => s.Target.StartsWith("APPX|")) && !Flag("allow-removal"))
                    throw new ArgumentException("Удаление может стереть данные приложения. Требуется --allow-removal");
                Confirm();
                Show(new
                {
                    sandbox = sim,
                    transaction = engine.Apply(plan)
                });
                break;
            }
        case "safe-reset":
        case "--safe-reset":
        case "rollback":
            {
                Confirm();
                var sel = command != "rollback" ? "all" : profile != null ? (cat.Profiles.ContainsKey(profile) ? profile : "builtin." + profile) : Arg("tx", id == null && !Flag("since") ? "last" : "all")!;
                var result = engine.Rollback(sel, id, Arg("since") is string date ? DateTimeOffset.Parse(date) : null);
                Show(result);
                return result.Any(x => x.Status is "RecoveryRequired" or "Corrupt") ? 4 : 0;
            }
        case "recover":
            Confirm();
            Show(engine.Recover());
            break;
        case "report":
        case "history":
            {
                var tx = engine.History();
                if (Arg("out") is string file)
                    Files.Save(file, tx);
                Show(tx);
                break;
            }
        case "profile":
            if (Arg("import") is string pf)
            {
                Confirm();
                cat.Install(Files.Read<Profile>(pf));
            }
            if (Arg("export") is string path)
                Files.Save(path, new Profile("user.copy", cat.Resolve(Need("profile"))));
            if (Arg("delete") is string del)
            {
                Confirm();
                cat.Delete(del);
            }
            Show(cat.Profiles);
            break;
        case "pack":
            if (Arg("import") is string tf)
            {
                Confirm();
                cat.LoadCustom(tf, true);
            }
            if ((Arg("disable") ?? Arg("enable")) is string pk)
            {
                Confirm();
                if (!cat.Items.Values.Any(t => t.Pack == pk))
                    throw new ArgumentException("pack");
                if (Flag("disable"))
                    cat.Settings.Disabled.Add(pk);
                else
                    cat.Settings.Disabled.Remove(pk);
                cat.Save();
            }
            Show(cat.Items.Values.GroupBy(x => x.Pack).Select(g => new { pack = g.Key, count = g.Count(), writable = g.Count(x => x.Enabled), enabled = !cat.Settings.Disabled.Contains(g.Key), sources = g.Select(t => t.Source).Distinct() }));
            break;
        case "doctor":
            Show(new
            {
                sandbox = sim,
                engine.Root,
                engine.Host.Build,
                engine.Host.OnAC,
                cat.Warnings,
                hardware = Machine.Get(),
                pending = engine.History().Where(t => t.Status is not ("Restored" or "Applied")),
                rust = Windows.RustPath(cat.Settings.Rust)
            });
            break;
        case "appx-backup":
            Confirm();
            if (sim)
                throw new InvalidOperationException("Windows only");
            Show(Windows.CacheInstaller(Need("name"), Need("file")));
            break;
        case "inventory":
            Show(Machine.Inventory(Need("section")));
            break;
        case "pbo":
            Show(Machine.Pbo());
            break;
        case "sensors":
            if (sim)
                throw new InvalidOperationException("Windows only");
            Confirm();
            Console.WriteLine(Machine.Sensors());
            break;
        case "cleanup":
            var files = sim ? [] : Cleanup.Scan();
            if (Flag("delete") && !Flag("dry-run"))
            {
                Confirm();
                Show(new
                {
                    bytes = Cleanup.Delete(files)
                });
            }
            else
                Show(files);
            break;
        case "guard":
            {
                Confirm();
                if (sim)
                    throw new InvalidOperationException("Windows only");
                using var cancel = new CancellationTokenSource();
                Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancel.Cancel(); };
                string state = "";
                await new Guard(engine).Watch(cancel.Token, s => { if (state != s) Show(new { guard = state = s }); });
                break;
            }
        case "measure":
            {
                string? process = Arg("process");
                if (Arg("csv") is string csv)
                    Show(Measure.Parse(csv, process));
                else if (Arg("presentmon") is string exe)
                {
                    Confirm();
                    if (sim)
                        throw new InvalidOperationException("Windows only");
                    Show(Measure.Capture(exe, process ?? "RustClient.exe", int.Parse(Arg("seconds", "60")!), Need("out")));
                }
                else
                {
                    var cmp = Measure.Folders(Need("a"), Need("b"), Arg("scene", "")!, process);
                    if (Arg("out") is string dest)
                        Measure.Report(cmp, dest);
                    Show(cmp);
                }
                break;
            }
        default:
            throw new ArgumentException("optiverf --help");
    }
    return 0;
}
catch (Exception e) { Show(new { error = e.Message }); return 2; }
