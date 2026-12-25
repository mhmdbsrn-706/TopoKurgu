using System.Text.Json;
using System.Text.Json.Serialization;
using NetSim.Core;
using NetSim.Core.Models;
using NetSim.Core.Enums;
using NetSim.Core.Simulation;

namespace NetSim.Data.Serialization;

/// <summary>Taşınabilir .nsim (JSON) içe/dışa aktarma + şema ön kontrolü.</summary>
public static class NsimJsonSerializer
{
    public const string CurrentSchemaVersion = "1.0";

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        RespectNullableAnnotations = true,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string Serialize(Project project)
    {
        Validate(project);
        try { return JsonSerializer.Serialize(project, Options); }
        catch (JsonException ex) { throw new InvalidDataException($"Proje kaydedilemedi. {ex.Message}", ex); }
    }

    /// <exception cref="InvalidDataException">Bozuk dosya, uyumsuz sürüm veya kırık referans.</exception>
    public static Project Deserialize(string json)
    {
        Project? project;
        try { project = JsonSerializer.Deserialize<Project>(json, Options); }
        catch (JsonException ex) { throw new InvalidDataException($"Geçersiz .nsim içeriği. Alan {ex.Path ?? "$"}, satır {(ex.LineNumber ?? 0) + 1}.", ex); }
        if (project is null) throw new InvalidDataException("Boş .nsim dosyası.");

        Validate(project);
        foreach (var server in project.Devices.Where(d => d.Type == DeviceType.Server))
            server.Services ??= new();
        // 1.1 ve öncesinde LAB-05 veritabanının 1433 portu örtük olarak açıktı.
        if (!json.Contains("\"TcpListeners\"", StringComparison.Ordinal)
            && project.ProjectName.StartsWith("LAB-05 ", StringComparison.Ordinal)
            && project.FindDevice("SRV-DB")?.Services is { } database)
            database.TcpListeners.Add(1433);
        RackState.Layout(project);
        return project;
    }

    private static void Validate(Project project)
    {
        static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidDataException(message);
        }
        static void Check<T>(IEnumerable<T> items) =>
            Require(items != null && !items.Any(item => item is null), "Proje listesinde boş kayıt var.");

        if (Major(project.SchemaVersion) != Major(CurrentSchemaVersion))
            throw new InvalidDataException($"Uyumsuz şema sürümü {project.SchemaVersion} (desteklenen {CurrentSchemaVersion}).");

