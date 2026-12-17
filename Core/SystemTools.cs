using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
namespace Opti;

public record Machine(string Cpu, string Gpu, string Bios, string Board, string Disk, ulong Total, ulong Free, string OS)
{
    public static Machine Get()
    {
        string Get(string c, string f)
        {
            try
            {
                return string.Join(" / ", Windows.Query("Win32_" + c, f));
            }
            catch { return "—"; }
        }
        var ram = Memory();
        return new(OperatingSystem.IsWindows() ? Get("Processor", "Name") : RuntimeInformation.ProcessArchitecture.ToString(), Get("VideoController", "Name"), Get("BIOS", "SMBIOSBIOSVersion,Manufacturer"), Get("BaseBoard", "Manufacturer,Product"), Get("DiskDrive", "Model"), ram.total, ram.free, RuntimeInformation.OSDescription);
    }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx([In, Out] byte[] memory);
    public static (ulong total, ulong free) Memory()
    {
        if (OperatingSystem.IsWindows())
        {
            byte[] buf = new byte[64];
            buf[0] = 64;
            if (GlobalMemoryStatusEx(buf))
                return (BitConverter.ToUInt64(buf, 8), BitConverter.ToUInt64(buf, 16));
        }
        else if (File.Exists("/proc/meminfo"))
        {
            var lines = File.ReadAllLines("/proc/meminfo");
            ulong Val(string k) => ulong.Parse(lines.First(x => x.StartsWith(k)).Split(' ', StringSplitOptions.RemoveEmptyEntries)[1]) * 1024;
            return (Val("MemTotal:"), Val("MemAvailable:"));
        }
        return (0, 0);
    }
    public static string[] Inventory(string section)
    {
        if (section == "network")
            return NetworkInterface.GetAllNetworkInterfaces().Select(x => $"{x.Name} · {x.OperationalStatus} · {x.Id}").ToArray();
        if (!OperatingSystem.IsWindows())
            return ["Windows only"];
        return section switch
        {
            "services" => Windows.Query("Win32_Service", "Name,DisplayName,StartMode,State"),
            "startup" => Windows.Query("Win32_StartupCommand", "Name,Location"),
            "devices" => Windows.Query("Win32_PnPEntity", "Name,PNPClass,Manufacturer,Status,ConfigManagerErrorCode"),
            "tasks" => Windows.PS("Get-ScheduledTask | ForEach-Object { $_.TaskPath + $_.TaskName + ' · ' + $_.State }").Split('\n'),
            "apps" => Windows.PS("Get-AppxPackage | ForEach-Object { $_.Name + ' · ' + $_.Version }").Split('\n'),
            "power" => Windows.Tool("powercfg.exe", "/list").Split('\n'),
            "events" => Windows.PS("Get-WinEvent -FilterHashtable @{LogName='System','Application';Id=17,18,19,41,4101,1000,1001;StartTime=(Get-Date).AddDays(-7)} -MaxEvents 100 -ErrorAction SilentlyContinue | Where-Object ProviderName -match 'WHEA|Kernel-Power|Display|Application Error|BugCheck|WER-SystemError' | ForEach-Object { $_.TimeCreated.ToString('s')+' · '+$_.ProviderName+' · '+$_.Id }").Split('\n'),
            "memory" => Windows.Query("Win32_PhysicalMemory", "Manufacturer,PartNumber,ConfiguredClockSpeed,Capacity"),
            "cpu" => Windows.Query("Win32_Processor", "Name,NumberOfCores,NumberOfLogicalProcessors,MaxClockSpeed"),
            _ => throw new ArgumentException(section)
        };
    }
    public static string Sensors()
    {
        if (!OperatingSystem.IsWindows() || Guard.Playing())
            throw new InvalidOperationException("Датчики доступны в Windows вне сессии Rust");
        return Windows.Tool(Path.Combine(AppContext.BaseDirectory, "SensorsHost.exe"), "--read");
    }
    public static string Pbo()
    {
        var cpu = string.Join("\n", Inventory("cpu"));
        if (!cpu.Contains("AMD", StringComparison.OrdinalIgnoreCase))
            return cpu + "\nPBO недоступен. Требуется совместимый процессор AMD.";
        var conflicts = Process.GetProcesses().Select(p => { using (p) { try { return p.ProcessName; } catch { return ""; } } }).Where(n => n.Contains("RyzenMaster", StringComparison.OrdinalIgnoreCase) || n.StartsWith("HWiNFO", StringComparison.OrdinalIgnoreCase));
        if (System.Runtime.Intrinsics.X86.X86Base.IsSupported)
        {
            var id = System.Runtime.Intrinsics.X86.X86Base.CpuId(1, 0).Eax;
            int family = (id >> 8) & 15, model = (id >> 4) & 15;
            if (family is 6 or 15)
                model += ((id >> 16) & 15) << 4;
            if (family == 15)
                family += (id >> 20) & 255;
            string generation = family switch
            {
                0x17 => "Zen / Zen+ / Zen 2",
                0x19 => "Zen 3 / Zen 4",
                0x1a => "Zen 5",
                _ => "—"
            };
            cpu += $"\nCPUID   {family:X2}h / {model:X2}h   ·   {generation}";
        }
        return cpu + "\nSMU / Curve Optimizer — доступ не подтверждён. Запись отключена. Нестабильный CO может вызвать WHEA и потерю данных.\n" + string.Join(", ", conflicts);
    }
}
public record Candidate(string FileName, long Bytes, DateTime Modified);
public static class Cleanup
{
    public static Candidate[] Scan()
    {
        if (!OperatingSystem.IsWindows())
            return [];
        var dir = new DirectoryInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp"));
        if (!dir.Exists || dir.Attributes.HasFlag(FileAttributes.ReparsePoint))
            return [];
        List<Candidate> files = [];
        foreach (var f in dir.EnumerateFiles("*.tmp", SearchOption.TopDirectoryOnly))
        {
            try
            {
                if (!f.Extension.Equals(".tmp", StringComparison.OrdinalIgnoreCase) || f.LastWriteTimeUtc > DateTime.UtcNow.AddDays(-7) || (f.Attributes & (FileAttributes.ReadOnly | FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Hidden)) != 0)
                    continue;
                using var check = f.Open(FileMode.Open, FileAccess.Read, FileShare.None);
                files.Add(new(f.FullName, f.Length, f.LastWriteTimeUtc));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return files.ToArray();
    }
    public static long Delete(IEnumerable<Candidate> selected)
    {
        var eligible = Scan().ToHashSet();
        long bytes = 0;
        foreach (var f in selected.Distinct().Where(eligible.Contains))
        {
            try
            {
                using var handle = new FileStream(f.FileName, FileMode.Open, FileAccess.Read, FileShare.None, 4096, FileOptions.DeleteOnClose);
                bytes += f.Bytes;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return bytes;
    }
}
public sealed class Guard(Engine engine)
{
    public static bool Playing() => new[] { "RustClient", "Rust" }.Any(n =>
    {
        var ps = Process.GetProcessesByName(n);
        foreach (var p in ps)
            p.Dispose();
        return ps.Length > 0;
    });
    string? session; DateTimeOffset? ended; bool failed;
    public string Status { get; private set; } = "Armed";
    public void Tick(bool running, DateTimeOffset now)
    {
        if (!running)
            failed = false;
        if (!engine.Host.OnAC || engine.Catalog.Settings.Disabled.Overlaps(["gaming", "rust"]))
        {
            Stop();
            Status = "Paused";
            return;
        }
        if (running)
            ended = null;
        if (session == null && running && !failed)
        {
            var p = engine.Plan("guard.rust", new() { { "power.high", "ON" }, { "rust.game-mode-on", "ON" } });
            try
            {
                var t = engine.Apply(p, true);
                session = t.Status == "Unchanged" ? "unchanged" : t.Id;
                Status = "Active";
            }
            catch { failed = true; Status = "Failed"; throw; }
        }
        else if (!running && session != null)
        {
            ended ??= now;
            Status = "Cooldown";
            if (now - ended >= TimeSpan.FromSeconds(5))
                Stop();
        }
        else if (session == null && !failed)
            Status = "Armed";
        else if (session != null)
            Status = "Active";
    }
    public void Stop()
    {
        if (session != null && session != "unchanged")
        {
            var result = engine.Rollback(session);
            if (result.Any(t => t.Status != "Restored"))
                throw new IOException("Guard: RecoveryRequired");
        }
        session = null;
        ended = null;
        Status = "Armed";
    }
    public async Task Watch(CancellationToken token, Action<string> notify)
    {
        engine.Recover();
        using var owner = new FileStream(Path.Combine(engine.Root, "guard.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        try
        {
            while (!token.IsCancellationRequested)
            {
                Tick(Playing(), DateTimeOffset.UtcNow);
                notify(Status);
                await Task.Delay(500, token);
            }
        }
        catch (OperationCanceledException) { }
        finally { Stop(); notify("Off"); }
    }
}
