namespace NetSim.Core.Validation;

public sealed record VlsmRequirement(string Name, int Hosts);

public sealed record VlsmSubnet(string Name, int RequestedHosts, uint Network, int Prefix)
{
    public uint Mask => Prefix == 0 ? 0 : uint.MaxValue << (32 - Prefix);
    public uint Broadcast => Network | ~Mask;
    public int UsableHosts => (int)(Broadcast - Network - 1);
    public string Cidr => $"{IpMath.FormatIpv4(Network)}/{Prefix}";
    public string FirstHost => IpMath.FormatIpv4(Network + 1);
    public string LastHost => IpMath.FormatIpv4(Broadcast - 1);
}

/// <summary>Bonus: VLSM. En büyük gereksinimden başlayarak ardışık, hizalı alt ağlar ayırır.</summary>
public static class VlsmPlanner
{
    public static string ToCsv(IEnumerable<VlsmSubnet> subnets, Func<string, string>? translate = null)
    {
        const string headers = "Ad;İstenen;Kullanılabilir;Ağ;Maske;İlk Host;Son Host;Broadcast";
        var sb = new System.Text.StringBuilder(translate?.Invoke(headers) ?? headers).Append('\n');
        foreach (var s in subnets)
            sb.Append($"\"{s.Name.Replace("\"", "\"\"")}\";{s.RequestedHosts};{s.UsableHosts};{s.Cidr};{IpMath.FormatIpv4(s.Mask)};{s.FirstHost};{s.LastHost};{IpMath.FormatIpv4(s.Broadcast)}\n");
        return sb.ToString();
    }

    /// <summary>Hata metni ya da null. Sıralı ayırma, azalan boyutlarda hizalamayı kendiliğinden korur.</summary>
    public static string? Plan(string baseCidr, IEnumerable<VlsmRequirement> requirements, out List<VlsmSubnet> subnets)
    {
        subnets = new();
        var parts = baseCidr.Trim().Split('/');
        if (parts.Length != 2 || !IpMath.TryParseIpv4(parts[0], out var baseIp) || !int.TryParse(parts[1], out var basePrefix) || basePrefix is < 1 or > 30)
            return "Ana ağ CIDR biçiminde olmalı (ör. 192.168.0.0/24, /1–/30).";
        uint baseMask = uint.MaxValue << (32 - basePrefix);
        if ((baseIp & baseMask) != baseIp) return $"{baseCidr} bir ağ adresi değil; {IpMath.FormatIpv4(baseIp & baseMask)}/{basePrefix} olmalı.";

        var list = requirements.ToList();
        if (list.Count == 0) return "En az bir gereksinim girin.";
        if (list.FirstOrDefault(r => r.Hosts < 1 || string.IsNullOrWhiteSpace(r.Name)) is { } bad) return $"'{bad.Name}': ad boş olamaz, host sayısı ≥ 1 olmalı.";

        ulong next = baseIp, end = (ulong)baseIp + (1UL << (32 - basePrefix));
        foreach (var r in list.OrderByDescending(r => r.Hosts))
        {
            int prefix = 32 - (int)Math.Ceiling(Math.Log2(r.Hosts + 2.0));
            prefix = Math.Min(prefix, 30);
            ulong size = 1UL << (32 - prefix);
            if (prefix < basePrefix || next + size > end)
                return $"'{r.Name}' ({r.Hosts} host) {baseCidr} içine sığmıyor.";
            subnets.Add(new VlsmSubnet(r.Name, r.Hosts, (uint)next, prefix));
            next += size;
        }
        return null;
    }
}
