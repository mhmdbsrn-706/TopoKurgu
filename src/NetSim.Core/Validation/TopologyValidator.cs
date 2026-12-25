using NetSim.Core.Enums;
using NetSim.Core.Models;

namespace NetSim.Core.Validation;

public sealed record ValidationIssue(Severity Severity, string Hostname, string Message);

/// <summary>Bölüm 4.3 katı kısıtlar: hostname, IPv4/maske, çakışma, gateway, VLAN aralığı.</summary>
public static class TopologyValidator
{
    public static List<ValidationIssue> Validate(Project project)
    {
        var issues = new List<ValidationIssue>();
        if (project.Devices.Count > Limits.MaxDevices)
            issues.Add(new(Severity.High, "-", $"Cihaz sayısı {Limits.MaxDevices} sınırını aşıyor."));

        foreach (var g in project.Devices.GroupBy(d => d.Hostname, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
            issues.Add(new(Severity.High, g.Key, "Hostname projede benzersiz olmalı."));

        var ipOwners = new Dictionary<uint, string>();
        foreach (var d in project.Devices)
        {
            var nets = new List<(uint Ip, uint Mask, string Name)>();
            foreach (var i in d.Interfaces)
            {
                if (i.PortMode != SwitchPortMode.Routed && (!IsValidVlan(i.AccessVlanId) || !IsValidVlan(i.NativeVlanId)))
                    issues.Add(new(Severity.Medium, d.Hostname, $"{i.Name}: VLAN 1–4094 aralığında olmalı."));

                if (string.IsNullOrWhiteSpace(i.IpAddress)) continue;
                if (!IpMath.TryParseIpv4(i.IpAddress, out var ip))
                {
                    issues.Add(new(Severity.High, d.Hostname, $"{i.Name}: '{i.IpAddress}' geçerli bir IPv4 değil."));
                    continue;
                }
                if (!IpMath.TryParseIpv4(i.SubnetMask, out var mask) || !IpMath.IsContiguousMask(mask))
                {
                    issues.Add(new(Severity.High, d.Hostname, $"{i.Name}: alt ağ maskesi geçersiz."));
                    continue;
                }
                if (!IpMath.IsUsableHostIp(ip, mask))
                    issues.Add(new(Severity.High, d.Hostname, $"{i.Name}: {i.IpAddress} host adresi olamaz (network/broadcast/rezerve)."));

                if (ipOwners.TryGetValue(ip, out var other))
                    issues.Add(new(Severity.Critical, d.Hostname, $"IP çakışması: {i.Name} {i.IpAddress}, {other} ile aynı."));
                else
                    ipOwners[ip] = $"{d.Hostname} {i.Name}";

                foreach (var n in nets.Where(n => IpMath.SubnetsOverlap(ip, mask, n.Ip, n.Mask)))
                    issues.Add(new(Severity.High, d.Hostname, $"{i.Name} alt ağı {n.Name} ile çakışıyor."));
                nets.Add((ip, mask, i.Name));

                if (!string.IsNullOrWhiteSpace(i.DefaultGateway)
                    && (!IpMath.TryParseIpv4(i.DefaultGateway, out var gw) || !IpMath.SameSubnet(ip, gw, mask)))
                    issues.Add(new(Severity.Medium, d.Hostname, $"{i.Name}: Off-Subnet Gateway ({i.DefaultGateway})."));
            }
        }
        return issues;
    }

    public static bool IsValidVlan(int id) => id is >= 1 and <= 4094;

    // ---- Form alanları için tekil kurallar (GUI ErrorProvider bunları kullanır) ----

    public static string? CheckHostname(Project project, Device device, string name)
    {
        name = name.Trim();
        if (name.Length == 0) return "Hostname boş olamaz.";
        if (name.Length > 64 || name.Any(char.IsWhiteSpace)) return "Hostname en fazla 64 karakter olmalı ve boşluk içermemeli.";
        return project.Devices.Any(d => d != device && string.Equals(d.Hostname, name, StringComparison.OrdinalIgnoreCase))
            ? "Bu hostname projede zaten var." : null;
    }

    /// <summary>IP+maske birlikte; ikisi de boşsa adres kaldırılıyor demektir.</summary>
    public static string? CheckInterfaceIp(Device device, NetworkInterface iface, string? ip, string? mask)
    {
        bool noIp = string.IsNullOrWhiteSpace(ip), noMask = string.IsNullOrWhiteSpace(mask);
        if (noIp && noMask) return null;
        if (!IpMath.TryParseIpv4(ip, out var a)) return $"'{ip}' geçerli bir IPv4 değil.";
        if (!IpMath.TryParseIpv4(mask, out var m) || !IpMath.IsContiguousMask(m)) return "Alt ağ maskesi kesintisiz 1'lerden oluşmalı.";
        if (!IpMath.IsUsableHostIp(a, m)) return "Network ID, broadcast veya rezerve adres atanamaz.";
        foreach (var other in device.Interfaces.Where(i => i != iface))
            if (other.TryGetIpv4(out var oa, out var om) && IpMath.SubnetsOverlap(a, m, oa, om))
                return $"{other.Name} alt ağı ({other.IpAddress}/{IpMath.GetPrefixLength(om)}) ile çakışıyor.";
        return null;
    }

    public static string? CheckGateway(string? ip, string? mask, string? gateway)
    {
        if (string.IsNullOrWhiteSpace(gateway)) return null;
        if (!IpMath.TryParseIpv4(gateway, out var g)) return $"'{gateway}' geçerli bir IPv4 değil.";
        return IpMath.TryParseIpv4(ip, out var a) && IpMath.TryParseIpv4(mask, out var m) && !IpMath.SameSubnet(a, g, m)
            ? "Off-Subnet Gateway: gateway kendi alt ağınızda değil." : null;
    }

    /// <summary>Start IP + Max Users alt ağ sınırını aşamaz (gateway/sunucu IP'leri atama sırasında atlanır).</summary>
    public static string? CheckDhcpPool(DhcpPool pool)
    {
        if (string.IsNullOrWhiteSpace(pool.PoolName)) return "Havuz adı gerekli.";
        if (!IpMath.TryParseIpv4(pool.StartIp, out var start)) return "Start IP geçerli bir IPv4 olmalı.";
        if (!IpMath.TryParseIpv4(pool.SubnetMask, out var mask) || !IpMath.IsContiguousMask(mask)) return "Alt ağ maskesi geçersiz.";
        if (!IpMath.IsUsableHostIp(start, mask)) return "Start IP host adresi olmalı (network/broadcast olamaz).";
        if (!string.IsNullOrWhiteSpace(pool.DefaultGateway) && pool.DefaultGateway != "0.0.0.0"
            && (!IpMath.TryParseIpv4(pool.DefaultGateway, out var gw) || !IpMath.SameSubnet(start, gw, mask))) return "Default gateway havuzun alt ağında olmalı.";
        if (!string.IsNullOrWhiteSpace(pool.DnsServer) && !IpMath.TryParseIpv4(pool.DnsServer, out _)) return "DNS sunucusu geçerli bir IPv4 olmalı.";
        if (pool.MaxUsers < 1) return "Max Users en az 1 olmalı.";
        uint broadcast = (start & mask) | ~mask;
        if ((ulong)start + (ulong)pool.MaxUsers - 1 >= broadcast)
            return $"Start IP + Max Users alt ağ sınırını aşıyor (bu başlangıçla en fazla {broadcast - start} kullanıcı).";
        return null;
    }

    /// <summary>"10,20,30" gibi trunk listesi; boş = tümü.</summary>
    public static bool TryParseVlanList(string? text, out List<int> vlans)
    {
        vlans = new();
        if (string.IsNullOrWhiteSpace(text)) return true;
        foreach (var part in text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var ends = part.Split('-');
            if (ends.Length > 2 || !int.TryParse(ends[0], out var first) || !int.TryParse(ends[^1], out var last)
                || !IsValidVlan(first) || !IsValidVlan(last) || last < first) return false;
            vlans.AddRange(Enumerable.Range(first, last - first + 1));
        }
        vlans = vlans.Distinct().Order().ToList();
        return true;
    }

    /// <summary>TryParseVlanList'in tersi: 10,20,30,31,32 → "10,20,30-32".</summary>
    public static string FormatVlanList(IEnumerable<int> vlans)
    {
        // Ardışık numaralarda (değer - sıra) sabittir; bu fark aralığı gruplar.
        var runs = vlans.Distinct().Order().Select((id, n) => (id, n)).GroupBy(x => x.id - x.n, x => x.id).Select(g => g.ToList());
        return string.Join(",", runs.Select(r => r.Count > 2 ? $"{r[0]}-{r[^1]}" : string.Join(",", r)));
    }
}
