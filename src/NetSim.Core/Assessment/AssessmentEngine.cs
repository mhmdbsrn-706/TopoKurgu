using System.Globalization;
using System.Text;
using NetSim.Core.Enums;
using NetSim.Core.Models;
using NetSim.Core.Simulation;
using NetSim.Core.Validation;

namespace NetSim.Core.Assessment;

public sealed record RuleResult(AssessmentRule Rule, bool Passed, string Detail);

/// <summary>Tanılama satırı. Hostname "-" ise belirli bir cihaza bağlı değildir (Jump to Device yok).</summary>
public sealed record Diagnostic(Severity Severity, string Hostname, string Category, string Message, string Hint);

public sealed record PingCell(string Source, string Target, bool Success, string Message);

public sealed class ReachabilityMatrix(bool ipv6, IReadOnlyList<string> hosts, IReadOnlyList<PingCell> cells)
{
    private readonly Dictionary<(string, string), PingCell> _index = cells.ToDictionary(c => (c.Source, c.Target));
    public bool Ipv6 { get; } = ipv6;
    public string Protocol => Ipv6 ? "IPv6" : "IPv4";
    public IReadOnlyList<string> Hosts { get; } = hosts;
    public IReadOnlyList<PingCell> Cells { get; } = cells;
    public PingCell? Cell(string source, string target) => _index.GetValueOrDefault((source, target));
}

public sealed record AssessmentReport(
    string ProjectName, DateTime ExecutedAt, IReadOnlyList<RuleResult> Results,
    IReadOnlyList<ReachabilityMatrix> Matrices, IReadOnlyList<Diagnostic> Diagnostics)
{
    public IReadOnlyList<string> MatrixHosts => Matrices[0].Hosts;
    public IReadOnlyList<PingCell> PingMatrix => Matrices[0].Cells;
    public int Score => Results.Where(r => r.Passed).Sum(r => r.Rule.Points);
    public int MaxScore => Results.Sum(r => r.Rule.Points);
    public int Percent => MaxScore == 0 ? 0 : (int)Math.Round(100.0 * Score / MaxScore);
    public PingCell? Cell(string source, string target) => Matrices[0].Cell(source, target);
}

/// <summary>
/// Alt Alan 7: "Run Full Test Suite". Kuralları puanlar, uç cihazlar arası ping matrisini çıkarır ve
/// kurallardan bağımsız tanılama yapar (kablo/port, eksik rota, VLAN uyuşmazlığı, gateway).
/// Projeyi değiştirmez; ARP/DNS tabloları için kendi motorunu kullanır.
/// </summary>
public static class AssessmentEngine
{
    public static AssessmentReport Run(Project project, CancellationToken cancellation = default)
    {
        cancellation.ThrowIfCancellationRequested();
        var engine = new SimulationEngine(project);
        var results = new List<RuleResult>();
        foreach (var rule in project.AssessmentRules)
        {
            cancellation.ThrowIfCancellationRequested();
            results.Add(Evaluate(project, engine, rule));
        }

        var hosts = project.Devices.Where(d => d.IsHost).OrderBy(d => d.Hostname, StringComparer.OrdinalIgnoreCase).ToArray();
        var matrices = new List<ReachabilityMatrix>();
        foreach (bool ipv6 in new[] { false, true })
        {
            var endpoints = hosts.Where(d => ipv6 ? FirstIpv6(d) != null : FirstIp(d) != null).ToArray();
            if (endpoints.Length == 0) continue;
            var cells = new List<PingCell>();
            foreach (var src in endpoints)
                foreach (var dst in endpoints)
                {
                    if (src == dst) continue;
                    cancellation.ThrowIfCancellationRequested();
                    if (ipv6)
                    {
                        var reply = engine.Ping6(src, FirstIpv6(dst)!);
                        cells.Add(new(src.Hostname, dst.Hostname, reply.Success, reply.Message));
                    }
                    else
                    {
                        var reply = engine.Ping(src, FirstIp(dst)!.Value);
                        cells.Add(new(src.Hostname, dst.Hostname, reply.Success, reply.Message));
                    }
                }
            matrices.Add(new(ipv6, endpoints.Select(d => d.Hostname).ToArray(), cells));
        }
        if (matrices.Count == 0) matrices.Add(new(project.Devices.Any(d => FirstIpv6(d) != null), [], []));
        cancellation.ThrowIfCancellationRequested();
        return new AssessmentReport(project.ProjectName, DateTime.Now, results, matrices, Diagnose(project));
    }

