using NetSim.Core.Cli;
using NetSim.Core.Models;
using NetSim.Core.Simulation;
using NetSim.Core.Validation;
using static NetSim.Core.Assessment.LabSeedFactory;

namespace NetSim.Core.Tests;

/// <summary>Packet Tracer uyumluluğu: RIP v2, OSPF, router DHCP, DHCP relay, yeni show komutları.</summary>
public class DynamicRoutingTests
{
    private static string Run(TerminalSession s, params string[] lines) =>
        string.Join("\n", lines.Select(l => s.Execute(l).Output));

    private static uint Ip(string s) { IpMath.TryParseIpv4(s, out var ip); return ip; }

    private static (Project P, SimulationEngine E, TerminalSession R1, TerminalSession R2) Lab02Serial()
    {
        var p = Lab02();
        var e = new SimulationEngine(p);
        var r1 = new TerminalSession(p.FindDevice("R1")!, p, e);
        var r2 = new TerminalSession(p.FindDevice("R2")!, p, e);
        Run(r1, "en", "conf t", "int s0/0/0", "no shut", "clock rate 64000", "end");
        Run(r2, "en");
        return (p, e, r1, r2);
    }

    [Fact]
    public void Rip_LearnsRemoteNetworks()
    {
        var (p, e, r1, r2) = Lab02Serial();
        Assert.False(e.Ping(p.FindDevice("PC1")!, Ip("10.10.2.10")).Success);

        Run(r1, "conf t", "router rip", "version 2", "network 10.10.1.0", "network 172.16.0.0", "no auto-summary", "end");
        Assert.Equal("R1#", r1.Prompt);
        Run(r2, "conf t", "router rip", "network 10.0.0.0", "network 172.16.0.1", "end");

        Assert.True(e.Ping(p.FindDevice("PC1")!, Ip("10.10.2.10")).Success);
        Assert.Contains("R    10.10.2.0/24 [120/1] via 172.16.0.2", r1.Execute("show ip route").Output);
        Assert.Contains("network 172.16.0.0", r2.Execute("show running-config").Output); // sınıflı ağa çevrildi
        Assert.Contains("\"rip\"", r1.Execute("show ip protocols").Output);

        // write + reload sonrası RIP geri gelir
        Run(r1, "write", "reload");
        Assert.NotNull(p.FindDevice("R1")!.Rip);
        Assert.True(e.Ping(p.FindDevice("PC1")!, Ip("10.10.2.10")).Success);

        Run(r1, "conf t", "no router rip", "end");
        Assert.False(e.Ping(p.FindDevice("PC1")!, Ip("10.10.2.10")).Success);
    }

    [Fact]
    public void Ospf_CostIncludesSerialLink_AndStaticWinsByDistance()
    {
        var (p, e, r1, r2) = Lab02Serial();
        Run(r1, "conf t", "router ospf 1", "network 10.10.1.0 0.0.0.255 area 0", "network 172.16.0.0 0.0.0.3 area 0", "end");
        Run(r2, "conf t", "router ospf 1", "network 0.0.0.0 255.255.255.255 area 0", "end");

        Assert.True(e.Ping(p.FindDevice("PC2")!, Ip("10.10.1.10")).Success);
        Assert.Contains("O    10.10.2.0/24 [110/51] via 172.16.0.2", r1.Execute("sh ip route").Output);
        Assert.Contains("% Kullanım", r1.Execute("conf t").Output + r1.Execute("router ospf 1").Output + r1.Execute("network 10.0.0.0 area 0").Output);
        Run(r1, "end");

        // AD 1 < 110: aynı önekte statik rota seçilir (yanlış next-hop ile kopar)
        Run(r1, "conf t", "ip route 10.10.2.0 255.255.255.0 172.16.0.9", "end");
        Assert.False(e.Ping(p.FindDevice("PC1")!, Ip("10.10.2.10")).Success);
    }

    [Fact]
    public void RouterDhcp_DirectAndViaHelperAddress()
    {
        var (p, e, r1, r2) = Lab02Serial();
        var pc1 = p.FindDevice("PC1")!;
        var pc2 = p.FindDevice("PC2")!;
        Run(r1, "conf t", "router rip", "network 10.0.0.0", "network 172.16.0.0", "end");
        Run(r2, "conf t", "router rip", "network 10.0.0.0", "network 172.16.0.0", "end");

        // R2 kendi LAN'ına ve relay üzerinden R1 LAN'ına dağıtır
        Run(r2, "conf t", "ip dhcp excluded-address 10.10.1.1 10.10.1.20",
            "ip dhcp pool LAN2", "network 10.10.2.0 255.255.255.0", "default-router 10.10.2.1", "exit",
            "ip dhcp pool LAN1", "network 10.10.1.0 255.255.255.0", "default-router 10.10.1.1", "dns-server 10.10.2.50", "end");

        var direct = e.RenewDhcp(pc2);
        Assert.True(direct.Success, direct.Message);

        Assert.False(e.RenewDhcp(pc1).Success); // relay yokken yayın R1'de kalır
        Run(r1, "conf t", "int g0/0", "ip helper-address 172.16.0.2", "end");
        var relayed = e.RenewDhcp(pc1);
        Assert.True(relayed.Success, relayed.Message);
        var nic = SimulationEngine.HostNic(pc1)!;
        Assert.Equal("10.10.1.1", nic.DefaultGateway);
        Assert.True(Ip(nic.IpAddress!) >= Ip("10.10.1.21")); // excluded-address atlandı
        Assert.Equal("10.10.2.50", pc1.DnsServer);
        Assert.True(e.Ping(pc1, Ip("10.10.2.1")).Success);

        Assert.Contains(nic.IpAddress!, r2.Execute("show ip dhcp binding").Output);
        Assert.Contains("ip helper-address 172.16.0.2", r1.Execute("show run").Output);
        Assert.Contains("Pool LAN1", r2.Execute("show ip dhcp pool").Output);
    }

    [Fact]
    public void Show_MacTableAndCdp()
    {
        var p = Lab01();
        var e = new SimulationEngine(p);
        var sw = p.Devices.First(d => d.IsSwitch);
        var hosts = p.Devices.Where(d => d.IsHost && SimulationEngine.HostNic(d)?.IpAddress is not null).ToList();
        e.Ping(hosts[0], Ip(SimulationEngine.HostNic(hosts[1])!.IpAddress!));
        var s = new TerminalSession(sw, p, e);
        Assert.Contains("DYNAMIC", s.Execute("show mac address-table").Output);
        Assert.DoesNotContain("Invalid", s.Execute("show cdp neighbors").Output);
    }
}
