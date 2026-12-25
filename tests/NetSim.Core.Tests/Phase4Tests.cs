using NetSim.Core.Cli;
using NetSim.Core.Enums;
using NetSim.Core.Models;
using NetSim.Core.Simulation;
using NetSim.Core.Validation;
using static NetSim.Core.Assessment.LabSeedFactory;

namespace NetSim.Core.Tests;

public class ServicesTests
{
    internal static Project Lab03Solved()
    {
        var p = Lab03();
        var s = p.FindDevice("SRV-CORE")!.Services!;
        s.DhcpEnabled = true;
        s.DhcpPools.Add(new DhcpPool { PoolName = "LAN10", StartIp = "192.168.10.50", SubnetMask = "255.255.255.0", DefaultGateway = "192.168.10.1", DnsServer = "192.168.10.10", MaxUsers = 50 });
        s.DnsEnabled = true;
        s.DnsRecords.Add(new DnsRecord { HostName = "portal.lab", RecordType = "A", RecordValue = "192.168.20.20" });
        return p;
    }

    [Fact]
    public void Lab03_AcceptanceCriterion_DhcpThenBrowseByName()
    {
        var p = Lab03Solved();
        var engine = new SimulationEngine(p);
        var pc1 = p.FindDevice("PC1")!;
        var pc2 = p.FindDevice("PC2")!;

        var dhcp = engine.RenewDhcp(pc1);
        Assert.True(dhcp.Success, dhcp.Message);
        var nic = pc1.FindInterface("FastEthernet0")!;
        Assert.Equal(("192.168.10.50", "255.255.255.0", "192.168.10.1", "192.168.10.10"), (nic.IpAddress, nic.SubnetMask, nic.DefaultGateway, pc1.DnsServer));
        Assert.Equal([DhcpOp.Discover, DhcpOp.Offer, DhcpOp.Request, DhcpOp.Ack],
            dhcp.Events.Where(e => e.AtDevice is "SRV-CORE" or "PC1").Select(e => ((DhcpMessage)e.Frame!.Ip!.App!).Op));

        Assert.True(engine.RenewDhcp(pc2).Success);
        Assert.Equal("192.168.10.51", pc2.FindInterface("FastEthernet0")!.IpAddress);
        Assert.Equal(2, p.FindDevice("SRV-CORE")!.Services!.Leases.Count);
        Assert.True(engine.RenewDhcp(pc1).Success); // yenileme aynı kirayı korur
        Assert.Equal("192.168.10.50", nic.IpAddress);

        var web = engine.Browse(pc1, "http://portal.lab/index.html");
        Assert.True(web.Success, web.Message);
        Assert.Contains("portal.lab", web.Body);
        Assert.Contains(web.Events, e => e.Protocol == ProtocolType.Dns);
        Assert.Contains(web.Events, e => e.Protocol == ProtocolType.Http && e.AtDevice == "SRV-WEB");
    }

    [Fact]
    public void Services_SurviveNsimRoundtrip()
    {
        var back = NetSim.Data.Serialization.NsimJsonSerializer.Deserialize(NetSim.Data.Serialization.NsimJsonSerializer.Serialize(Lab03Solved()));
        var s = back.FindDevice("SRV-CORE")!.Services!;
        Assert.True(s.DhcpEnabled && s.DnsEnabled);
        Assert.Equal("192.168.10.50", s.DhcpPools.Single().StartIp);
        Assert.Equal("portal.lab", s.DnsRecords.Single().HostName);
        Assert.True(back.FindDevice("PC1")!.FindInterface("FastEthernet0")!.DhcpEnabled);
        Assert.Null(back.FindDevice("PC1")!.Services);
    }

    [Fact]
    public void Lab03_Unsolved_DhcpAndBrowseFail()
    {
        var p = Lab03();
        var engine = new SimulationEngine(p);
        var pc1 = p.FindDevice("PC1")!;
        Assert.False(engine.RenewDhcp(pc1).Success);
        Assert.Null(pc1.FindInterface("FastEthernet0")!.IpAddress);
        Assert.False(engine.Browse(pc1, "portal.lab").Success);
    }

