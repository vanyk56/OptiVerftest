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
var shell = new Shell(host);
shell.Show();
var loading = shell.Start();
while (!loading.IsCompleted) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
void Snap(string file)
{
    Dispatcher.UIThread.RunJobs();
    using var frame = shell.CaptureRenderedFrame() ?? throw new Exception("No image");
    frame.Save(Path.Combine(dir, file + ".png"));
    Console.WriteLine(file + " " + string.Join(" ", shell.GetVisualDescendants().OfType<TextBlock>().Skip(10).Take(4).Select(t => t.Text)));
}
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
        if (ready()) return;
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
shell.Go(0);
Click("Быстрая оптимизация");
WaitUntil(() => FindButton("Применить в песочнице") != null, "plan");
Snap("22");
Click("Применить в песочнице");
WaitUntil(() => FindButton("Откат") != null, "history");
Snap("history");
if (host.History()[0].Status != "Applied") throw new Exception("Apply failed");
shell.Go(0);
Snap("overview");
shell.Go(4);
Click("Откат");
Click("Подтвердить");
WaitUntil(() => host.History().FirstOrDefault()?.Status == "Restored" && FindButton("Откатить всё") != null, "restore");
if (host.History()[0].Status != "Restored") throw new Exception("Restore failed");
for (int i = 0; i < 6; i++)
{
    host.Catalog.Settings.Theme = i;
    host.Catalog.Settings.English = i % 2 == 1;
    shell.Go(0);
    Snap("theme" + i);
}
shell.Close();
Console.WriteLine("PASS 24 pages, apply, restore and themes");
