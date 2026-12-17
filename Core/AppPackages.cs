using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Xml.Linq;
namespace Opti;

public sealed partial class Windows
{
    // A signed, matching offline installer is mandatory before current-user removal.
    public static readonly string[] OptionalApps = [
     "Microsoft.3DBuilder","Microsoft.BingFinance","Microsoft.BingFoodAndDrink",
  "Microsoft.BingNews","Microsoft.BingSports","Microsoft.BingTranslator","Microsoft.BingTravel",
  "Microsoft.BingWeather","Microsoft.Microsoft3DViewer","Microsoft.Getstarted","Microsoft.Print3D",
  "Microsoft.NetworkSpeedTest","Microsoft.WindowsFeedbackHub","Microsoft.MicrosoftOfficeHub"
    ];
    static string PsLiteral(string s) => "'" + s.Replace("'", "''") + "'";
    static string AppState(string name)
    {
        if (!OptionalApps.Contains(name))
            throw new ArgumentException("Appx");
        string current = PS("$a=@(Get-AppxPackage -Name " + PsLiteral(name) + "); if($a.Count -eq 0){'-'} elseif($a.Count -eq 1 -and !$a[0].NonRemovable -and !$a[0].IsFramework -and !$a[0].IsDevelopmentMode -and $a[0].PublisherId -eq '8wekyb3d8bbwe'){$a[0].PackageFullName}else{throw 'Appx protected'}");
        if (current != "-" && !Regex.IsMatch(current, @"\A" + Regex.Escape(name) + @"_[0-9.]+_(x64|x86|arm64|neutral)__8wekyb3d8bbwe\z"))
            throw new InvalidDataException("Appx identity");
        return current;
    }
    static string Offline(string fullName) => Path.Combine(Files.Root(false), "appx", fullName + ".appx");
    static string ValidateOffline(string file, string package)
    {
        if (!File.Exists(file))
            throw new IOException("Требуется исходный подписанный .appx: " + file);
        using var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (PS("(Get-AuthenticodeSignature -LiteralPath " + PsLiteral(file) + ").Status.ToString()") != "Valid")
            throw new InvalidDataException("Appx signature");
        using var zip = new ZipArchive(input, ZipArchiveMode.Read, true);
        var manifest = zip.GetEntry("AppxManifest.xml") ?? throw new InvalidDataException("AppxManifest.xml");
        if (manifest.Length > 4 * 1024 * 1024)
            throw new InvalidDataException("AppxManifest size");
        using var stream = manifest.Open();
        var doc = XDocument.Load(stream);
        var identity = doc.Root!.Elements().Single(x => x.Name.LocalName == "Identity");
        var parts = package.Split('_');
        if ((string?)identity.Attribute("Name") != parts[0] || (string?)identity.Attribute("Version") != parts[1] || ((string?)identity.Attribute("ProcessorArchitecture") ?? "neutral") != parts[2] || (string?)identity.Attribute("Publisher") != "CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US")
            throw new InvalidDataException("Несовпадение пакета и установленного приложения");
        return doc.ToString();
    }
    public static string CacheInstaller(string name, string source)
    {
        string pkg = AppState(name);
        if (pkg == "-" || !source.EndsWith(".appx", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Нужен установленный пакет и .appx");
        var dest = Offline(pkg);
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        string temp = dest + Guid.NewGuid() + ".appx";
        File.Copy(source, temp);
        try
        {
            var manifest = ValidateOffline(temp, pkg);
            File.Move(temp, dest, true);
            using var fs = File.OpenRead(dest);
            Files.Save(dest + ".json", new
            {
                pkg,
                manifest,
                hash = Convert.ToHexString(SHA256.HashData(fs))
            });
            return dest;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    static void ChangeApp(string name, string before, string value)
    {
        var pkg = before == "-" ? value : before;
        if (!Regex.IsMatch(pkg, @"\A" + Regex.Escape(name) + @"_[0-9.]+_(x64|x86|arm64|neutral)__8wekyb3d8bbwe\z") || !OptionalApps.Contains(name))
            throw new InvalidDataException("Appx");
        var file = Offline(pkg);
        using var handle = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        var meta = Files.Read<System.Text.Json.JsonElement>(file + ".json");
        if (meta.GetProperty("hash").GetString() != Convert.ToHexString(SHA256.HashData(handle)))
            throw new InvalidDataException("Appx SHA256");
        ValidateOffline(file, pkg);
        if (value == "-")
            PS("Remove-AppxPackage -Package " + PsLiteral(pkg) + " -Confirm:$false");
        else if (before == "-")
            PS("Add-AppxPackage -Path " + PsLiteral(file));
        else
            throw new InvalidOperationException("Appx");
    }
    public static void CheckBackup(string pkg)
    {
        if (pkg != "-")
            ValidateOffline(Offline(pkg), pkg);
    }
}