    [Fact]
    public void Dns_CnameChainAndNxdomain()
    {
        var p = Lab03Solved();
        p.FindDevice("SRV-CORE")!.Services!.DnsRecords.Add(new DnsRecord { HostName = "www.lab", RecordType = "CNAME", RecordValue = "portal.lab" });
        var engine = new SimulationEngine(p);
        var pc1 = p.FindDevice("PC1")!;
        engine.RenewDhcp(pc1);

        var r = engine.Resolve(pc1, "www.lab");
        Assert.True(r.Success, r.Message);
        Assert.Equal("192.168.20.20", IpMath.FormatIpv4(r.Address!.Value));
        Assert.Empty(engine.Resolve(pc1, "www.lab").Events); // önbellekten
        Assert.Contains("NXDOMAIN", engine.Resolve(pc1, "yok.lab").Message);
    }

    [Theory]
    [InlineData("192.168.10.50", 50, null)]
    [InlineData("192.168.10.250", 50, "aşıyor")]
    [InlineData("192.168.10.0", 10, "host adresi")]
    public void DhcpPoolRule(string start, int max, string? errorPart)
    {
        var error = TopologyValidator.CheckDhcpPool(new DhcpPool { StartIp = start, SubnetMask = "255.255.255.0", DefaultGateway = "192.168.10.1", MaxUsers = max });
        if (errorPart is null) Assert.Null(error); else Assert.Contains(errorPart, error);
    }
}

public class CliTests
{
    private static string Run(TerminalSession s, params string[] lines) =>
        string.Join("\n", lines.Select(l => s.Execute(l).Output));

    [Fact]
    public void Lab02_SolvedEntirelyFromCli()
    {
        var p = Lab02();
        var engine = new SimulationEngine(p);
        var r1 = new TerminalSession(p.FindDevice("R1")!, p, engine);
        var r2 = new TerminalSession(p.FindDevice("R2")!, p, engine);

        Run(r1, "en", "conf t", "int s0/0/0", "no shut", "clock rate 64000", "exit", "ip route 10.10.2.0 255.255.255.0 172.16.0.2", "end");
        Run(r2, "enable", "configure terminal", "ip route 10.10.1.0 255.255.255.0 172.16.0.1", "end");
        Assert.Equal("R1#", r1.Prompt);

        IpMath.TryParseIpv4("10.10.2.10", out var dst);
        var ping = engine.Ping(p.FindDevice("PC1")!, dst);
        Assert.True(ping.Success, ping.Message);
        Assert.Equal(62, ping.ReplyTtl);

        var routes = r1.Execute("show ip route").Output;
        Assert.Contains("C    10.10.1.0/24 is directly connected, GigabitEthernet0/0", routes);
        Assert.Contains("S    10.10.2.0/24 [1/0] via 172.16.0.2", routes);
        Assert.Matches(@"Serial0/0/0\s+172\.16\.0\.1\s+YES\s+manual\s+up\s+up", r1.Execute("sh ip int br").Output);
        Assert.Contains("!!!!!", r1.Execute("ping 10.10.2.10").Output);
    }