        Check(project.Devices);
        Check(project.Links);
        Check(project.AssessmentRules);
        Check(project.Reports);
        foreach (var report in project.Reports)
        {
            Check(report.Rules);
            Check(report.Diagnostics);
            Require(report.Rules.All(r => r.Points >= 0) && report.Rules.Sum(r => (long)r.Points) <= int.MaxValue,
                "Rapor puanları geçersiz.");
        }
        Check(project.Vlans);
        Check(project.Notes);
        Check(project.RackStates.Values);
        Require(project.ProjectId != Guid.Empty && !string.IsNullOrWhiteSpace(project.ProjectName), "Proje adı veya kimliği geçersiz.");
        Require(project.Devices.Count <= Limits.MaxDevices, $"En fazla {Limits.MaxDevices} cihaz desteklenir.");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var deviceIds = new HashSet<Guid>();
        var ports = new HashSet<Guid>();
        var virtualPorts = new HashSet<Guid>();
        foreach (var d in project.Devices)
        {
            Require(Enum.IsDefined(d.Type) && d.DeviceId != Guid.Empty && deviceIds.Add(d.DeviceId)
                && !string.IsNullOrWhiteSpace(d.Hostname) && names.Add(d.Hostname.Trim())
                && float.IsFinite(d.PosX) && float.IsFinite(d.PosY), "Cihaz türü, adı, kimliği veya konumu geçersiz ya da yineleniyor.");
            Check(d.Interfaces);
            Check(d.Ipv6Routes);
            Check(d.StaticRoutes);
            Check(d.PrintQueue);
            Check(d.AccessLists);
            Check(d.PortForwards);
            Require(d.PortForwards.All(f => f.PublicPort is > 0 and <= 65535 && f.LocalPort is > 0 and <= 65535 &&
                NetSim.Core.Validation.IpMath.TryParseIpv4(f.InsideIp, out _) && d.FindInterface(f.Outside) != null)
                && d.PortForwards.DistinctBy(f => (f.Outside, f.PublicPort)).Count() == d.PortForwards.Count,
                "Geçersiz veya yinelenen NAT port eşlemesi.");
            foreach (var acl in d.AccessLists) Check(acl.Entries);
            foreach (var process in new[] { d.Rip, d.Ospf }.OfType<RoutingProcess>())
            {
                Check(process.Networks);
                Check(process.PassiveInterfaces);
                Require(process.ProcessId is > 0 and <= 65535 && process.ReferenceBandwidth is > 0 and <= 4294967
                    && (process.RouterId == null || NetSim.Core.Validation.IpMath.TryParseIpv4(process.RouterId, out var id) && id != 0),
                    "Geçersiz yönlendirme süreci.");
            }
            if (d.Services is { } s)
            {
                Require(s.TcpListeners.All(ServerServices.IsCustomPort), "Geçersiz özel TCP portu.");
                Check(s.Accounts);
                Check(s.EnabledServices);
                Check(s.Mail);
                Check(s.Files.Values);
                Check(s.Logs);
                Check(s.DhcpPools);
                Check(s.DhcpExcluded);
                Check(s.Leases);
                Check(s.DnsRecords);
            }
            Require(d.Interfaces.Count > 0 && (!d.IsHost || d.Interfaces.Any(i => i.Media == PortMedia.Copper)),
                $"{d.Hostname} cihazının gerekli ağ arayüzü eksik.");
            var portNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var i in d.Interfaces)
            {
                if (i.Media == PortMedia.Svi)
                {
                    Require(d.Type == DeviceType.SwitchL3 && i.AccessVlanId is >= 1 and <= 4094 and not (>= 1002 and <= 1005)
                        && i.Name == $"Vlan{i.AccessVlanId}" && i.PortMode == SwitchPortMode.Routed && i.ParentInterfaceName == null,
                        $"{d.Hostname} üzerinde geçersiz VLAN arayüzü.");
                    virtualPorts.Add(i.InterfaceId);
                }
                Require(i.InterfaceId != Guid.Empty && ports.Add(i.InterfaceId) && !string.IsNullOrWhiteSpace(i.Name)
                    && portNames.Add(i.Name) && Enum.IsDefined(i.Media) && Enum.IsDefined(i.Duplex) && Enum.IsDefined(i.PortMode)
                    && Enum.IsDefined(i.NatSide) && (i.OspfCost == null || i.OspfCost is >= 1 and <= 65535),
                    $"{d.Hostname} üzerinde geçersiz veya yinelenen arayüz.");
                Require(i.Ipv6Prefix is >= 1 and <= 128 && (i.Ipv6Address == null || Ipv6.Address(i.Ipv6Address) != null)
                    && (i.Ipv6Gateway == null || Ipv6.Address(i.Ipv6Gateway) != null), $"{d.Hostname} üzerinde geçersiz IPv6 adresi veya öneki.");
            }
            foreach (var r in d.Ipv6Routes)
                Require(System.Net.IPNetwork.TryParse(r.Prefix, out var network) &&
                    network.BaseAddress.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 &&
                    Ipv6.Address(r.NextHop) != null, $"{d.Hostname} üzerinde geçersiz IPv6 rotası.");
        }
        ports.ExceptWith(virtualPorts);
        var links = new HashSet<Guid>();
        foreach (var l in project.Links)
            Require(l.LinkId != Guid.Empty && links.Add(l.LinkId) && Enum.IsDefined(l.CableType)
                && double.IsFinite(l.LatencyMs) && l.LatencyMs >= 0 && ports.Remove(l.SourceInterfaceId)
                && ports.Remove(l.TargetInterfaceId), "Kablo geçersiz veya bağlı olduğu arayüz eksik ya da dolu.");

        Require(project.AssessmentRules.All(r => Enum.IsDefined(r.Operator) && Enum.IsDefined(r.Severity) && r.Points >= 0)
            && project.AssessmentRules.Sum(r => (long)r.Points) <= int.MaxValue, "Geçersiz değerlendirme kuralı.");
    }

    public static Project StudentCopy(Project original, string title, List<AssessmentRule> rules)
    {
        if (string.IsNullOrWhiteSpace(title)) throw new InvalidDataException("Ödev başlığı gerekli.");
        if (NetSim.Core.Assessment.Assignments.Check(original, rules) is { } error) throw new InvalidDataException(error);
        var copy = Deserialize(Serialize(original));
        copy.ProjectId = Guid.NewGuid();
        copy.ProjectName = title.Trim();
        copy.Reports.Clear();
        copy.AssessmentRules = JsonSerializer.Deserialize<List<AssessmentRule>>(JsonSerializer.Serialize(rules, Options), Options)!;
        foreach (var rule in copy.AssessmentRules) rule.RemediationHint = "";
        foreach (var device in copy.Devices)
        {
            device.RemoteAccount = device.StartupAccount = null;
            if (device.StartupConfigText != null)
                device.StartupConfigText = string.Join(Environment.NewLine, device.StartupConfigText.Split('\n')
                    .Where(l => !l.StartsWith("! TopoKurgu terminal ", StringComparison.Ordinal) && !l.StartsWith("! NetSim terminal ", StringComparison.Ordinal)).Select(l => l.TrimEnd('\r')));
        }
        return copy;
    }

    public static void Save(Project project, string path) => SaveDocument(project, path);

    /// <summary>Başarılı yazımda diske aktarılan belgeyi geri döndürür.</summary>
    public static string SaveDocument(Project project, string path)
    {
        var json = Serialize(project);
        WriteAtomically(json, path);
        return json;
    }

    internal static void WriteAtomically(string json, string path, string? backup = null)
    {
        var target = Path.GetFullPath(path);
        var tmp = Path.Combine(Path.GetDirectoryName(target)!, Path.GetRandomFileName());
        bool created = false;
        try
        {
            using (var stream = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                stream.Write(System.Text.Encoding.UTF8.GetBytes(json));
                stream.Flush(flushToDisk: true);
            }
            if (backup != null && File.Exists(target)) File.Replace(tmp, target, backup);
            else File.Move(tmp, target, overwrite: true);
            created = false;
        }
        finally
        {
            if (created) File.Delete(tmp);
        }
    }

    public static Project Load(string path) => Deserialize(File.ReadAllText(path));

    public static (Project Project, string Path)? LoadStartupFile(string[] args)
    {
        if (args.Length != 1 || !args[0].EndsWith(".nsim", StringComparison.OrdinalIgnoreCase)) return null;
        var path = Path.GetFullPath(args[0]);
        return (Load(path), path);
    }

    private static string Major(string? version) => (version ?? "").Split('.')[0];
}
