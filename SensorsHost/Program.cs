using LibreHardwareMonitor.Hardware;
using Opti;
if (!OperatingSystem.IsWindows() || !args.Contains("--read")) return 2;
Computer pc = new() { IsCpuEnabled = true, IsGpuEnabled = true, IsMemoryEnabled = true };
try
{
    pc.Open();
    List<object> samples = [];
    void Visit(IHardware h)
    {
        h.Update();
        foreach (var s in h.Sensors)
            if (s.Value is float v && float.IsFinite(v))
                samples.Add(new
                {
                    Device = h.Name,
                    Sensor = s.Name,
                    Unit = s.SensorType.ToString(),
                    Value = v
                });
        foreach (var sub in h.SubHardware)
            Visit(sub);
    }
    foreach (var h in pc.Hardware)
        Visit(h);
    Console.OutputEncoding = System.Text.Encoding.UTF8;
    Console.WriteLine(Files.Encode(samples));
    return 0;
}
catch (Exception e) { Console.Error.WriteLine(e.Message); return 1; }
finally { pc.Close(); }
