using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Opti;
using Studio;
AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).SetupWithoutStarting();
string dir = Path.GetFullPath(args[0]);
Directory.CreateDirectory(dir);
var state = Path.Combine(dir, Guid.NewGuid().ToString("N"));
var host = new Engine(new Catalog(state), new Sandbox(state));
host.Catalog.Settings.Motion = false;
var shell = new Shell(host);
shell.Show();
var loading = shell.Start();
while (!loading.IsCompleted) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
void Snap(string file)
{
    Dispatcher.UIThread.RunJobs();
    using var frame = shell.CaptureRenderedFrame() ?? throw new Exception("No image");
    frame.Save(Path.Combine(dir, file + ".png"));
    if (file is "windows" or "overview" or "history" or "22")
    {
        foreach (var label in shell.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text ?? ""))
            if (label is "ON" or "OFF" or "Детали" || new[] { "REG|", "HKCU", "builtin.", "ai-recall", "Safe", "D:1" }.Any(label.Contains))
                throw new Exception($"Technical text in {file}: {label}");
    }
    Console.WriteLine(file + " " + string.Join(" ", shell.GetVisualDescendants().OfType<TextBlock>().Skip(10).Take(4).Select(t => t.Text)));
}
host.Catalog.Settings.Motion = true;
shell.PlayIntro(false);
foreach (var instant in new[] { 2.4, 4.0, 5.6, 6.6, 7.5, 8.4, 8.9 })
{
    shell.IntroFrame(instant);
    Snap("intro" + (int)(instant * 10));
}
shell.KeyPressQwerty(Avalonia.Input.PhysicalKey.Escape, Avalonia.Input.RawInputModifiers.None);
if (args.Contains("intro")) return;
if (args.Length == 1)
    foreach (int i in Enumerable.Range(0, 24).Where(i => i != 22))
    {
        shell.Go(i);
        for (int j = 0; j < 4; j++)
        {
            Thread.Sleep(20);
            Dispatcher.UIThread.RunJobs();
        }
        Snap(i.ToString());
    }
void WaitUntil(Func<bool> ready, string goal)
{
    var timer = System.Diagnostics.Stopwatch.StartNew();
    do
    {
        Dispatcher.UIThread.RunJobs();
        shell.UpdateLayout();
        if (ready())
            return;
        Thread.Sleep(20);
    } while (timer.Elapsed < TimeSpan.FromSeconds(45));
    var labels = shell.GetVisualDescendants().OfType<TextBlock>()
        .Select(block => block.Text).Where(label => !string.IsNullOrEmpty(label)).TakeLast(12);
    throw new TimeoutException($"Waiting for {goal}: {string.Join(" / ", labels)}");
}

Button? FindButton(string name) => shell.GetVisualDescendants().OfType<Button>()
    .FirstOrDefault(btn => btn.IsEffectivelyEnabled && Avalonia.Automation.AutomationProperties.GetName(btn) == name);

