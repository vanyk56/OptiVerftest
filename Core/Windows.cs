using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;
namespace Opti;

public sealed partial class Windows : IProvider
{
    public int Build => Environment.OSVersion.Version.Build;
    [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus([Out] byte[] status);
    [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr key, out IntPtr guid);
    [DllImport("powrprof.dll")] static extern uint PowerSetActiveScheme(IntPtr key, ref Guid guid);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr h);
    public bool OnAC
    {
        get
        {
            var buf = new byte[12];
            return OperatingSystem.IsWindows() && GetSystemPowerStatus(buf) && buf[0] == 1;
        }
    }
    public static string? RustPath(string? input)
    {
        bool Valid(string? p) => p != null && Path.IsPathFullyQualified(p) && !p.StartsWith('\\') && Regex.IsMatch(Path.GetFileName(p), @"^Rust(Client)?\.exe$", RegexOptions.IgnoreCase) && File.Exists(p);
        if (!string.IsNullOrWhiteSpace(input) && input != "auto")
            return Valid(input) ? Path.GetFullPath(input) : null;
        if (!OperatingSystem.IsWindows())
            return null;
        var steam = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")?.GetValue("SteamPath") as string;
        if (steam == null)
            return null;
        var roots = new List<string> { steam };
        var vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        if (File.Exists(vdf))
            foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s*\"([^\"]+)\""))
                roots.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
        return roots.SelectMany(r => new[] { "RustClient.exe", "Rust.exe" }.Select(n => Path.GetFullPath(Path.Combine(r, "steamapps", "common", "Rust", n)))).FirstOrDefault(Valid);
    }
    public static string Tool(string exe, params string[] args)
    {
        var si = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, exe)) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8 };
        foreach (var a in args)
            si.ArgumentList.Add(a);
        using var p = Process.Start(si) ?? throw new IOException(exe);
        var output = p.StandardOutput.ReadToEndAsync();
        var err = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(120000))
        {
            p.Kill(true);
            throw new TimeoutException(exe);
        }
        if (p.ExitCode != 0)
            throw new IOException(exe + " " + p.ExitCode + " " + err.Result[..Math.Min(400, err.Result.Length)]);
        return output.Result.Trim();
    }
    public static string PS(string script) => Tool(@"WindowsPowerShell\v1.0\powershell.exe", "-NoProfile", "-NonInteractive", "-Command", "$ErrorActionPreference='Stop';[Console]::OutputEncoding=[Text.Encoding]::UTF8;" + script);
    public static string[] Query(string cls, string fields)
    {
        using var search = new ManagementObjectSearcher("SELECT " + fields + " FROM " + cls) { Options = { Timeout = TimeSpan.FromSeconds(8) } };
        using var results = search.Get();
        var rows = new List<string>();
        foreach (ManagementObject row in results)
        {
            using (row)
                rows.Add(string.Join(" · ", fields.Split(',').Select(k => row[k]?.ToString()?.Trim() ?? "—")));
        }
        return rows.ToArray();
    }
    static readonly Lazy<string[]> Apps = new(() => PS("Get-AppxPackage | Select-Object -ExpandProperty Name").Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries));
    public static string AppInstalled(string name)
    {
        try
        {
            return name.Contains('[') || name.Contains('*') ? "Unknown" : Apps.Value.Contains(name, StringComparer.OrdinalIgnoreCase) ? "Inactive" : "Active";
        }
        catch { return "Unknown"; }
    }
    static dynamic TaskItem(string path)
    {
        dynamic svc = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")!)!;
        svc.Connect();
        return svc.GetFolder(@"\").GetTask(path);
    }
    static (RegistryKey hive, string path) Reg(string path) => path.StartsWith(@"HKCU\", StringComparison.OrdinalIgnoreCase) ? (Registry.CurrentUser, path[5..]) : path.StartsWith(@"HKLM\", StringComparison.OrdinalIgnoreCase) ? (Registry.LocalMachine, path[5..]) : throw new InvalidOperationException("Hive");
    public string Read(string target)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Windows");
        var p = target.Split('|');
        if (p.Length != 3)
            throw new InvalidDataException("target");
        switch (p[0])
        {
            case "APPX":
                return AppState(p[2]);
            case "SERVICE_STATE":
                return ServiceState(p[2]);
            case "TCP":
                return Tcp(p[2]);
            case "CPU_AC":
                return CpuSetting(p);
            case "POWER":
                if (PowerGetActiveScheme(0, out var ptr) != 0)
                    throw new IOException("PowerGetActiveScheme");
                try
                {
                    return Marshal.PtrToStructure<Guid>(ptr).ToString();
                }
                finally { LocalFree(ptr); }
            case "TASK":
                return TaskItem(p[2]).Enabled ? "1" : "0";
            case "SERVICE":
                using (var service = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + p[2]))
                {
                    if (service?.GetValue("DelayedAutoStart") is 1)
                        throw new InvalidOperationException("Отложенный запуск защищён");
                    return service?.GetValue("Start")?.ToString() ?? throw new IOException("Служба не найдена");
                }
            case "REG":
                var (h, k) = Reg(p[1]);
                using (var key = h.OpenSubKey(k))
                {
                    if (key == null && k.Contains(@"\Interfaces\"))
                        throw new IOException("Адаптер не найден");
                    var value = key?.GetValue(p[2], null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                    if (value == null)
                        return "-";
                    return key!.GetValueKind(p[2]) switch
                    {
                        RegistryValueKind.DWord => "D:" + unchecked((uint)(int)value),
                        RegistryValueKind.String => "S:" + value,
                        _ => throw new NotSupportedException("Тип защищён от перезаписи")
                    };
                }
            default:
                throw new NotSupportedException(p[0]);
        }
    }
    static readonly Lazy<Tweak[]> Allowed = new(() => new Catalog("", false).Items.Values.Where(x => x.Enabled).ToArray());
    static bool Known(string target)
    {
        if (target.StartsWith("CPU_AC|") && target.Split('|') is [_, var scheme, var setting] && Guid.TryParseExact(scheme, "D", out _))
            return Allowed.Value.SelectMany(x => x.Steps).Any(s => s.Kind == "CPU_AC" && s.Name == setting);
        if (Allowed.Value.SelectMany(t => t.Steps).Any(s => s.Target == target && !target.Contains("{{")))
            return true;
        foreach (var s in Allowed.Value.Where(x => x.Pack == "rust").SelectMany(t => t.Steps))
        {
            var parts = target.Split('|');
            if (parts.Length != 3)
                continue;
            if (s.Name == "{{param:gameExePath}}" && s.Target.Replace(s.Name, parts[2]) == target && Regex.IsMatch(parts[2], @"^[A-Za-z]:\\[^|]*\\Rust(Client)?\.exe\z", RegexOptions.IgnoreCase))
                return true;
            if (s.Path.EndsWith("{{param:ifGuid}}") && Guid.TryParseExact(parts[1].Split('\\').Last(), "B", out var g) && s.Target.Replace("{{param:ifGuid}}", g.ToString("B")) == target)
                return true;
        }
        return false;
    }
    public void Write(string target, string expected, string value)
    {
        if (!Known(target) || Read(target) != expected)
            throw new IOException("Запись отклонена, обновите план");
        if (target.StartsWith("APPX|"))
        {
            ChangeApp(target.Split('|')[2], expected, value);
            return;
        }
        if (target.StartsWith("CPU_AC|"))
        {
            CpuSetting(target.Split('|'), value);
            return;
        }
        if (target.StartsWith("POWER|"))
        {
            Guid id = Guid.Parse(value);
            if (PowerSetActiveScheme(0, ref id) != 0)
                throw new IOException("Схема питания недоступна на этом ПК");
            return;
        }
        if (target.StartsWith(@"REG|HKCU\", StringComparison.OrdinalIgnoreCase))
        {
            SetReg(target, value);
            return;
        }
        var si = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "OptiVerf.Broker.exe")) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
        foreach (var str in new[] { target, expected, value })
            si.ArgumentList.Add(Convert.ToBase64String(Encoding.UTF8.GetBytes(str)));
        using var proc = Process.Start(si) ?? throw new IOException("UAC");
        proc.WaitForExit();
        if (proc.ExitCode != 0)
            throw new IOException("Broker " + proc.ExitCode);
    }
    static void SetReg(string target, string v)
    {
        var p = target.Split('|');
        var (h, path) = Reg(p[1]);
        if (v == "-")
        {
            using var key = h.OpenSubKey(path, true);
            key?.DeleteValue(p[2], false);
            return;
        }
        using var k = path.Contains(@"\Interfaces\") ? h.OpenSubKey(path, true) ?? throw new IOException("Адаптер не найден") : h.CreateSubKey(path, true);
        if (v.StartsWith("D:"))
            k.SetValue(p[2], unchecked((int)uint.Parse(v[2..])), RegistryValueKind.DWord);
        else if (v.StartsWith("S:"))
            k.SetValue(p[2], v[2..], RegistryValueKind.String);
        else
            throw new InvalidDataException();
        k.Flush();
    }
    public static void RestorePoint()
    {
        var si = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "OptiVerf.Broker.exe")) { UseShellExecute = true, Verb = "runas", Arguments = "--restore-point", WindowStyle = ProcessWindowStyle.Hidden };
        using var proc = Process.Start(si) ?? throw new IOException("UAC");
        proc.WaitForExit();
        if (proc.ExitCode != 0)
            throw new IOException("Не удалось создать точку восстановления. Проверьте защиту системы и ограничение Windows на частоту создания.");
    }
    public static int Broker(string[] args)
    {
        if (args is ["--restore-point"])
        {
            var id = Guid.NewGuid().ToString("N");
            PS("Checkpoint-Computer -Description 'OptiVerf " + id + "' -RestorePointType MODIFY_SETTINGS; if(!(Get-ComputerRestorePoint | Where-Object Description -eq 'OptiVerf " + id + "')){throw 'Restore point'}");
            return 0;
        }
        if (args.Length != 3 || args.Any(a => a.Length > 1024))
            return 2;
        var a = args.Select(s => Encoding.UTF8.GetString(Convert.FromBase64String(s))).ToArray();
        var target = a[0];
        var value = a[2];
        var p = target.Split('|');
        if (!Known(target) || new Windows().Read(target) != a[1])
            return 3;
        switch (p[0])
        {
            case "REG" when p[1].StartsWith(@"HKLM\") && value is "-" or "D:0" or "D:1" or "D:2":
                SetReg(target, value);
                break;
            case "SERVICE_STATE" when value is "0" or "1":
                ServiceState(p[2], value);
                break;
            case "TCP":
                Tcp(p[2], value);
                break;
            case "TASK" when value is "0" or "1":
                TaskItem(p[2]).Enabled = value == "1";
                break;
            case "SERVICE" when value is "2" or "3" or "4":
                if (value == "4" && PS("(@(Get-Service -Name '" + p[2] + "').DependentServices | Measure-Object).Count") != "0")
                    return 5;
                Tool("sc.exe", "config", p[2], "start=", value == "2" ? "auto" : value == "3" ? "demand" : "disabled");
                break;
            default:
                return 4;
        }
        return new Windows().Read(target) == value ? 0 : 6;
    }
}
