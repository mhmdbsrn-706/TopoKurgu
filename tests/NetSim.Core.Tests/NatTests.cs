using NetSim.Core.Cli;
using NetSim.Core.Models;
using NetSim.Core.Simulation;
using NetSim.Data.Serialization;

namespace NetSim.Core.Tests;

public class NatTests
{
    private const string Forward = "ip nat inside source static tcp 192.168.10.10 80 interface g0/1 8080";
    private static Project Build()
    {
        var p = ServicesTests.Lab03Solved();
        p.FindDevice("SRV-CORE")!.Services!.HttpEnabled = true;
        p.FindDevice("SRV-WEB")!.FindInterface("FastEthernet0")!.DefaultGateway = null;
        LabScenarioTests.Cli(p, "R1", "en", "conf t", "int g0/0", "ip nat inside", "exit",
            "int g0/1", "ip nat outside", "exit", "access-list 10 permit 192.168.10.0 0.0.0.255",
            "ip nat inside source list 10 interface g0/1 overload", Forward, "end");
        return p;
    }

    [Fact]
    public void TwoClientsShareOneAddressAndReceiveTheirOwnRequests()
    {
        var p = Build();
        var e = new SimulationEngine(p);
        var r = p.FindDevice("R1")!;
        var ports = new HashSet<int>();
        foreach (var name in new[] { "PC1", "PC2" })
        {
            var client = p.FindDevice(name)!;
            Assert.True(e.RenewDhcp(client).Success);
            var web = e.Browse(client, "192.168.20.20");
            Assert.True(web.Success, web.Message);
            var request = web.Events.Single(x => x.AtDevice == "SRV-WEB" && x.Frame?.Ip?.App is HttpMessage).Frame!.Ip!;
            Assert.Equal(0xc0a81401u, request.Src);
            Assert.True(ports.Add(request.App!.SrcPort));
            var syn = web.Events.Single(x => x.AtDevice == "SRV-WEB" && x.Frame?.Ip?.App is TcpProbe { Flag: TcpFlag.Syn });
            Assert.Equal(request.App.SrcPort, syn.Frame!.Ip!.App!.SrcPort);
            Assert.Contains(web.Events, x => x.AtDevice == name && x.Frame?.Ip?.App is HttpMessage { DstPort: 1025, IsResponse: true });
            Assert.Contains(web.Events, x => x.Info.StartsWith("NAT TCP"));
        }
        var cli = new TerminalSession(r, p, e);
        cli.Execute("en");
        var table = cli.Execute("show ip nat translations").Output;
        Assert.Contains("192.168.10.50:1025", table);
        Assert.Contains("192.168.10.51:1025", table);
        cli.Execute("clear ip nat translation *");
        Assert.DoesNotContain("192.168.10.50", e.NatTable(r));
        Assert.Contains("static", e.NatTable(r));
    }

    [Fact]
    public void StaticForwardSurvivesStartupAndFileAndCanBeRemoved()
    {
        var p = Build();
        LabScenarioTests.Cli(p, "R1", "en", "wr", "reload");
        p = NsimJsonSerializer.Deserialize(NsimJsonSerializer.Serialize(p));
        Assert.Single(p.FindDevice("R1")!.PortForwards);
        Assert.Equal("10", p.FindDevice("R1")!.FindInterface("GigabitEthernet0/1")!.NatOverloadAcl);
        var e = new SimulationEngine(p);
        var external = p.FindDevice("SRV-WEB")!;
        var cli = new TerminalSession(p.FindDevice("R1")!, p, e);
        cli.Execute("en");
        var web = e.Browse(external, "http://192.168.20.1:8080/");
        Assert.True(web.Success, web.Message);
        Assert.Contains(web.Events, x => x.AtDevice == "SRV-CORE" && x.Frame?.Ip?.App is HttpMessage { DstPort: 80 });
        Assert.Contains(web.Events, x => x.AtDevice == "SRV-WEB" && x.Frame?.Ip?.App is HttpMessage { SrcPort: 8080 });
        cli.Execute("conf t");
        Assert.False(cli.Execute(Forward).Changed);
        Assert.True(cli.Execute("no " + Forward).Changed);
        Assert.False(e.Browse(external, "192.168.20.1:8080").Success);
    }

    [Fact]
    public void DnsTranslationAndMissingInsideInterface()
    {
        var p = Build();
        var e = new SimulationEngine(p);
        var pc = p.FindDevice("PC1")!;
        Assert.True(e.RenewDhcp(pc).Success);
        var server = p.FindDevice("SRV-WEB")!.Services!;
        server.DnsEnabled = true;
        server.DnsRecords.Add(new DnsRecord { HostName = "www.lab", RecordType = "A", RecordValue = "192.168.20.20" });
        pc.DnsServer = "192.168.20.20";
        var web = e.Browse(pc, "www.lab");
        Assert.True(web.Success, web.Message);
        Assert.Contains(web.Events, x => x.Info.StartsWith("NAT UDP"));
        LabScenarioTests.Cli(p, "R1", "en", "conf t", "int g0/0", "no ip nat inside", "end");
        Assert.False(e.Browse(pc, "192.168.20.20").Success);
    }
}