void Click(string name)
{
    WaitUntil(() => FindButton(name) != null, name);
    FindButton(name)!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
}
void CheckCount(int expected)
{
    shell.UpdateLayout();
    if (Switches().Length != expected)
        throw new Exception($"Expected {expected} switches, found {Switches().Length}");
}
shell.Go(0);
Click("Windows");
CheckCount(8);
Click("Проводник");
CheckCount(3);
Click("Оформление");
CheckCount(2);
Click("Быстродействие");
CheckCount(3);
Click("Все параметры");
CheckCount(8);
Click("Rust");
Click("Память");
Click("История");
Click("Настройки");
CheckCount(3);
Click("Обзор");
CheckCount(3);
Click("Быстрая оптимизация");
WaitUntil(() => FindButton("Отменить оптимизацию") != null, "one-click optimization");
var first = host.History().Single();
if (first.Status != "Applied" || first.Steps.Count != 5 || first.Steps.Any(s => !s.Target.StartsWith(@"REG|HKCU\"))) throw new Exception("Unexpected quick changes");
Snap("overview");
shell.Go(4);
Snap("history");
Click("Откат");
Click("Подтвердить");
WaitUntil(() => host.History().FirstOrDefault()?.Status == "Restored" && shell.GetVisualDescendants().OfType<Button>().Any(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Откатить всё"), "restore");
host.Catalog.Settings.Disabled.Add("privacy");
shell.Go(0);
Click("Быстрая оптимизация");
WaitUntil(() => FindButton("Отменить оптимизацию") != null, "reduced quick set");
if (host.History()[0].Steps.Single().Id != "gaming.mode") throw new Exception("Disabled pack modified");
Click("Отменить оптимизацию");
WaitUntil(() => FindButton("Быстрая оптимизация") != null, "undo quick");
if (host.History().Any(t => t.Status != "Restored")) throw new Exception("Undo failed");
host.Catalog.Settings.Disabled.Clear();
shell.Go(2);
shell.UpdateLayout();
ToggleSwitch[] Switches() => shell.GetVisualDescendants().OfType<ToggleSwitch>().ToArray();
if (Switches().Length != 8) throw new Exception("Expected eight switches");
void Set(int index, bool on)
{
    var t = Switches()[index];
    if (t.IsChecked == on)
        throw new Exception("Invalid starting state");
    t.Focus();
    shell.KeyPressQwerty(Avalonia.Input.PhysicalKey.Space, Avalonia.Input.RawInputModifiers.None);
    shell.KeyReleaseQwerty(Avalonia.Input.PhysicalKey.Space, Avalonia.Input.RawInputModifiers.None);
    WaitUntil(() => t.IsEffectivelyEnabled && t.IsChecked == on, "toggle");
}
Set(0, true);
Set(2, true);
Set(5, true);
Snap("windows");
Set(0, false);
if (host.Detect(host.Catalog.Items["gaming.dvr"]) != "Inactive") throw new Exception("Wrong toggle state");
var menu = host.Catalog.Items["performance.menu"].Steps.Single().Target;
host.Host.Write(menu, "-", "S:317");
shell.Go(2);
shell.UpdateLayout();
Set(1, true);
if (host.Host.Read(menu) != "S:150") throw new Exception("Menu delay was not applied");
Set(1, false);
if (host.Host.Read(menu) != "S:317") throw new Exception("Custom value lost");
shell.Width = 980;
shell.Height = 680;
Click("Обзор");
CheckCount(3);
if (Switches()[2].IsChecked != true) throw new Exception("Stale shortcut");
Snap("compact");
host.Catalog.Settings.Advanced = true;
shell.Go(2);
Snap("compact-advanced");
var close = FindButton("Закрыть") ?? throw new Exception("Missing close button");
var closeAt = close.TranslatePoint(new Point(close.Bounds.Width, 0), shell);
if (closeAt == null || closeAt.Value.X > shell.Bounds.Width) throw new Exception($"Clipped title bar {closeAt}");
Click("Инструменты");
shell.UpdateLayout();
Snap("menu");
Click("Автозагрузка");
WaitUntil(() => shell.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Автозагрузка"), "tools menu");
shell.Width = 1220;
shell.Height = 804;
shell.Go(2);
Click("Все настройки");
Snap("catalog");
host.Catalog.Settings.Advanced = false;
shell.Go(6);
Click("План");
WaitUntil(() => FindButton("Применить в песочнице") != null, "advanced plan");
Snap("22");
Click("Применить в песочнице");
WaitUntil(() => FindButton("Откат") != null, "advanced apply");
for (int i = 0; i < 6; i++)
{
    host.Catalog.Settings.Theme = i;
    host.Catalog.Settings.English = i % 2 == 1;
    shell.Go(0);
    Snap("theme" + i);
}
shell.Close();
Console.WriteLine("PASS navigation, filters, compact window, intro, 24 pages, one-click apply, disabled packs, switches, restore, plans and themes");
