using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text;
using Microsoft.VisualBasic.FileIO;
namespace Opti;

public record Run(string File, int Frames, double Fps, double Low1, double Low01, double P50, double P95, double P99, double Stutter, int Invalid);
public record Comparison(Run[] A, Run[] B, double DeltaPercent, double Noise, double Lower95, double Upper95, string Verdict, string Scene);
public static class Measure
{
    static double Q(double[] sorted, double q)
    {
        double i = (sorted.Length - 1) * q;
        int k = (int)i;
        return sorted[k] + (i - k) * (sorted[(int)Math.Ceiling(i)] - sorted[k]);
    }
    static double Median(IEnumerable<double> xs) => Q(xs.Order().ToArray(), .5);
    public static Run Parse(string file, string? process = null)
    {
        using var csv = new TextFieldParser(file, Encoding.UTF8, true);
        csv.SetDelimiters(File.ReadLines(file).FirstOrDefault()?.Contains(';') == true ? ";" : ",");
        var header = csv.ReadFields() ?? throw new InvalidDataException("Пустой CSV");
        int Find(string name) => Array.FindIndex(header, c => c.Trim().Equals(name, StringComparison.OrdinalIgnoreCase));
        int ix = new[] { "MsBetweenPresents", "FrameTime", "DisplayedTime", "MsBetweenDisplayChange" }.Select(Find).FirstOrDefault(i => i >= 0, -1);
        if (ix < 0)
            throw new InvalidDataException("Нет столбца MsBetweenPresents или FrameTime");
        int app = Find("Application"), pid = Find("ProcessID"), invalid = 0;
        Dictionary<string, List<double>> streams = [];
        while (!csv.EndOfData)
        {
            var cols = csv.ReadFields();
            if (cols == null || cols.Length <= Math.Max(ix, Math.Max(app, pid)))
            {
                invalid++;
                continue;
            }
            string exe = app < 0 ? "" : cols[app];
            if (!string.IsNullOrEmpty(process) && !exe.Equals(process, StringComparison.OrdinalIgnoreCase))
                continue;
            if (!double.TryParse(cols[ix].Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double f) || !double.IsFinite(f) || f <= 0 || f > 60000)
            {
                invalid++;
                continue;
            }
            string key = exe + "|" + (pid < 0 ? "" : cols[pid]);
            if (!streams.TryGetValue(key, out var list))
                streams[key] = list = [];
            list.Add(f);
        }
        if (streams.Count == 0)
            throw new InvalidDataException("Нет корректных кадров");
        if (streams.Count > 1)
            throw new InvalidDataException("Несколько процессов. Выберите один процесс для прогона.");
        var x = streams.Single().Value.Order().ToArray();
        var m = Q(x, .5);
        double Low(double part) => 1000 / x.TakeLast((int)Math.Ceiling(x.Length * part)).Average();
        return new(Path.GetFileName(file), x.Length, 1000 / x.Average(), Low(.01), Low(.001), m, Q(x, .95), Q(x, .99), x.Count(t => t > 2 * m) / (double)x.Length, invalid);
    }
    public static Comparison Compare(Run[] a, Run[] b, string scene = "")
    {
        if (a.Length == 0 || b.Length == 0)
            throw new ArgumentException("Для A и B нужны прогоны");
        double baseline = Median(a.Select(t => t.Fps)), delta = 100 * (Median(b.Select(t => t.Fps)) / baseline - 1);
        double noise = Math.Max(3, 150 * Median(a.Select(t => Math.Abs(t.Fps - baseline))) / baseline);
        var rand = new Random(252490);
        double Sample(Run[] runs) => Median(runs.Select(_ => runs[rand.Next(runs.Length)].Fps));
        var bootstrap = Enumerable.Range(0, 10000).Select(_ => 100 * (Sample(b) / Sample(a) - 1)).Order().ToArray();
        double l = Q(bootstrap, .025), h = Q(bootstrap, .975);
        string verdict = Math.Min(a.Length, b.Length) < 3 || a.Concat(b).Any(t => t.Frames < 300 || t.Invalid > t.Frames * .05) ? "Inconclusive" :
         delta > noise && l > 0 ? "Improved" : delta < -noise && h < 0 ? "Regressed" : l >= -noise && h <= noise ? "NoChange" : "Inconclusive";
        return new(a, b, delta, noise, l, h, verdict, scene);
    }
    public static Comparison Folders(string a, string b, string scene = "", string? process = null)
    {
        Run[] Runs(string folder) => Directory.GetFiles(folder, "*.csv").Order().Select(f => Parse(f, process)).ToArray();
        if (Path.GetFullPath(a) == Path.GetFullPath(b))
            throw new ArgumentException("Выберите две разные папки");
        return Compare(Runs(a), Runs(b), scene);
    }
    public static void Report(Comparison report, string dir)
    {
        Directory.CreateDirectory(dir);
        Files.Save(Path.Combine(dir, "report.json"), report);
        var sb = new StringBuilder("<!doctype html><meta charset=utf-8><title>OptiVerf • A/B</title><style>body{background:#0d101c;color:#eee;font:16px system-ui;margin:6%}h1,b{color:#8de1ff}td,th{padding:12px;border-bottom:1px solid #34354c;text-align:right}meter{accent-color:#ffaadb}</style><h1>OptiVerf • A/B</h1>");
        sb.Append($"<p>{WebUtility.HtmlEncode(report.Scene)}</p><h2>{report.Verdict} · {report.DeltaPercent:+0.00;-0.00;0}%</h2><p>95% CI [{report.Lower95:F2}, {report.Upper95:F2}] % · noise {report.Noise:F2}%</p><table><tr><th>Run<th>Frames<th>FPS<th>1% low<th>0.1% low<th>p50 ms<th>p95 ms<th>p99 ms<th>Stutter");
        double max = report.A.Concat(report.B).Max(r => r.Fps);
        foreach (var (label, runs) in new[] { ("A", report.A), ("B", report.B) })
        {
            foreach (var r in runs)
                sb.Append($"<tr><td>{label} · {WebUtility.HtmlEncode(r.File)}<td>{r.Frames}<td><meter value='{(int)(100 * r.Fps / max)}' max='100'></meter> {r.Fps:F2}<td>{r.Low1:F2}<td>{r.Low01:F2}<td>{r.P50:F2}<td>{r.P95:F2}<td>{r.P99:F2}<td>{r.Stutter:P2}");
            sb.Append($"<tr><th>{label} · median<th>—<th>{Median(runs.Select(r => r.Fps)):F2}<th>{Median(runs.Select(r => r.Low1)):F2}<th>{Median(runs.Select(r => r.Low01)):F2}<th>{Median(runs.Select(r => r.P50)):F2}<th>{Median(runs.Select(r => r.P95)):F2}<th>{Median(runs.Select(r => r.P99)):F2}<th>{Median(runs.Select(r => r.Stutter)):P2}");
        }
        File.WriteAllText(Path.Combine(dir, "report.html"), sb + "</table><p>FPS = 1000 / mean(ms). Lows use the slowest 1% / 0.1% of frames. Stutter &gt; 2 × p50. Bootstrap n = 10 000.</p>");
    }
    public static Run Capture(string path, string process, int seconds, string dir)
    {
        if (!OperatingSystem.IsWindows() || !File.Exists(path) || !Path.GetFileName(path).StartsWith("PresentMon", StringComparison.OrdinalIgnoreCase) || !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || seconds is < 10 or > 1800 || !System.Text.RegularExpressions.Regex.IsMatch(process, @"^[a-zA-Z0-9._ -]+\.exe$"))
            throw new ArgumentException("PresentMon.exe / process.exe / 10–1800 s");
        Directory.CreateDirectory(dir);
        string csv = Path.GetFullPath(Path.Combine(dir, Guid.NewGuid() + ".csv"));
        var si = new ProcessStartInfo(Path.GetFullPath(path)) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var arg in new[] { "--process_name", process, "--output_file", csv, "--timed", seconds.ToString(), "--terminate_after_timed", "--no_console_stats" })
            si.ArgumentList.Add(arg);
        using var p = Process.Start(si)!;
        if (!p.WaitForExit((seconds + 30) * 1000))
        {
            p.Kill(true);
            throw new TimeoutException();
        }
        if (p.ExitCode != 0)
            throw new IOException("PresentMon " + p.ExitCode);
        return Parse(csv, process);
    }
}