    [Fact]
    public void InterfaceRange_TrunkListAndDescription_SurviveReload()
    {
        var p = NetSim.Core.Assessment.LabSeedFactory.Lab04();
        var sw = p.FindDevice("SW1")!;
        var s = new TerminalSession(sw, p, new SimulationEngine(p));
        NetworkInterface Port(int n) => sw.FindInterface($"FastEthernet0/{n}")!;

        Run(s, "en", "conf t", "interface range fa0/1 - 3, fa0/5");
        Assert.Equal("SW1(config-if-range)#", s.Prompt);
        Run(s, "switchport mode trunk", "switchport trunk allowed vlan 10-12,20", "switchport trunk allowed vlan add 30", "switchport trunk allowed vlan remove 11", "description Kat 1 omurga");
        foreach (int n in new[] { 1, 2, 3, 5 })
        {
            Assert.Equal([10, 12, 20, 30], Port(n).TrunkAllowedVlans);
            Assert.Equal("Kat 1 omurga", Port(n).Description);
        }
        Assert.Null(Port(4).Description);
        Assert.Contains("en az bir", s.Execute("switchport trunk allowed vlan remove 1-4094").Output); // boş liste "tümü" sayılırdı
        Assert.Equal(4, Port(1).TrunkAllowedVlans.Count);

        Run(s, "switchport trunk allowed vlan all", "switchport trunk allowed vlan remove 5", "end", "write");
        Assert.Contains("switchport trunk allowed vlan 1-4,6-4094", sw.StartupConfigText);
        Assert.Contains("1-4,6-4094", s.Execute("show interfaces trunk").Output);
        Run(s, "conf t", "int fa0/1", "no description", "no switchport trunk allowed vlan", "end", "reload");
        Assert.Equal("Kat 1 omurga", Port(1).Description);
        Assert.Equal(4093, Port(1).TrunkAllowedVlans.Count);

        // Aralıktayken verilen genel komut bir kez çalışır ve seçimi bırakır.
        Run(s, "conf t", "int range fa0/1-2", "int fa0/4");
        Assert.Equal("SW1(config-if)#", s.Prompt);
        Assert.Contains("Invalid interface range", s.Execute("int range fa0/1-999").Output);
        Assert.Contains("Description: Kat 1 omurga", s.Execute("do show interfaces fa0/2").Output);
    }

    [Fact]
    public void QuestionMark_ListsCommandsInEveryMode()
    {
        var p = NetSim.Core.Assessment.LabSeedFactory.Lab04();
        var engine = new SimulationEngine(p);
        var r = new TerminalSession(p.FindDevice("R1")!, p, engine);
        Assert.Contains("enable", r.Execute("?").Output);
        foreach (var (enter, expected) in new[] { ("en", "configure terminal"), ("conf t", "router rip"), ("int g0/0", "ip address"), ("router rip", "auto-summary"),
            ("router ospf 1", "area"), ("ip dhcp pool A", "default-router"), ("ip access-list extended A", "permit") })
        {
            r.Execute(enter);
            Assert.Contains(expected, r.Execute("?").Output);
        }
        Assert.Contains("show ip route", r.Execute("show ?").Output);
        var sw = new TerminalSession(p.FindDevice("SW1")!, p, engine);
        Assert.DoesNotContain("show ip route", sw.Execute("show ?").Output);
    }

    [Fact]
    public void InvalidAndModeErrors()
    {
        var p = Lab02();
        var s = new TerminalSession(p.FindDevice("R1")!, p, new SimulationEngine(p));
        Assert.Contains("Invalid input", s.Execute("conf t").Output); // user mode
        Run(s, "en", "conf t", "int g0/1");
        Assert.Equal("R1(config-if)#", s.Prompt);
        Assert.Contains("çakışıyor", s.Execute("ip address 10.10.1.5 255.255.255.0").Output); // Gi0/0 alt ağıyla çakışır
        Assert.Null(p.FindDevice("R1")!.FindInterface("GigabitEthernet0/1")!.IpAddress);
        Assert.Contains("Invalid", s.Execute("switchport mode trunk").Output);
        Assert.Contains("Inconsistent", s.Execute("ip route 10.10.2.5 255.255.255.0 172.16.0.2").Output);
        Assert.Contains("zaten var", s.Execute("hostname R2").Output);
        Assert.Equal("R1", p.FindDevice("R1")!.Hostname);
    }

    [Fact]
    public void Reload_DiscardsUnsavedChanges_KeepsSaved()
    {
        var p = Lab02();
        var r1 = p.FindDevice("R1")!;
        var s = new TerminalSession(r1, p, new SimulationEngine(p));
        Run(s, "en", "conf t", "int g0/0.10", "encapsulation dot1Q 10", "ip address 10.99.0.1 255.255.255.0", "end", "copy running-config startup-config");
        Run(s, "conf t", "int s0/0/0", "no shutdown", "end");
        Assert.True(r1.FindInterface("Serial0/0/0")!.AdminUp);

        s.Execute("reload");
        Assert.False(r1.FindInterface("Serial0/0/0")!.AdminUp);               // kaydedilmemişti
        Assert.Equal("10.99.0.1", r1.FindInterface("GigabitEthernet0/0.10")!.IpAddress); // kaydedilmişti
        Assert.Equal("10.10.1.1", r1.FindInterface("GigabitEthernet0/0")!.IpAddress);
        Assert.False(ConfigRenderer.IsNvramDirty(r1, p));
    }