    // ================= Kurallar =================

    public static RuleResult Evaluate(Project project, SimulationEngine engine, AssessmentRule rule)
    {
        var device = project.FindDevice(rule.TargetHostname);
        if (device is null) return new(rule, false, $"'{rule.TargetHostname}' cihazı projede bulunamadı (silinmiş ya da adı değişmiş olabilir).");
        var port = rule.Port is null ? null : device.FindInterface(rule.Port);
        if (rule.Port is not null && port is null) return new(rule, false, $"{device.Hostname} üzerinde '{rule.Port}' portu yok.");

        RuleResult Ok(string detail) => new(rule, true, detail);
        RuleResult Fail(string detail) => new(rule, false, detail);

        if (port is null && rule.Operator is RuleOperator.LinkUp or RuleOperator.IpEquals or RuleOperator.InSubnet
            or RuleOperator.TrunkNative or RuleOperator.VlanAssigned or RuleOperator.DhcpRelay
            or RuleOperator.DhcpLease or RuleOperator.Ipv6Equals)
            return Fail("Kural için arayüz belirtilmemiş.");

        switch (rule.Operator)
        {
            case RuleOperator.LinkUp:
            {
                var link = project.FindLink(port!.InterfaceId);
                if (link is null) return Fail($"{port.Name} kablosuz.");
                var state = CableCompatibility.EvaluateLink(project, link);
                return CableCompatibility.IsForwarding(state) ? Ok($"{port.Name} Link Up.") : Fail($"{port.Name} durumu: {state}.");
            }
            case RuleOperator.IpEquals:
                return port!.IpAddress == rule.Value
                    ? Ok($"{port.Name} = {port.IpAddress}")
                    : Fail($"{port.Name} IP'si {port.IpAddress ?? "yok"}, beklenen {rule.Value}.");
            case RuleOperator.InSubnet:
            {
                if (!TryParseCidr(rule.Value, out var net, out var mask)) return Fail($"Kural hatalı: '{rule.Value}' CIDR değil.");
                return port!.TryGetIpv4(out var ip, out var m) && m == mask && (ip & mask) == net
                    ? Ok($"{port.Name} {port.IpAddress}/{IpMath.GetPrefixLength(m)} → {rule.Value}")
                    : Fail($"{port.Name} adresi ({port.IpAddress ?? "yok"}) {rule.Value} içinde değil.");
            }
            case RuleOperator.HasRoute:
            {
                if (!TryParseCidr(rule.Value, out var net, out var mask)) return Fail($"Kural hatalı: '{rule.Value}' CIDR değil.");
                if (engine.RouteSourceFor(device, net, mask) is not { } via)
                    return Fail($"{device.Hostname} üzerinde {rule.Value} ağına rota yok.");
                return rule.Expected == null || via.ToString().Equals(rule.Expected, StringComparison.OrdinalIgnoreCase)
                    ? Ok($"{rule.Value} → {via}")
                    : Fail($"{rule.Value} için seçilen rota {via}, beklenen {rule.Expected}.");
            }
            case RuleOperator.OspfArea:
                return port != null && port.TryGetIpv4(out var local, out _) && uint.TryParse(rule.Value, out var area)
                    && SimulationEngine.OspfArea(device, local) == area
                    ? Ok($"{port.Name} OSPF alanı {area}.")
                    : Fail($"{rule.Port} üzerinde beklenen OSPF alanı {rule.Value}.");
            case RuleOperator.DhcpRelay:
                return IpMath.TryParseIpv4(rule.Value, out _) && port!.HelperAddress == rule.Value
                    ? Ok($"{port.Name} DHCP isteklerini {rule.Value} adresine iletiyor.")
                    : Fail($"{port!.Name} üzerinde DHCP yardımcısı {rule.Value} olmalı.");
            case RuleOperator.DhcpLease:
            {
                var server = project.FindDevice(rule.Expected ?? "");
                if (server is not { Powered: true, Services.DhcpEnabled: true })
                    return Fail($"{rule.Expected} üzerinde çalışan DHCP sunucusu yok.");
                if (!port!.DhcpEnabled || !TryParseCidr(rule.Value, out var net, out var mask) ||
                    !port.TryGetIpv4(out var ip, out var actualMask) || actualMask != mask || (ip & mask) != net)
                    return Fail($"{port.Name} üzerinde {rule.Value} ağından alınmış DHCP adresi gerekli.");
                bool leased = server.Services.Leases.Any(l => l.MacAddress == port.MacAddress && l.IpAddress == port.IpAddress);
                return leased ? Ok($"{server.Hostname} kira tablosunda {port.IpAddress} bulundu.")
                    : Fail($"{server.Hostname} üzerinde bu MAC ve IP için kira yok.");
            }
            case RuleOperator.Ipv6Equals:
            {
                var addr = $"{port!.Ipv6Address}/{port.Ipv6Prefix}";
                return port.Ipv6Address != null && addr == rule.Value && (rule.Expected == null || port.Ipv6Gateway == rule.Expected)
                    ? Ok($"{port.Name} üzerinde {addr}")
                    : Fail($"Beklenen IPv6 adresi {rule.Value}, ağ geçidi {rule.Expected ?? "serbest"}.");
            }
            case RuleOperator.Ping6Reachable:
            {
                var ip = project.FindDevice(rule.Value ?? "") is { } host ? FirstIpv6(host) : Ipv6.Address(rule.Value);
                if (ip == null) return Fail($"{rule.Value} için IPv6 adresi yok.");
                var reply = engine.Ping6(device, ip);
                return reply.Success ? Ok(reply.Message) : Fail(reply.Message);
            }
            case RuleOperator.ServiceEnabled:
            {
                var s = device.Services;
                if (s is null && device.IsRouter && string.Equals(rule.Value, "DHCP", StringComparison.OrdinalIgnoreCase))
                    return Fail($"{device.Hostname} üzerinde DHCP havuzu yapılandırılmamış.");
                if (s is null) return Fail($"{device.Hostname} sunucu değil.");
                return (rule.Value ?? "").ToUpperInvariant() switch
                {
                    "HTTP" => s.HttpEnabled ? Ok("HTTP açık.") : Fail("HTTP servisi kapalı."),
                    "DHCP" when !s.DhcpEnabled => Fail("DHCP servisi kapalı."),
                    "DHCP" => s.DhcpPools.Any(p => p.IsEnabled && TopologyValidator.CheckDhcpPool(p) is null) ? Ok("DHCP açık, geçerli havuz var.") : Fail("DHCP açık ama geçerli havuz yok."),
                    "DNS" when !s.DnsEnabled => Fail("DNS servisi kapalı."),
                    "DNS" => s.DnsRecords.Count > 0 ? Ok($"DNS açık, {s.DnsRecords.Count} kayıt.") : Fail("DNS açık ama kayıt yok."),
                    var name when name is "TFTP" or "FTP" or "EMAIL" or "SYSLOG" or "AAA" or "NTP" or "PPP" =>
                        s.IsEnabled(name) ? Ok($"{name} açık.") : Fail($"{name} kapalı."),
                    _ => Fail($"Bilinmeyen servis '{rule.Value}'."),
                };
            }
            case RuleOperator.PingReachable:
            {
                if (ResolveTarget(project, engine, device, rule.Value, out var dst) is { } error) return Fail(error);
                var r = engine.Ping(device, dst);
                if (!r.Success) return Fail($"{device.Hostname} → {rule.Value}: {r.Message} {engine.LastDropReason}".TrimEnd());
                if (int.TryParse(rule.Expected, out var ttl) && r.ReplyTtl != ttl) return Fail($"Yanıt TTL={r.ReplyTtl}, beklenen {ttl} (yol farklı).");
                return Ok(r.Message);
            }
            case RuleOperator.DnsResolves:
            {
                var r = engine.Resolve(device, rule.Value ?? "");
                if (!r.Success) return Fail(r.Message);
                var got = IpMath.FormatIpv4(r.Address!.Value);
                return rule.Expected is null || got == rule.Expected ? Ok($"{rule.Value} → {got}") : Fail($"{rule.Value} → {got}, beklenen {rule.Expected}.");
            }
            case RuleOperator.TcpReachable or RuleOperator.AclBlocks:
            {
                if (!int.TryParse(rule.Expected, out var tcpPort)) return Fail($"Kural hatalı: port '{rule.Expected}'.");
                if (ResolveTarget(project, engine, device, rule.Value, out var dst) is { } error) return Fail(error);
                var r = engine.TcpConnect(device, dst, tcpPort);
                if (rule.Operator == RuleOperator.TcpReachable)
                    return r.Success ? Ok(r.Message) : Fail($"{device.Hostname} → {rule.Value}:{tcpPort}: {r.Message}");
                return r.Success ? Fail($"{device.Hostname} → {rule.Value}:{tcpPort} erişilebilir; engellenmeliydi.")
                    : engine.LastDropReason is { } reason ? Ok(reason)
                    : Fail($"Trafik ACL ile değil başka bir nedenle ulaşmıyor: {r.Message}");
            }
            case RuleOperator.TrunkNative:
            {
                if (port!.PortMode != SwitchPortMode.Trunk) return Fail($"{port.Name} trunk değil ({port.PortMode}).");
                if (port.NativeVlanId.ToString() != rule.Value) return Fail($"{port.Name} native VLAN {port.NativeVlanId}, beklenen {rule.Value}.");
                if (rule.Expected is not null && TopologyValidator.TryParseVlanList(rule.Expected, out var allowed)
                    && !port.TrunkAllowedVlans.Order().SequenceEqual(allowed.Order()))
                    return Fail($"{port.Name} izinli VLAN'lar '{(port.TrunkAllowedVlans.Count == 0 ? "all" : TopologyValidator.FormatVlanList(port.TrunkAllowedVlans))}', beklenen {rule.Expected}.");
                return Ok($"{port.Name} trunk, native {port.NativeVlanId}.");
            }
            case RuleOperator.VlanAssigned:
                return int.TryParse(rule.Value, out var vlan) && port!.PortMode == SwitchPortMode.Access && port.AccessVlanId == vlan
                    ? Ok($"{port.Name} access VLAN {vlan}")
                    : Fail($"{port!.Name}: {port.PortMode}, VLAN {port.AccessVlanId}; beklenen access VLAN {rule.Value}.");
            default:
                return Fail("Desteklenmeyen operatör.");
        }
    }

