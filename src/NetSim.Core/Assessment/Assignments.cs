using NetSim.Core.Enums;
using NetSim.Core.Models;
using NetSim.Core.Simulation;
using NetSim.Core.Validation;

namespace NetSim.Core.Assessment;

public sealed record SavedRule(string Description, int Points, bool Passed, string Detail);
public sealed record SavedReport(DateTime ExecutedAt, string Name, Guid? SourceVersion, List<SavedRule> Rules, List<string> Diagnostics)
{
    public string Summary() => $"{ExecutedAt:dd.MM.yyyy HH:mm:ss}    {Rules.Where(r => r.Passed).Sum(r => r.Points)} / {Rules.Sum(r => r.Points)}    {Name}";
}

public static class Assignments
{
    public static void Archive(Project project, AssessmentReport report)
    {
        project.Reports.Insert(0, new(report.ExecutedAt, report.ProjectName, project.LoadedVersion,
            report.Results.Select(r => new SavedRule(r.Rule.Description, r.Rule.Points, r.Passed, r.Detail)).ToList(),
            report.Diagnostics.Select(d => $"{d.Hostname} • {d.Message}").ToList()));
    }

    public static bool NeedsPort(RuleOperator op) => op is RuleOperator.LinkUp or RuleOperator.IpEquals or RuleOperator.InSubnet
        or RuleOperator.VlanAssigned or RuleOperator.TrunkNative or RuleOperator.DhcpRelay or RuleOperator.DhcpLease
        or RuleOperator.Ipv6Equals or RuleOperator.OspfArea;

    public static string? Validate(Project p, AssessmentRule rule)
    {
        if (rule.Points is < 1 or > 100 || string.IsNullOrWhiteSpace(rule.Description))
            return "Kural açıklaması ve 1–100 arasında bir puan girin.";
        var d = p.FindDevice(rule.TargetHostname);
        if (d == null) return "Projede bulunan bir cihaz seçin.";
        if ((NeedsPort(rule.Operator) || rule.Port != null) && d.FindInterface(rule.Port ?? "") == null)
            return $"{d.Hostname} üzerinde geçerli bir arayüz seçin.";
        string value = rule.Value?.Trim() ?? "";
        if (value == "" && rule.Operator != RuleOperator.LinkUp) return "Kuralın hedef değerini girin.";
        var expected = rule.Expected;
        bool valid = rule.Operator switch
        {
            RuleOperator.LinkUp => true,
            RuleOperator.IpEquals or RuleOperator.DhcpRelay => IpMath.TryParseIpv4(value, out _),
            RuleOperator.InSubnet => AssessmentEngine.TryParseCidr(value, out _, out _),
            RuleOperator.HasRoute => AssessmentEngine.TryParseCidr(value, out _, out _)
                && (expected == null || Enum.GetNames<RouteSource>().Contains(expected, StringComparer.OrdinalIgnoreCase)),
            RuleOperator.DhcpLease => AssessmentEngine.TryParseCidr(value, out _, out _) && p.FindDevice(expected ?? "") != null,
            RuleOperator.OspfArea => uint.TryParse(value, out _),
            RuleOperator.VlanAssigned or RuleOperator.TrunkNative => int.TryParse(value, out var id) && TopologyValidator.IsValidVlan(id)
                && (rule.Operator != RuleOperator.TrunkNative || expected == null || TopologyValidator.TryParseVlanList(expected, out _)),
            RuleOperator.TcpReachable or RuleOperator.AclBlocks => int.TryParse(expected, out int port) && port is > 0 and <= 65535,
            RuleOperator.PingReachable => expected == null || int.TryParse(expected, out int ttl) && ttl is > 0 and <= 255,
            RuleOperator.Ping6Reachable => p.FindDevice(value) != null || Ipv6.Address(value) != null,
            RuleOperator.Ipv6Equals => value.Split('/') is [var ip, var len] && Ipv6.Address(ip) != null &&
                int.TryParse(len, out var prefix) && prefix is > 0 and <= 128 && (expected == null || Ipv6.Address(expected) != null),
            RuleOperator.DnsResolves => expected == null || IpMath.TryParseIpv4(expected, out _),
            RuleOperator.ServiceEnabled => value.ToUpperInvariant() is "HTTP" or "DNS" or "DHCP" or "TFTP" or "FTP" or "EMAIL" or "SYSLOG" or "AAA" or "NTP" or "PPP",
            _ => false
        };
        return valid ? null : $"{rule.Operator} için değer veya beklenen sonuç geçersiz.";
    }

    public static string? Check(Project project, IEnumerable<AssessmentRule> rules)
    {
        int total = 0;
        foreach (var rule in rules)
        {
            if (Validate(project, rule) is { } error) return $"{rule.Description} • {error}";
            total += rule.Points;
        }
        return total == 100 ? null : $"Kurallar toplamı 100 puan olmalı. Şu anda {total} puan.";
    }
}
