using NetSim.Core.Models;
using NetSim.Core.Simulation;

namespace NetSim.Core.Assessment;

public static class ServiceExample
{
    public static Project Build()
    {
        var p = CampusExample.Build();
        p.ProjectName = "IPv6 ve Ağ Servisleri";
        Device Node(string name) => p.FindDevice(name)!;
        var core = Node("Core-Router-01");
        var branch = Node("Branch-Router");
        var fw = Node("Firewall-01");
        var server = Node("DNS-Server-01").Services!;
        foreach (string name in new[] { "TFTP", "FTP", "SYSLOG", "AAA", "EMAIL", "NTP", "PPP" }) server.Enable(name, true);
        server.DialNumber = "555";
        server.Files["ornek.txt"] = "TopoKurgu • Dosya aktarımı başarılı.";
        LabAccounts.Save(server, "demo", "netsim", true);
        LabAccounts.Save(server, "ogrenci", "netsim", false);
        server.DnsRecords.Add(new() { HostName = "servis.lab", RecordValue = "172.16.10.20" });

        server.DnsRecords.Add(new() { HostName = "servis.lab", RecordType = "AAAA", RecordValue = "2001:db8:30::20" });

        void Address(Device d, string ip, string? gw = null, string? name = null)
        {
            var port = name == null ? d.Interfaces[0] : d.FindInterface(name)!;
            if (Ipv6.Configure(port, $"2001:db8:{ip}/64", gw == null ? null : $"2001:db8:{gw}") is { } error)
                throw new InvalidOperationException(error);
        }
        Address(core, "10::1");
        Address(core, "12::1", name: "GigabitEthernet0/1");
        Address(fw, "12::2");
        Address(fw, "30::1", name: "GigabitEthernet1/2");
        Address(core, "15::1", name: "Serial0/0/0");
        Address(branch, "15::2", name: "Serial0/0/0");
        Address(branch, "50::1");
        Ipv6.SetRoute(core, "2001:db8:30::/64", "2001:db8:12::2");
        Ipv6.SetRoute(core, "2001:db8:50::/64", "2001:db8:15::2");
        Ipv6.SetRoute(fw, "::/0", "2001:db8:12::1");
        Ipv6.SetRoute(branch, "::/0", "2001:db8:15::1");
        foreach (var host in p.Devices.Where(d => d.IsHost))
        {
            var parts = host.Interfaces[0].IpAddress!.Split('.');
            var prefix = parts[0] switch { "10" => "10", "172" => "30", _ => "50" };
            Address(host, prefix + "::" + parts[3], prefix + "::1");
        }
        var laptop = Node("Branch-Laptop");
        p.Links.Remove(p.FindLink(laptop.Interfaces[0].InterfaceId)!);
        var ap = Node("Wireless-AP-01");
        ap.Ssid = "TopoKurgu-Lab";
        ap.WifiKeyHash = LabAccounts.Hash("netsim");
        var wifi = new SimulationEngine(p).JoinWifi(laptop, ap.Ssid, "netsim");
        if (!wifi.Success) throw new InvalidOperationException(wifi.Message);
        return p;
    }
}