    // ================= Tanılama =================

    public static List<Diagnostic> Diagnose(Project project)
    {
        var list = TopologyValidator.Validate(project)
            .Select(i => new Diagnostic(i.Severity, i.Hostname, "Adresleme", i.Message, "Cihaz yapılandırmasında IP/maske/gateway'i düzeltin."))
            .ToList();
        DiagnoseLinks(project, list);
        DiagnoseRoutes(project, list);
        DiagnoseVlans(project, list);
        DiagnoseGateways(project, list);
        return list.OrderBy(d => d.Severity).ThenBy(d => d.Hostname, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static void DiagnoseLinks(Project project, List<Diagnostic> list)
    {
        foreach (var link in project.Links)
        {
            if (project.FindInterfaceOwner(link.SourceInterfaceId) is not { } a || project.FindInterfaceOwner(link.TargetInterfaceId) is not { } b) continue;
            string where = $"{a.Device.Hostname} {a.Interface.Name} ↔ {b.Device.Hostname} {b.Interface.Name}";
            var state = CableCompatibility.EvaluateLink(project, link);
            bool copper = link.CableType is CableType.CopperStraightThrough or CableType.CopperCrossOver;
            var expectedCable = CableCompatibility.ExpectedCopperCable(a.Device.Type, b.Device.Type);
            if (state == LinkState.MediaMismatch || (copper && link.CableType != expectedCable && a.Interface.Media == PortMedia.Copper && b.Interface.Media == PortMedia.Copper))
            {
                string expected = copper ? $" Beklenen: {(expectedCable == CableType.CopperCrossOver ? "çapraz" : "düz")} kablo." : "";
                list.Add(new(Severity.High, a.Device.Hostname, "Kablo", $"Yanlış kablo tipi ({link.CableType}): {where}.", $"Kabloyu silip doğru tiple yeniden bağlayın.{expected}"));
                continue;
            }
            switch (state)
            {
                case LinkState.NativeVlanMismatch:
                    list.Add(new(Severity.Medium, a.Device.Hostname, "VLAN", $"Native VLAN uyuşmazlığı: {where} (VLAN {a.Interface.NativeVlanId} ≠ {b.Interface.NativeVlanId}).", "İki uçta 'switchport trunk native vlan' aynı olmalı."));
                    break;
                case LinkState.Down:
                    foreach (var (d, i) in new[] { a, b })
                    {
                        if (!d.Powered) list.Add(new(Severity.High, d.Hostname, "Port", $"{d.Hostname} kapalı; {where} çalışmıyor.", "Cihazı açın."));
                        else if (!i.AdminUp) list.Add(new(Severity.High, d.Hostname, "Port", $"{i.Name} administratively down ({where}).", $"interface {i.Name} → no shutdown"));
                    }
                    if (link.CableType == CableType.SerialDCE && a.Interface.ClockRate <= 0 && a.Device.Powered && b.Device.Powered && a.Interface.AdminUp && b.Interface.AdminUp)
                        list.Add(new(Severity.High, a.Device.Hostname, "Port", $"{a.Interface.Name} DCE ucunda clock rate yok ({where}).", $"interface {a.Interface.Name} → clock rate 64000"));
                    break;
            }
        }
    }

    /// <summary>Kabul kriteri: her router, projedeki her uç cihaz alt ağına bir rota (connected/statik/varsayılan) bilmeli.</summary>
    private static void DiagnoseRoutes(Project project, List<Diagnostic> list)
    {
        var engine = new SimulationEngine(project);
        var hostSubnets = project.Devices.Where(d => d.IsHost)
            .SelectMany(d => d.Interfaces)
            .Select(i => i.TryGetIpv4(out var ip, out var mask) && IpMath.IsContiguousMask(mask) ? (Net: ip & mask, Mask: mask) : ((uint Net, uint Mask)?)null)
            .OfType<(uint Net, uint Mask)>()
            .Distinct()
            .ToList();
        foreach (var router in project.Devices.Where(d => d.IsRouter && d.Powered && FirstIp(d) is not null))
            foreach (var (net, mask) in hostSubnets)
            {
                if (engine.RouteSourceFor(router, net, mask) is not null) continue;
                string cidr = $"{IpMath.FormatIpv4(net)}/{IpMath.GetPrefixLength(mask)}";
                list.Add(new(Severity.High, router.Hostname, "Yönlendirme", $"{router.Hostname}: {cidr} ağına rota yok (eksik rota).",
                    $"ip route {IpMath.FormatIpv4(net)} {IpMath.FormatIpv4(mask)} <next-hop>  ya da varsayılan rota"));
            }
    }

    /// <summary>Aynı alt ağdaki uç cihazlar farklı access VLAN'larda ise azınlıkta kalanlar işaretlenir.</summary>
    private static void DiagnoseVlans(Project project, List<Diagnostic> list)
    {
        var placed = new List<(Device Host, uint Net, Device Switch, NetworkInterface Port)>();
        foreach (var host in project.Devices.Where(d => d.IsHost))
            foreach (var nic in host.Interfaces)
            {
                if (!nic.TryGetIpv4(out var ip, out var mask) || project.FindLink(nic.InterfaceId) is not { } link) continue;
                if (project.FindInterfaceOwner(link.PeerOf(nic.InterfaceId)) is not { } peer || !peer.Device.IsSwitch || peer.Interface.PortMode != SwitchPortMode.Access) continue;
                placed.Add((host, ip & mask, peer.Device, peer.Interface));
            }

        foreach (var group in placed.GroupBy(p => p.Net))
        {
            var majority = group.GroupBy(p => p.Port.AccessVlanId).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).First().Key;
            foreach (var (host, _, sw, port) in group.Where(p => p.Port.AccessVlanId != majority))
                list.Add(new(Severity.High, sw.Hostname, "VLAN",
                    $"VLAN uyuşmazlığı: {host.Hostname} ({sw.Hostname} {port.Name}) VLAN {port.AccessVlanId}'da, aynı alt ağdaki diğer cihazlar VLAN {majority}'da.",
                    $"interface {port.Name} → switchport access vlan {majority}"));
        }

        foreach (var (sw, port) in placed.Select(p => (p.Switch, p.Port)).Distinct())
            if (port.AccessVlanId != 1 && project.Vlans.All(v => v.VlanId != port.AccessVlanId))
                list.Add(new(Severity.Info, sw.Hostname, "VLAN", $"{port.Name}: VLAN {port.AccessVlanId} VLAN veritabanında tanımlı değil.", $"vlan {port.AccessVlanId} → name <ad>"));
    }

    private static void DiagnoseGateways(Project project, List<Diagnostic> list)
    {
        var subnets = project.Devices.Where(d => d.IsHost).SelectMany(d => d.Interfaces)
            .Where(i => i.TryGetIpv4(out _, out _)).Select(i => { i.TryGetIpv4(out var ip, out var m); return ip & m; }).Distinct().Count();
        if (subnets < 2) return;
        foreach (var host in project.Devices.Where(d => d.IsHost))
            foreach (var nic in host.Interfaces.Where(i => i.TryGetIpv4(out _, out _) && string.IsNullOrWhiteSpace(i.DefaultGateway)))
                list.Add(new(Severity.Medium, host.Hostname, "Adresleme", $"{host.Hostname} {nic.Name}: default gateway yok; başka alt ağlara ulaşamaz.", "IP Configuration → Default Gateway (router arayüz IP'si)."));
    }

    // ================= Yardımcılar =================

    private static string? FirstIpv6(Device d) =>
        d.Interfaces.Select(i => Ipv6.Address(i.Ipv6Address)).FirstOrDefault(ip => ip != null);

    /// <summary>Hedef: proje cihaz adı → ilk IP; yoksa IP ya da alan adı (DNS). Hata metni ya da null.</summary>
    private static string? ResolveTarget(Project project, SimulationEngine engine, Device client, string? value, out uint dst)
    {
        dst = 0;
        if (project.FindDevice(value ?? "") is { } target)
        {
            if (FirstIp(target) is not uint ip) return $"{target.Hostname} üzerinde IP yok.";
            dst = ip;
            return null;
        }
        var resolved = engine.Resolve(client, value ?? "");
        if (!resolved.Success) return $"'{value}' çözümlenemedi: {resolved.Message}";
        dst = resolved.Address!.Value;
        return null;
    }

    private static uint? FirstIp(Device d) =>
        d.Interfaces.Select(i => i.TryGetIpv4(out var ip, out _) ? ip : (uint?)null).FirstOrDefault(ip => ip is not null);

    public static bool TryParseCidr(string? text, out uint net, out uint mask)
    {
        net = mask = 0;
        var parts = (text ?? "").Split('/');
        if (parts.Length != 2 || !IpMath.TryParseIpv4(parts[0], out var ip) || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var len) || len > 32) return false;
        mask = len == 0 ? 0 : uint.MaxValue << (32 - len);
        net = ip & mask;
        return true;
    }

