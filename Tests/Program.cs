using Opti;
using System.Diagnostics;
using System.Text.Json;
using System.Globalization;
string root = Path.Combine(Path.GetTempPath(), "ovtest-" + Guid.NewGuid().ToString("N"));
int count = 0;
void Check(bool ok, string test) { if (!ok) throw new Exception("FAIL " + test); Console.WriteLine("PASS " + test); count++; }
void Throws(Action f, string test) { bool failed = false; try { f(); } catch { failed = true; } Check(failed, test); }
var cat = new Catalog(root);
var sim = new Fault(root);
var engine = new Engine(cat, sim);
Plan ProfilePlan(string p) => engine.Plan(p, cat.Resolve(p));
Check(cat.Items.Values.Count(t => t.Id.StartsWith("bx.")) == 187, "OpenBoosterX");
Check(cat.Items.Values.Count(t => t.Id.StartsWith("winutil.")) == 69, "Winutil");
Check(cat.Items.Values.Count(t => t.Pack == "rust") == 5, "rust pack");
Check(cat.Items.Values.Select(t => t.Pack).Distinct().Count() == 15, "14+1 packs");
Check(cat.Items.Values.Count(t => t.Enabled) >= 90, "writable catalog");
Check(cat.Items.Values.All(t => !t.Enabled || t.States.Length > 0 && t.Complete), "no incomplete writable steps");
Check(cat.Profiles.Count == 9, "presets");
Check(Files.Resource<JsonElement[]>("allServices.json").Length == 740, "services");
Check(Files.Resource<JsonElement[]>("NameExeList.json").Length == 11813, "game index");
foreach (var p in cat.Profiles.Values)
{
    var plan = ProfilePlan(p.Id);
    Check(plan.Errors.Count == 0 && plan.Count > 0, p.Id + " dry-run");
    var tx = engine.Apply(plan);
    Check(tx.Status == "Applied" && tx.Steps.All(s => s.Status == "Verified"), p.Id + " verify");
    Check(engine.Apply(ProfilePlan(p.Id)).Status == "Unchanged", p.Id + " idempotency");
    Check(engine.Rollback(tx.Id).Single().Status == "Restored" && tx.Steps.All(s => sim.Read(s.Target) == s.Before), p.Id + " restore");
}
var gaming = ProfilePlan("gaming");
Check(gaming.Steps.Count == 5, "inheritance");
var conflict = engine.Plan("conflict", new() { { "power.high", "ON" }, { "power.quiet", "ON" } });
Check(conflict.Errors.Count > 0, "conflict");
Throws(() => engine.Apply(conflict), "block conflict");
var same = engine.Plan("duplicate", new() { { "gaming.mode", "ON" }, { "rust.game-mode-on", "ON" } });
Check(same.Count == 1 && same.Warnings.Count == 1, "merge identical");
sim.OnAC = false;
Check(ProfilePlan("rust").Errors.Count > 0, "battery");
sim.OnAC = true;
var comp = ProfilePlan("rust-competitive");
Check(comp.Reboot && comp.Count == 4 && comp.Warnings.Count == 1, "Nagle skip");
Check(engine.Plan("rust", cat.Resolve("rust-competitive"), new(null, Guid.NewGuid().ToString())).Count == 6, "Nagle GUID");
Check(engine.Plan("rust", cat.Resolve("rust-competitive"), new(null, "../")).Errors.Count > 0, "bad GUID");
sim.Build = 17763;
Check(ProfilePlan("rust-competitive").Errors.Count > 0, "HAGS build");
sim.Build = 26100;
Check(cat.Items.Values.First(t => t.Title == "SuggestedAppsStartMenu").Incompatible(sim.Build) != null, "NoSupport W11");
var safe = ProfilePlan("safe");
var first = safe.Steps.First();
sim.Write(first.Target, first.Before, "D:7");
Throws(() => engine.Apply(safe), "stale plan");
sim.Write(first.Target, "D:7", first.Before);
sim.FailOn = sim.Writes + 2;
Throws(() => engine.Apply(safe), "fault after second write");
Check(engine.History()[0].Status == "Restored" && ProfilePlan("safe").Count == 3, "failure rollback");
var orphan = new Transaction("deadbeef", "crash", DateTimeOffset.UtcNow, [first with { Status = "Intent" }]);
orphan.Checksum = orphan.Hash();
Files.Save(Path.Combine(root, "journal", "deadbeef.json"), orphan);
sim.Write(first.Target, first.Before, first.After);
Check(engine.Recover().Length == 1 && sim.Read(first.Target) == first.Before, "crash between intent and verify");
var external = engine.Apply(safe);
sim.Write(first.Target, first.After, "D:7");
Check(engine.Rollback(external.Id).First().Status == "RecoveryRequired" && sim.Read(first.Target) == "D:7", "preserve external changes");
sim.Write(first.Target, "D:7", first.After);
Check(engine.Rollback(external.Id).Single().Status == "Restored", "retry rollback");
var part = engine.Apply(safe);
Check(engine.Rollback(part.Id, first.Id).Single().Status == "Partial", "per-tweak rollback");
engine.Rollback("all");
var guard = new Guard(engine);
var start = DateTimeOffset.UtcNow;
guard.Tick(true, start);
Check(guard.Status == "Active", "guard start");
guard.Tick(false, start);
guard.Tick(false, start.AddSeconds(4));
Check(guard.Status == "Cooldown", "cooldown");
guard.Tick(true, start.AddSeconds(4));
Check(guard.Status == "Active", "relaunch");
guard.Tick(false, start.AddSeconds(6));
guard.Tick(false, start.AddSeconds(11));
Check(guard.Status == "Armed" && ProfilePlan("safe").Count == 3, "5s restore");
guard.Tick(true, start);
sim.OnAC = false;
guard.Tick(true, start);
Check(guard.Status == "Paused" && ProfilePlan("safe").Count == 3, "guard unplug");
sim.OnAC = true;
guard.Tick(true, start);
using (var active = new FileStream(Path.Combine(root, "guard.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None)) Check(engine.Recover().Length == 0, "live guard session protected");
Check(engine.Recover().Length == 1 && ProfilePlan("safe").Count == 3, "guard orphan");
guard.Stop();
var t1 = cat.Items["gaming.mode"];
cat.Install(new("user.test", new() { { t1.Id, "ON" } }));
Check(new Catalog(root).Resolve("user.test").Count == 1, "profile persistence");
Throws(() => cat.Install(new("user.test", new() { { t1.Id, "ON" } }, "user.test")), "cycle");
Throws(() => cat.Install(new("user../escape", new() { { t1.Id, "ON" } })), "path traversal");
Throws(() => cat.Install(new("user.invalid", new() { { t1.Id, "BOGUS" } })), "bad state");
var custom = Path.Combine(root, "custom.json");
Files.Save(custom, t1 with { Id = "user.gaming" });
cat.LoadCustom(custom, true);
Check(new Catalog(root).Items["user.gaming"].Source == "User", "custom tweak");
Files.Save(custom, t1 with { Id = "user.unsafe", Steps = [new("CMD", "unsafe", "x", new() { { "ON", "1" } })] });
Throws(() => cat.LoadCustom(custom, true), "deny shell");
using (var locked = File.Open(Path.Combine(root, "lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None)) Throws(() => engine.Apply(ProfilePlan("safe")), "writer lock");
var csv = Path.Combine(root, "run.csv");
File.WriteAllLines(csv, new[] { "Application,MsBetweenPresents,ProcessID" }.Concat(Enumerable.Repeat("\"Test, A\",10,42", 990)).Concat(Enumerable.Repeat("\"Test, A\",50,42", 10)).Append("\"Test, A\",NA,42"));
var run = Measure.Parse(csv);
Check(run.Frames == 1000 && run.Invalid == 1 && run.Low1 == 20 && run.Low01 == 20 && run.Stutter == .01, "CSV, percentiles and stutter");
var a = Enumerable.Repeat(run, 4).ToArray();
var b = a.Select(r => r with { Fps = 120 }).ToArray();
Check(Measure.Compare(a, b).Verdict == "Improved", "bootstrap improved");
Check(Measure.Compare(b, a).Verdict == "Regressed", "bootstrap regressed");
Check(Measure.Compare(a, a).Verdict == "NoChange", "noise");
Check(Measure.Compare([run], a).Verdict == "Inconclusive", "short experiment");
Measure.Report(Measure.Compare(a, b, "<script>"), root);
Check(!File.ReadAllText(Path.Combine(root, "report.html")).Contains("<script>"), "HTML encoding");
var watch = Stopwatch.StartNew();
int n = cat.Items.Values.Concat(cat.Items.Values).Count(t => t.Description.Contains("telemetry", StringComparison.OrdinalIgnoreCase));
Check(n > 0 && watch.ElapsedMilliseconds < 100, "search >1000");
var all = cat.Items.Values.Where(t => t.Enabled && t.Incompatible(sim.Build) == null).SelectMany(t => t.States.Select(s => (t, s))).ToArray();
foreach (var (t, state) in all)
{
    var plan = engine.Plan(t.Id, new() { { t.Id, state } }, new(null, Guid.NewGuid().ToString()));
    if (plan.Errors.Count != 0)
        throw new Exception(t.Id + " " + string.Join(";", plan.Errors));
    var tx = engine.Apply(plan);
    if (tx.Status == "Applied" && (engine.Rollback(tx.Id).Single().Status != "Restored" || tx.Steps.Any(c => sim.Read(c.Target) != c.Before)))
        throw new Exception(t.Id);
}
Check(all.Length > 100, "state round trips " + all.Length);
var damaged = Path.Combine(root, "journal", "deadbeef.json");
File.WriteAllText(damaged, File.ReadAllText(damaged).Replace("crash", "altered"));
Check(engine.History().Any(tx => tx.Status == "Corrupt"), "WAL corruption detection");
Throws(() => engine.Apply(ProfilePlan("safe")), "corrupt WAL blocks writes");
Console.WriteLine($"Passed {count} tests");
class Fault(string path) : Sandbox(path)
{
    public int Writes, FailOn = -1;
    public override void Write(string t, string b, string v)
    {
        base.Write(t, b, v);
        if (++Writes == FailOn)
            throw new IOException("injected");
    }
}
