using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Opti;

namespace Studio;

public class App : Application
{
    [STAThread] public static void Main(string[] args) => AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark;
    }
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new Shell(Engine.Open(!OperatingSystem.IsWindows() || desktop.Args?.Contains("--sandbox") == true));
            desktop.MainWindow = window;
            if (OperatingSystem.IsWindows())
            {
                var tray = new TrayIcon { Icon = window.Icon, ToolTipText = "OptiVerf • Studio", IsVisible = true };
                tray.Clicked += (_, _) => { window.Show(); window.Activate(); };
                TrayIcon.SetIcons(this, new() { tray });
                desktop.Exit += (_, _) => tray.Dispose();
            }
            window.Opacity = 0;
            window.Opened += async (_, _) =>
            {
                var startup = window.Start();
                window.Opacity = 1;
                await startup;
            };
        }
        base.OnFrameworkInitializationCompleted();
    }
}
