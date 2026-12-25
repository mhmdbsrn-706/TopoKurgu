using System.Text.Json.Serialization;
using NetSim.Core.Enums;

namespace NetSim.Core.Models;

public sealed record Ipv6Route(string Prefix, string NextHop);
public sealed record TerminalAccount(string User, string PasswordHash, bool CanConfigure);

public sealed class RouteEntry
{
    public string NetworkIp { get; set; } = "";
    public string SubnetMask { get; set; } = "";
    public string? NextHopIp { get; set; }
    public string? ExitInterfaceName { get; set; }
    public int AdminDistance { get; set; } = (int)RouteSource.Static;
}

/// <summary>router rip / router ospf N. Network satırları IOS biçiminde: RIP "10.0.0.0", OSPF "10.0.0.0 0.0.0.255 area 0".</summary>
public sealed class RoutingProcess
{
    public int ProcessId { get; set; } = 1;
    public List<string> Networks { get; set; } = new();
    public List<string> PassiveInterfaces { get; set; } = [];
    public bool OriginateDefault { get; set; }
    public bool AlwaysDefault { get; set; }
    public bool AutoSummary { get; set; }
    public string? RouterId { get; set; }
    public int ReferenceBandwidth { get; set; } = 100;
    public bool Passive(NetworkInterface nic) => PassiveInterfaces.Contains(nic.Name, StringComparer.OrdinalIgnoreCase);
}

public sealed class Device
{
    public Guid DeviceId { get; set; } = Guid.NewGuid();
    public string Hostname { get; set; } = "";
    public DeviceType Type { get; set; }
    public string ModelCode { get; set; } = "";
    public float PosX { get; set; }
    public float PosY { get; set; }
    public string? ClusterName { get; set; }
    public bool PowerOn { get; set; } = true;
    [JsonIgnore] public int RackNumber { get; internal set; }
    [JsonIgnore] public bool SupplyAvailable { get; internal set; } = true;
    [JsonIgnore] public bool Powered => PowerOn && SupplyAvailable;
    public bool IpRoutingEnabled { get; set; }
    /// <summary>Uç cihazın DNS sunucusu (IP Configuration).</summary>
    public string? DnsServer { get; set; }
    /// <summary>NVRAM (startup-config); Save NVRAM ile güncellenir.</summary>
    public string? StartupConfigText { get; set; }
    public TerminalAccount? RemoteAccount { get; set; }
    public TerminalAccount? StartupAccount { get; set; }
    /// <summary>Server'da her zaman, router'da yalnız "ip dhcp pool" ile dolu (router'da yalnız DHCP kullanılır).</summary>
    public ServerServices? Services { get; set; }
    public List<NetworkInterface> Interfaces { get; set; } = new();
    public List<Ipv6Route> Ipv6Routes { get; set; } = [];
    public long ClockOffsetSeconds { get; set; }
    public string Ssid { get; set; } = "";
    public string WifiKeyHash { get; set; } = "";
    public List<string> PrintQueue { get; set; } = [];
    public List<RouteEntry> StaticRoutes { get; set; } = new();
    public List<AccessList> AccessLists { get; set; } = new();
    public List<PortForward> PortForwards { get; set; } = [];
    public RoutingProcess? Rip { get; set; }
    public RoutingProcess? Ospf { get; set; }

    [JsonIgnore] public bool IsRouter => Type is DeviceType.Router or DeviceType.Firewall ||
        (Type == DeviceType.SwitchL3 && IpRoutingEnabled);
    [JsonIgnore] public bool IsSwitch => Type is DeviceType.SwitchL2 or DeviceType.SwitchL3 or DeviceType.AccessPoint;
    [JsonIgnore] public bool IsHost => Type is DeviceType.Pc or DeviceType.Laptop or DeviceType.Server or DeviceType.Printer;

    public NetworkInterface? FindInterface(string name) =>
        Interfaces.FirstOrDefault(i => string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase));

    // GUI ve (Faz 4) CLI aynı metodları çağırır: tek doğruluk kaynağı.
    public NetworkInterface SetIp(string interfaceName, string? ip, string? mask, string? gateway = null)
    {
        var nic = FindInterface(interfaceName) ?? throw new ArgumentException($"{Hostname}: '{interfaceName}' arayüzü yok.");
        nic.IpAddress = ip;
        nic.SubnetMask = mask;
        nic.DefaultGateway = gateway;
        return nic;
    }

    public NetworkInterface EnsureSvi(int vlan)
    {
        if (Type != DeviceType.SwitchL3 || !Validation.TopologyValidator.IsValidVlan(vlan) || vlan is >= 1002 and <= 1005)
            throw new ArgumentException("L3 anahtar ve geçerli bir VLAN numarası gerekiyor.");
        if (FindInterface($"Vlan{vlan}") is { } existing) return existing;
        var svi = new NetworkInterface
        {
            Name = $"Vlan{vlan}", Media = PortMedia.Svi, AccessVlanId = vlan,
            MacAddress = DeviceFactory.NewMac(), PortMode = SwitchPortMode.Routed, AdminUp = false
        };
        Interfaces.Add(svi);
        return svi;
    }

    public NetworkInterface AddSubinterface(string parentName, int vlan, string? ip = null, string? mask = null)
    {
        var parent = FindInterface(parentName) ?? throw new ArgumentException($"{Hostname}: '{parentName}' arayüzü yok.");
        if (FindInterface($"{parent.Name}.{vlan}") is not null) throw new InvalidOperationException($"{parent.Name}.{vlan} zaten var.");
        var sub = new NetworkInterface
        {
            Name = $"{parent.Name}.{vlan}", Media = parent.Media, MacAddress = parent.MacAddress,
            ParentInterfaceName = parent.Name, EncapsulationVlan = vlan, IpAddress = ip, SubnetMask = mask,
            BandwidthMbps = parent.BandwidthMbps,
        };
        Interfaces.Add(sub);
        return sub;
    }
}
