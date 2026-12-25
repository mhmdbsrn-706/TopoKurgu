using NetSim.Core.Enums;

namespace NetSim.Core.Models;

/// <summary>
/// Otomatik değerlendirme kuralı (Bölüm 7, AssessmentRules). Parametreler operatöre göre:
/// LinkUp(Port) · IpEquals(Port, Value=ip) · InSubnet(Port, Value=cidr) · HasRoute(Value=cidr) ·
/// ServiceEnabled(Value=DHCP|DNS|HTTP) · PingReachable(Value=hedef cihaz/IP/alan adı, Expected=TTL?) ·
/// DnsResolves(Value=ad, Expected=ip) · VlanAssigned(Port, Value=vlan) ·
/// TcpReachable / AclBlocks(Value=hedef, Expected=port) · TrunkNative(Port, Value=native vlan, Expected=izinli liste?).
/// HasRoute için Expected isteğe bağlı rota kaynağıdır. DhcpRelay(Port, Value=helper),
/// DhcpLease(Port, Value=CIDR, Expected=sunucu), Ipv6Equals(Port, Value=CIDR, Expected=gateway?),
/// Ping6Reachable(Value=hedef cihaz veya IPv6 adresi).
/// </summary>
public sealed class AssessmentRule
{
    public Guid RuleId { get; set; } = Guid.NewGuid();
    public string Category { get; set; } = "Genel";
    public RuleOperator Operator { get; set; }
    public string TargetHostname { get; set; } = "";
    public string? Port { get; set; }
    public string? Value { get; set; }
    public string? Expected { get; set; }
    public int Points { get; set; } = 10;
    public Severity Severity { get; set; } = Severity.High;
    public string Description { get; set; } = "";
    public string RemediationHint { get; set; } = "";
}
