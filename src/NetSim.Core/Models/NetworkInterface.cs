using NetSim.Core.Enums;
using NetSim.Core.Validation;

namespace NetSim.Core.Models;

public sealed class NetworkInterface
{
    public Guid InterfaceId { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public PortMedia Media { get; set; }
    public string? Description { get; set; }
    public string MacAddress { get; set; } = "";
    public string? IpAddress { get; set; }
    public string? SubnetMask { get; set; }
    public string? DefaultGateway { get; set; }
    /// <summary>Uç cihaz IP'sini DHCP'den alır (ipconfig /renew).</summary>
    public bool DhcpEnabled { get; set; }
    public bool Ipv6Auto { get; set; }
    public int Ipv6Prefix { get; set; } = 64;
    public string? Ipv6Gateway { get; set; }
    public string? Ipv6Address { get; set; }
    public int BandwidthMbps { get; set; } = 1000;
    public int? AutoBandwidthMbps { get; set; }
    public void SetSpeed(int? speed)
    {
        if (speed == null)
        {
            BandwidthMbps = AutoBandwidthMbps ?? BandwidthMbps;
            AutoBandwidthMbps = null;
            return;
        }
        AutoBandwidthMbps ??= BandwidthMbps;
        BandwidthMbps = speed.Value;
    }
    public DuplexMode Duplex { get; set; } = DuplexMode.Auto;
    public int ClockRate { get; set; }
    public bool AdminUp { get; set; } = true;
    public SwitchPortMode PortMode { get; set; } = SwitchPortMode.Routed;
    public int AccessVlanId { get; set; } = 1;
    public int NativeVlanId { get; set; } = 1;
    /// <summary>Boş liste = tüm VLAN'lara izin (IOS varsayılanı).</summary>
    public List<int> TrunkAllowedVlans { get; set; } = new();
    /// <summary>Router alt arayüzü (ör. Gi0/0.10) için fiziksel üst port adı.</summary>
    public string? ParentInterfaceName { get; set; }
    /// <summary>Alt arayüzün dot1Q VLAN etiketi.</summary>
    public int? EncapsulationVlan { get; set; }
    /// <summary>ip access-group NAME in / out (yalnız router/firewall).</summary>
    public string? AclIn { get; set; }
    public int? OspfCost { get; set; }
    public string? AclOut { get; set; }
    public NatSide NatSide { get; set; }
    public string? NatOverloadAcl { get; set; }
    /// <summary>ip helper-address: bu arayüze gelen DHCP yayınları bu sunucuya iletilir (relay).</summary>
    public string? HelperAddress { get; set; }

    public bool TryGetIpv4(out uint ip, out uint mask)
    {
        mask = 0;
        return IpMath.TryParseIpv4(IpAddress, out ip)
            && IpMath.TryParseIpv4(SubnetMask, out mask)
            && IpMath.IsContiguousMask(mask);
    }

    public bool AllowsVlan(int vlan) => TrunkAllowedVlans.Count == 0 || TrunkAllowedVlans.Contains(vlan);
}
