using NetSim.Core.Enums;
using NetSim.Core.Models;
using NetSim.Core.Validation;

namespace NetSim.Core.Assessment;

/// <summary>Yapılandırılmış örnek. Değerlendirilen laboratuvarların başlangıç durumunu değiştirmez.</summary>
public static class CampusExample
{
    public static Project Build()
    {
        const string lan = "255.255.255.0", transit = "255.255.255.252";
        var p = new Project { ProjectName = "Merkez Kampüs ve Şube", TopologyType = "Enterprise" };
        void Area(string text, int x, int y, int w, int h) =>
            p.Notes.Add(new CanvasNote { IsArea = true, Text = text, X = x, Y = y, Width = w, Height = h, Color = unchecked((int)0xff7196b5) });
        Area("MERKEZ KAMPÜS\n10.10.10.0/24", 20, 100, 460, 480);
        Area("DMZ SERVİSLERİ\n172.16.10.0/24", 525, 15, 435, 300);
        Area("ŞUBE OFİSİ\n192.168.10.0/24", 1000, 150, 440, 430);
        Device Node(DeviceType type, string name, int x, int y)
        {
            var d = LabSeedFactory.Add(p, type, x, y);
            d.Hostname = name;
            return d;
        }
        NetworkInterface Free(Device d) => d.Interfaces.First(i => i.Media == PortMedia.Copper && p.FindLink(i.InterfaceId) == null);
        void Connect(Device a, Device b) => p.Connect(Free(a), Free(b), CableCompatibility.ExpectedCopperCable(a.Type, b.Type));
        Device Host(Device sw, DeviceType type, string name, int x, int y, string net, int id)
        {
            var d = Node(type, name, x, y);
            d.SetIp("FastEthernet0", net + id, lan, net + 1);
            d.DnsServer = "172.16.10.20";
            Connect(sw, d);
            return d;
        }
        var core = Node(DeviceType.Router, "Core-Router-01", 280, 158);
        var dist = Node(DeviceType.SwitchL3, "HQ-Core", 280, 298);
        var access1 = Node(DeviceType.SwitchL2, "HQ-Access-01", 146, 402);
        var access2 = Node(DeviceType.SwitchL2, "HQ-Access-02", 385, 402);
        core.SetIp("GigabitEthernet0/0", "10.10.10.1", lan);
        core.SetIp("GigabitEthernet0/1", "10.0.0.1", transit);
        Connect(core, dist);
        Connect(dist, access1);
        Connect(dist, access2);
        Host(access1, DeviceType.Pc, "HQ-PC-01", 85, 520, "10.10.10.", 11);
        Host(access1, DeviceType.Pc, "HQ-PC-02", 210, 520, "10.10.10.", 12);
        Host(access2, DeviceType.Laptop, "HQ-Laptop-01", 385, 520, "10.10.10.", 13);

        var fw = Node(DeviceType.Firewall, "Firewall-01", 585, 158);
        var dmz = Node(DeviceType.SwitchL2, "DMZ-Switch", 730, 158);
        fw.SetIp("GigabitEthernet1/1", "10.0.0.2", transit);
        fw.SetIp("GigabitEthernet1/2", "172.16.10.1", lan);
        Connect(core, fw);
        Connect(fw, dmz);
        Host(dmz, DeviceType.Server, "Web-Server-01", 885, 58, "172.16.10.", 10);
        var dns = Host(dmz, DeviceType.Server, "DNS-Server-01", 885, 158, "172.16.10.", 20);
        Host(dmz, DeviceType.Server, "Backup-SRV", 885, 258, "172.16.10.", 30);
        dns.Services!.DnsEnabled = true;
        dns.Services.DnsRecords.Add(new DnsRecord { HostName = "portal.lab", RecordValue = "172.16.10.10" });
        dns.Services.DhcpEnabled = true;
        dns.Services.DhcpPools.Add(new DhcpPool { StartIp = "172.16.10.50", DefaultGateway = "172.16.10.1", DnsServer = "172.16.10.20", SubnetMask = lan });

        var branch = Node(DeviceType.Router, "Branch-Router", 1085, 409);
        var sw = Node(DeviceType.SwitchL2, "Branch-SW", 1225, 409);
        branch.SetIp("GigabitEthernet0/0", "192.168.10.1", lan);
        Connect(branch, sw);
        Host(sw, DeviceType.Pc, "Branch-PC-01", 1364, 267, "192.168.10.", 11);
        Host(sw, DeviceType.Printer, "Branch-Printer", 1364, 409, "192.168.10.", 12);
        Host(sw, DeviceType.Laptop, "Branch-Laptop", 1364, 526, "192.168.10.", 13);
        var ap = Node(DeviceType.AccessPoint, "Wireless-AP-01", 1195, 526);
        Connect(sw, ap);
        var from = core.SetIp("Serial0/0/0", "172.16.0.1", transit);
        from.ClockRate = 64000;
        p.Connect(from, branch.SetIp("Serial0/0/0", "172.16.0.2", transit), CableType.SerialDCE);
        core.StaticRoutes.Add(new RouteEntry { NetworkIp = "172.16.10.0", SubnetMask = lan, NextHopIp = "10.0.0.2" });
        core.StaticRoutes.Add(new RouteEntry { NetworkIp = "192.168.10.0", SubnetMask = lan, NextHopIp = "172.16.0.2" });
        branch.StaticRoutes.Add(new RouteEntry { NetworkIp = "0.0.0.0", SubnetMask = "0.0.0.0", NextHopIp = "172.16.0.1" });
        fw.StaticRoutes.Add(new RouteEntry { NetworkIp = "0.0.0.0", SubnetMask = "0.0.0.0", NextHopIp = "10.0.0.1" });
        void AccessNetwork(int id, string name, params Device[] switches)
        {
            p.Vlans.Add(new Vlan { VlanId = id, VlanName = name });
            foreach (var port in switches.SelectMany(d => d.Interfaces).Where(i => i.PortMode == SwitchPortMode.Access))
                port.AccessVlanId = id;
        }
        AccessNetwork(10, "Merkez Kampüs", dist, access1, access2);
        AccessNetwork(30, "DMZ Servisleri", dmz);
        AccessNetwork(50, "Şube Ofisi", sw, ap);
        return p;
    }
}
