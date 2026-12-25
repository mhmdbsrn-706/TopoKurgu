using NetSim.Core.Enums;

namespace NetSim.Core.Models;

/// <summary>Jenerik model kodlarıyla (NS-*) varsayılan portlu cihaz üretir.</summary>
public static class DeviceFactory
{
    public static Device Create(DeviceType type, Project project, float x, float y)
    {
        if (project.Devices.Count >= Limits.MaxDevices)
            throw new InvalidOperationException($"En fazla {Limits.MaxDevices} cihaz eklenebilir.");

        var (prefix, model, ports) = type switch
        {
            DeviceType.Router => ("R", "NS-R100",
                Ports("GigabitEthernet0/", 0, 1, PortMedia.Copper, 1000, SwitchPortMode.Routed)
                    .Concat(Ports("Serial0/0/", 0, 1, PortMedia.Serial, 2, SwitchPortMode.Routed))
                    .Append(Port("Console", PortMedia.Console, 0, SwitchPortMode.Routed))),
            DeviceType.SwitchL2 => ("SW", "NS-SW24",
                Ports("FastEthernet0/", 1, 24, PortMedia.Copper, 100, SwitchPortMode.Access)
                    .Concat(Ports("GigabitEthernet0/", 1, 2, PortMedia.Copper, 1000, SwitchPortMode.Access))
                    .Append(Port("Console", PortMedia.Console, 0, SwitchPortMode.Access))),
            DeviceType.SwitchL3 => ("MLS", "NS-L3-3600",
                Ports("GigabitEthernet1/0/", 1, 24, PortMedia.Copper, 1000, SwitchPortMode.Access)
                    .Concat(Ports("GigabitEthernet1/1/", 1, 2, PortMedia.Fiber, 1000, SwitchPortMode.Access))
                    .Append(Port("Console", PortMedia.Console, 0, SwitchPortMode.Access))),
            DeviceType.Hub => ("HUB", "NS-HUB8", Ports("Port", 0, 7, PortMedia.Copper, 100, SwitchPortMode.Routed)),
            DeviceType.Firewall => ("FW", "NS-FW100",
                Ports("GigabitEthernet1/", 1, 4, PortMedia.Copper, 1000, SwitchPortMode.Routed)
                    .Append(Port("Console", PortMedia.Console, 0, SwitchPortMode.Routed))),
            DeviceType.AccessPoint => ("AP", "NS-AP10", Ports("Port", 0, 0, PortMedia.Copper, 1000, SwitchPortMode.Access)),
            DeviceType.Pc => ("PC", "NS-PC", HostPorts()),
            DeviceType.Laptop => ("LT", "NS-LT", HostPorts()),
            DeviceType.Printer => ("PRN", "NS-PRN", HostPorts()),
            DeviceType.Server => ("SRV", "NS-SRV", HostPorts()),
            _ => throw new ArgumentOutOfRangeException(nameof(type)),
        };

        int n = 1;
        while (project.FindDevice($"{prefix}{n}") is not null) n++;
        return new Device
        {
            Type = type, ModelCode = model, Hostname = $"{prefix}{n}", PosX = x, PosY = y, Interfaces = ports.ToList(),
            Services = type == DeviceType.Server ? new ServerServices() : null,
        };
    }

    private static IEnumerable<NetworkInterface> HostPorts() =>
        [Port("FastEthernet0", PortMedia.Copper, 100, SwitchPortMode.Routed), Port("RS232", PortMedia.Rs232, 0, SwitchPortMode.Routed)];

    private static IEnumerable<NetworkInterface> Ports(string prefix, int from, int to, PortMedia media, int bw, SwitchPortMode mode) =>
        Enumerable.Range(from, to - from + 1).Select(i => Port($"{prefix}{i}", media, bw, mode));

    private static NetworkInterface Port(string name, PortMedia media, int bw, SwitchPortMode mode) =>
        new() { Name = name, Media = media, BandwidthMbps = bw, PortMode = mode, MacAddress = NewMac() };

    internal static string NewMac()
    {
        Span<byte> b = stackalloc byte[6];
        Random.Shared.NextBytes(b);
        b[0] = 0x02; // yerel yönetimli, unicast
        return Convert.ToHexString(b).Chunk(2).Select(c => new string(c)).Aggregate((x, y) => x + ":" + y);
    }
}
