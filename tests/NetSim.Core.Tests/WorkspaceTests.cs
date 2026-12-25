using NetSim.Core.Assessment;
using NetSim.Core.Cli;
using NetSim.Core.Enums;
using NetSim.Core.Models;
using NetSim.Core.Simulation;
using NetSim.Core.Validation;
using NetSim.Data.Serialization;

namespace NetSim.Core.Tests;

public class WorkspaceTests
{
    [Fact]
    public void Campus_HasThreeAreasAndRoutedServices()
    {
        var project = NsimJsonSerializer.Deserialize(NsimJsonSerializer.Serialize(CampusExample.Build()));
        Assert.Equal(3, project.Notes.Count(n => n.IsArea));
        Assert.Equal(18, project.Devices.Count);
        Assert.All(project.Links, l => Assert.Equal(LinkState.Up, CableCompatibility.EvaluateLink(project, l)));
        var report = IpPlanner.Analyze(project);
        Assert.Empty(report.Conflicts);
        Assert.Equal("10", report.Subnets.Single(s => s.Network == "10.10.10.0").Vlan);
        Assert.Equal("30", report.Subnets.Single(s => s.Network == "172.16.10.0").Vlan);
        Assert.Equal("50", report.Subnets.Single(s => s.Network == "192.168.10.0").Vlan);
        Assert.All(report.Subnets.Where(s => s.Prefix == 30), s => Assert.Equal("-", s.Vlan));
        var engine = new SimulationEngine(project);
        var hq = project.FindDevice("HQ-PC-01")!;
        Assert.Equal(DeviceType.Printer, project.FindDevice("Branch-Printer")!.Type);
        Assert.True(engine.Ping(hq, 0xc0a80a0c).Success);
        var result = engine.Browse(hq, "http://portal.lab");
        Assert.True(result.Success, result.Message);
        Assert.NotNull(OsiAnalyzer.NextTransmission(result.Events, 0));
        IpMath.TryParseIpv4("192.168.10.11", out var branch);
        var ping = engine.Ping(hq, branch);
        Assert.True(ping.Success);
        int atBranch = ping.Events.ToList().FindIndex(e => e.Protocol == ProtocolType.Icmp && e.AtDevice == "Branch-Router");
        Assert.True(atBranch >= 0);
        var outgoing = OsiAnalyzer.NextTransmission(ping.Events, atBranch);
        Assert.Equal(ProtocolType.Icmp, outgoing?.Protocol);
        Assert.Equal(ping.Events[atBranch].Frame!.Ip!.Ttl - 1, outgoing!.Frame!.Ip!.Ttl);
    }

    [Fact]
    public void Planner_SeparatesOverlappingCidrsFromDuplicates()
    {
        var p = LabSeedFactory.Lab01();
        p.FindDevice("PC3")!.SetIp("FastEthernet0", "192.168.1.150", "255.255.255.128");
        var overlap = Assert.Single(IpPlanner.Analyze(p).Conflicts);
        Assert.True(overlap.IsOverlap);
        Assert.Empty(IpPlanner.ResolveDuplicates(p, []));
    }

    [Fact]
    public void Planner_PreservesGatewaysAndPendingAssignments()
    {
        var p = LabSeedFactory.Lab01();
        var pc = p.FindDevice("PC2")!;
        var nic = pc.SetIp("FastEthernet0", "192.168.1.10", "255.255.255.0", "192.168.1.1");
        var pc3 = p.FindDevice("PC3")!;
        var other = new IpAssignment(pc3, pc3.Interfaces[0], "192.168.1.2", "255.255.255.0", null);
        var fix = Assert.Single(IpPlanner.ResolveDuplicates(p, [other]));
        Assert.Equal("192.168.1.3", fix.Ip);
        Assert.Equal("192.168.1.10", nic.IpAddress);
        IpPlanner.Apply([fix, other]);
        Assert.Empty(IpPlanner.Analyze(p).Conflicts);
        Assert.Equal("192.168.1.1", nic.DefaultGateway);
    }

    [Fact]
    public void PortSpeed_SurvivesNvramReloadAndSupportsAuto()
    {
        var p = LabSeedFactory.Lab02();
        var router = p.FindDevice("R1")!;
        var session = new TerminalSession(router, p, new SimulationEngine(p));
        var port = router.FindInterface("GigabitEthernet0/0")!;
        foreach (var command in new[] { "enable", "conf t", "int g0/0", "speed 100", "end", "write", "reload" })
            session.Execute(command);
        Assert.Equal(100, port.BandwidthMbps);
        Assert.Contains(" speed 100", ConfigRenderer.RunningConfig(router, p));
        session.Execute("conf t");
        session.Execute("int g0/0");
        Assert.True(session.Execute("speed auto").Changed);
        Assert.Equal(1000, port.BandwidthMbps);
        Assert.DoesNotContain(" speed ", ConfigRenderer.RunningConfig(router, p));
    }
}
