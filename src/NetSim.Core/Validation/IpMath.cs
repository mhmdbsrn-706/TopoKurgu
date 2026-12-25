using System.Globalization;

namespace NetSim.Core.Validation;

public static class IpMath
{
    public static bool TryParseIpv4(string? text, out uint result)
    {
        result = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var parts = text.Trim().Split('.');
        if (parts.Length != 4) return false;
        foreach (var p in parts)
        {
            if (!byte.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out byte octet)) return false;
            result = (result << 8) | octet;
        }
        return true;
    }

    public static string FormatIpv4(uint ip) =>
        $"{(ip >> 24) & 0xFF}.{(ip >> 16) & 0xFF}.{(ip >> 8) & 0xFF}.{ip & 0xFF}";

    public static bool IsContiguousMask(uint mask, bool allowZero = false) =>
        mask == 0 ? allowZero : ((~mask) & (~mask + 1)) == 0;

    public static int GetPrefixLength(uint mask)
    {
        int bits = 0;
        while ((mask & 0x80000000u) != 0) { bits++; mask <<= 1; }
        return bits;
    }

    public static bool IsReservedHostAddress(uint ip)
    {
        byte first = (byte)(ip >> 24);
        byte second = (byte)((ip >> 16) & 0xFF);
        return first == 0 || first == 127 || first >= 224 || (first == 169 && second == 254);
    }

    public static bool IsUsableHostIp(uint ip, uint mask)
    {
        if (!IsContiguousMask(mask) || IsReservedHostAddress(ip)) return false;
        if (GetPrefixLength(mask) >= 31) return true;
        uint network = ip & mask;
        uint broadcast = network | ~mask;
        return ip != network && ip != broadcast;
    }

    public static bool SameSubnet(uint ipA, uint ipB, uint mask) => (ipA & mask) == (ipB & mask);

    public static bool SubnetsOverlap(uint netA, uint maskA, uint netB, uint maskB)
    {
        uint startA = netA & maskA, endA = startA | ~maskA;
        uint startB = netB & maskB, endB = startB | ~maskB;
        return startA <= endB && startB <= endA;
    }
}
