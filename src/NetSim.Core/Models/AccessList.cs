using NetSim.Core.Validation;

namespace NetSim.Core.Models;

/// <summary>
/// IOS genişletilmiş ACL satırı. Adresler IOS biçiminde tutulur: "any", "host 10.0.0.1" ya da "10.0.0.0 0.0.0.255" (wildcard).
/// </summary>
public sealed class AclEntry
{
    public bool Permit { get; set; }
    /// <summary>ip | tcp | udp | icmp ("ip" hepsini kapsar).</summary>
    public string Protocol { get; set; } = "ip";
    public string Source { get; set; } = "any";
    public string Destination { get; set; } = "any";
    /// <summary>Yalnız tcp/udp: "eq N". Null = tüm portlar.</summary>
    public int? DstPort { get; set; }

    public override string ToString() =>
        $"{(Permit ? "permit" : "deny")} {Protocol} {Source} {Destination}{(DstPort is int p ? $" eq {p}" : "")}";

    public bool Matches(string protocol, uint src, uint dst, int? dstPort) =>
        (Protocol == "ip" || Protocol == protocol)
        && AccessList.AddressMatches(Source, src)
        && AccessList.AddressMatches(Destination, dst)
        && (DstPort is null || DstPort == dstPort);
}

public sealed class AccessList
{
    public string Name { get; set; } = "";
    public List<AclEntry> Entries { get; set; } = new();

    /// <summary>İlk eşleşen satır karar verir; hiçbiri eşleşmezse implicit deny.</summary>
    public bool Permits(string protocol, uint src, uint dst, int? dstPort) =>
        Entries.FirstOrDefault(e => e.Matches(protocol, src, dst, dstPort))?.Permit ?? false;

    public static bool AddressMatches(string spec, uint ip)
    {
        var p = spec.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (p is ["any"]) return true;
        if (p is ["host", var h]) return IpMath.TryParseIpv4(h, out var host) && host == ip;
        return p.Length == 2 && IpMath.TryParseIpv4(p[0], out var net) && IpMath.TryParseIpv4(p[1], out var wild)
            && (ip | wild) == (net | wild);
    }

    /// <summary>"any" | "host X" | "X W" tokenlarını okur; i okunan kadar ilerler.</summary>
    public static bool TryReadAddress(string[] t, ref int i, out string spec)
    {
        spec = "";
        if (i >= t.Length) return false;
        if (t[i].Equals("any", StringComparison.OrdinalIgnoreCase)) { spec = "any"; i++; return true; }
        if (t[i].Equals("host", StringComparison.OrdinalIgnoreCase))
        {
            if (i + 1 >= t.Length || !IpMath.TryParseIpv4(t[i + 1], out _)) return false;
            spec = $"host {t[i + 1]}";
            i += 2;
            return true;
        }
        if (i + 1 < t.Length && IpMath.TryParseIpv4(t[i], out var net) && IpMath.TryParseIpv4(t[i + 1], out var wild))
        {
            spec = $"{IpMath.FormatIpv4(net & ~wild)} {t[i + 1]}"; // IOS gibi: host bitleri sıfırlanır
            i += 2;
            return true;
        }
        return false;
    }
}
