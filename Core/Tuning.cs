using System.Runtime.InteropServices;
namespace Opti;

public sealed partial class Windows
{
    [DllImport("powrprof.dll")] static extern uint PowerReadACValueIndex(IntPtr key, ref Guid scheme, ref Guid group, ref Guid setting, out uint value);
    [DllImport("powrprof.dll")] static extern uint PowerWriteACValueIndex(IntPtr key, ref Guid scheme, ref Guid group, ref Guid setting, uint value);
    static string CpuSetting(string[] parts, string? next = null)
    {
        Guid scheme = Guid.Parse(parts[1]), sub = Guid.Parse("54533251-82be-4824-96c1-47b60b740d00"), setting = Guid.Parse(parts[2]);
        if (next != null)
        {
            uint n = uint.Parse(next);
            if (n > 100 || PowerWriteACValueIndex(0, ref scheme, ref sub, ref setting, n) != 0)
                throw new IOException("PowerWriteACValueIndex");
            if (new Windows().Read("POWER|system|active") == parts[1] && PowerSetActiveScheme(0, ref scheme) != 0)
                throw new IOException("PowerSetActiveScheme");
        }
        if (PowerReadACValueIndex(0, ref scheme, ref sub, ref setting, out uint v) != 0 || v > 100)
            throw new IOException("PowerReadACValueIndex");
        return v.ToString();
    }
    static string ServiceState(string name, string? next = null)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(name, @"\A[a-zA-Z0-9]+\z"))
            throw new ArgumentException("service");
        var command = "$s=Get-Service -Name '" + name + "';";
        if (next != null)
        {
            command += next == "1" ? "Start-Service -InputObject $s;" : "if(@($s.DependentServices|Where-Object Status -ne 'Stopped').Count){throw 'Dependency'};Stop-Service -InputObject $s;";
            command += "$s.WaitForStatus('" + (next == "1" ? "Running" : "Stopped") + "',[TimeSpan]::FromSeconds(10));$s.Refresh();";
        }
        return PS(command + "$s.Status.ToString()") switch
        {
            "Running" => "1",
            "Stopped" => "0",
            _ => throw new IOException("Служба в переходном состоянии")
        };
    }
    static string Tcp(string name, string? next = null)
    {
        bool rss = name == "rss";
        string[] valid = rss ? ["enabled", "disabled"] : ["normal", "disabled", "restricted", "highlyrestricted", "experimental"];
        if (next != null)
        {
            if (!valid.Contains(next))
                throw new ArgumentException(name);
            Tool("netsh.exe", "interface", "tcp", "set", "global", name + "=" + next);
        }
        string current = PS(rss ? "(Get-NetOffloadGlobalSetting).ReceiveSideScaling.ToString()" : "(Get-NetTCPSetting -SettingName Internet).AutoTuningLevelLocal.ToString()").ToLowerInvariant();
        return valid.Contains(current) ? current : throw new IOException("TCP: значение недоступно");
    }
}