    [Fact]
    public void SwitchVlanCommands()
    {
        var p = Lab01();
        var s = new TerminalSession(p.FindDevice("SW1")!, p, new SimulationEngine(p));
        Run(s, "en", "conf t", "vlan 10", "name SALES", "int fa0/1", "switchport access vlan 10", "int g0/1", "switchport mode trunk", "switchport trunk native vlan 99", "end");
        var brief = s.Execute("show vlan brief").Output;
        Assert.Matches(@"10\s+SALES\s+active\s+Fa0/1", brief);
        Assert.Contains("switchport trunk native vlan 99", s.Execute("show run").Output);
        Assert.Contains("Invalid", s.Execute("show ip route").Output);
    }

    [Fact]
    public void HostCommandPrompt_RenewPingByNameNslookup()
    {
        var p = ServicesTests.Lab03Solved();
        var engine = new SimulationEngine(p);
        var pc = new HostCommandSession(p.FindDevice("PC1")!, engine);

        var renew = pc.Execute("ipconfig /renew");
        Assert.True(renew.Changed);
        Assert.Contains("192.168.10.50", renew.Output);
        Assert.Contains(renew.Events!, e => e.Protocol == ProtocolType.Dhcp);

        var ping = pc.Execute("ping portal.lab").Output;
        Assert.Contains("Pinging portal.lab [192.168.20.20]", ping);
        Assert.Contains("Reply from 192.168.20.20: bytes=32 time<1ms TTL=63", ping);
        Assert.Contains("Received = 4", ping);
        Assert.Contains("192.168.10.1", pc.Execute("tracert 192.168.20.20").Output);
        Assert.Contains("192.168.10.1", pc.Execute("arp -a").Output);
        Assert.Contains("can't find yok.lab", pc.Execute("nslookup yok.lab").Output);
        Assert.Equal("Invalid Command.", pc.Execute("foo").Output);
    }
}

public class OsiTests
{
    [Fact]
    public void LayersFollowDeviceType_AndDecisionsExplainForwarding()
    {
        var p = ServicesTests.Lab03Solved();
        var engine = new SimulationEngine(p);
        engine.RenewDhcp(p.FindDevice("PC1")!);
        var events = engine.Browse(p.FindDevice("PC1")!, "portal.lab").Events;

        int atRouter = events.ToList().FindIndex(e => e.AtDevice == "R1" && e.Protocol == ProtocolType.Http);
        var router = OsiAnalyzer.Analyze(p, events, atRouter);
        Assert.True(router.InLayers.Single(l => l.Number == 3).Active);
        Assert.False(router.InLayers.Single(l => l.Number == 4).Active); // router L4+ gri
        Assert.Contains("TCP", router.InLayers.Single(l => l.Number == 4).Detail);
        Assert.Contains(router.Decisions, d => d.Contains("Longest Prefix") && d.Contains("GigabitEthernet0/1"));
        Assert.NotNull(router.OutLayers);

        int atSwitch = events.ToList().FindIndex(e => e.AtDevice == "SW1");
        Assert.False(OsiAnalyzer.Analyze(p, events, atSwitch).InLayers.Single(l => l.Number == 3).Active);

        int atServer = events.ToList().FindIndex(e => e.AtDevice == "SRV-WEB" && e.Protocol == ProtocolType.Http);
        var server = OsiAnalyzer.Analyze(p, events, atServer);
        var l7 = server.InLayers.Single(l => l.Number == 7);
        Assert.True(l7.Active);
        Assert.Contains("HTTP GET", l7.Detail);
        Assert.Contains(server.Decisions, d => d.Contains("200 OK"));
    }
}