    // ================= Rapor =================

    public static string ToCsv(AssessmentReport report, Func<string, string>? translate = null)
    {
        string T(string value) => translate?.Invoke(value) ?? value;
        static string Q(string s) => s.Contains(';') || s.Contains('"') || s.Contains('\n') || s.Contains('\r') ? $"\"{s.Replace("\"", "\"\"")}\"" : s;
        var sb = new StringBuilder();
        sb.AppendLine($"{T("Proje")};{Q(report.ProjectName)}");
        sb.AppendLine($"{T("Tarih")};{report.ExecutedAt:yyyy-MM-dd HH:mm}");
        sb.AppendLine(report.MaxScore == 0 ? $"{T("Puan")};{T("Serbest çalışma")}" : $"{T("Puan")};{report.Score}/{report.MaxScore};{T($"%{report.Percent}")}");
        sb.AppendLine();
        sb.AppendLine(T("Kategori;Kural;Cihaz;Puan;Durum;Detay;Öneri"));
        foreach (var r in report.Results)
            sb.AppendLine(string.Join(';', Q(T(r.Rule.Category)), Q(T(r.Rule.Description)), Q(r.Rule.TargetHostname), r.Passed ? r.Rule.Points : 0, T(r.Passed ? "GEÇTİ" : "KALDI"), Q(T(r.Detail)), Q(r.Passed ? "" : T(r.Rule.RemediationHint))));
        sb.AppendLine();
        foreach (var matrix in report.Matrices)
        {
            sb.AppendLine(matrix.Protocol);
            sb.AppendLine(T("Ping Matrisi (satır=kaynak)") + ";" + string.Join(';', matrix.Hosts.Select(Q)));
            foreach (var src in matrix.Hosts)
                sb.AppendLine(Q(src) + ";" + string.Join(';', matrix.Hosts.Select(dst => src == dst ? "-" : matrix.Cell(src, dst)?.Success == true ? "OK" : "FAIL")));
            sb.AppendLine();
        }
        sb.AppendLine(T("Önem;Cihaz;Kategori;Bulgu;Öneri"));
        foreach (var d in report.Diagnostics)
            sb.AppendLine(string.Join(';', d.Severity, Q(d.Hostname), Q(T(d.Category)), Q(T(d.Message)), Q(T(d.Hint))));
        return sb.ToString();
    }
}
