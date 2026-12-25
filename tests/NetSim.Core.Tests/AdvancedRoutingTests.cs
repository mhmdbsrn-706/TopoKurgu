using NetSim.Core.Cli;
using NetSim.Core.Enums;
using NetSim.Core.Models;
using NetSim.Core.Simulation;
using NetSim.Data.Serialization;

namespace NetSim.Core.Tests;

public class AdvancedRoutingTests
{
    [Fact]
    public void RipPassiveReceivesButDoesNotAdvertiseAndSummaryCrossesBoundary()
    {
        var p = ExtendedLabTests.SolveRouting(false);
        var e = new SimulationEngine(p);
        var a = p.FindDevice("R1")!;
        var b = p.FindDevice("R2")!;
        LabScenarioTests.Cli(p, "R2", "en", "conf t", "router rip", "passive-interface default", "end");
        Assert.Empty(e.GetDynamicRoutes(a));
        Assert.Single(e.GetDynamicRoutes(b));
        LabScenarioTests.Cli(p, "R2", "en", "conf t", "router rip", "no passive-interface s0/0/0", "auto-summary", "end", "wr", "reload");
        var summary = Assert.Single(e.GetDynamicRoutes(a));
        Assert.Equal(0xff000000u, summary.Mask);
        Assert.Equal(0x0a000000u, summary.Network);
        Assert.True(b.Rip!.Passive(b.FindInterface("GigabitEthernet0/0")!));
        LabScenarioTests.Cli(p, "R2", "en", "conf t", "router rip", "no auto-summary", "end");
        Assert.Equal(0xffffff00u, Assert.Single(e.GetDynamicRoutes(a)).Mask);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DefaultAdvertisementFollowsActiveExit(bool ospf)
    {
        var p = ExtendedLabTests.SolveRouting(ospf);
        var e = new SimulationEngine(p);
        var a = p.FindDevice("R1")!;
        string command = ospf ? "router ospf 1" : "router rip";
        bool Default() => e.GetDynamicRoutes(a).Any(r => r.Mask == 0);
        LabScenarioTests.Cli(p, "R2", "en", "conf t", command, "default-information originate", "end");
        Assert.False(Default());
        LabScenarioTests.Cli(p, "R2", "en", "conf t", "ip route 0.0.0.0 0.0.0.0 g0/0", "end", "wr", "reload");
        Assert.True(Default());
        Assert.Contains("Gateway of last resort is 172.16.0.2", new TerminalSession(a, p, e).Execute("show ip route").Output);
        LabScenarioTests.Cli(p, "R2", "en", "conf t", "int g0/0", "shutdown", "end");
        Assert.False(Default());
        if (ospf)
        {
            LabScenarioTests.Cli(p, "R2", "en", "conf t", command, "default-information originate always", "end");
            Assert.True(Default());
        }
        LabScenarioTests.Cli(p, "R2", "en", "conf t", command, "no default-information originate", "end");
        Assert.False(Default());
    }

    [Fact]
    public void OspfRouterIdsCostsAndPassiveAreEffectiveAfterReload()
    {
        var p = ExtendedLabTests.SolveRouting(true);
        LabScenarioTests.Cli(p, "R1", "en", "conf t", "router ospf 7", "router-id 1.1.1.1", "auto-cost reference-bandwidth 1000",
            "passive-interface g0/0", "end", "wr", "reload");
        p = NsimJsonSerializer.Deserialize(NsimJsonSerializer.Serialize(p));
        var a = p.FindDevice("R1")!;
        var e = new SimulationEngine(p);
        Assert.Equal(501, Assert.Single(e.GetDynamicRoutes(a)).Metric);
        LabScenarioTests.Cli(p, "R1", "en", "conf t", "int s0/0/0", "ip ospf cost 12", "end", "wr", "reload");
        Assert.Equal(13, Assert.Single(e.GetDynamicRoutes(a)).Metric);
        LabScenarioTests.Cli(p, "R2", "en", "conf t", "router ospf 2", "router-id 1.1.1.1", "end");
        Assert.Empty(e.GetDynamicRoutes(a));
        LabScenarioTests.Cli(p, "R2", "en", "conf t", "router ospf 2", "router-id 2.2.2.2", "end");
        Assert.True(e.Ping(p.FindDevice("PC1")!, 0x0a0a020a).Success);
        LabScenarioTests.Cli(p, "R2", "en", "conf t", "router ospf 2", "passive-interface s0/0/0", "end");
        Assert.Empty(e.GetDynamicRoutes(a));
        Assert.Empty(e.GetDynamicRoutes(p.FindDevice("R2")!));
    }

    [Fact]
    public void FourRouterPathUsesBothAreaBordersAndLosesNeighborAfterCut()
    {
        var p = new Project();
        var nodes = Enumerable.Range(1, 4).Select(i => NetSim.Core.Assessment.LabSeedFactory.Add(p, DeviceType.Router, i * 180, 100)).ToArray();
        const string left = "GigabitEthernet0/0", right = "GigabitEthernet0/1", mask = "255.255.255.0";
        int[] areas = [1, 1, 0, 2, 2];
        for (int i = 0; i < nodes.Length; i++)
        {
            var d = nodes[i];
            d.SetIp(left, $"10.1.{i}.2", mask);
            d.SetIp(right, $"10.1.{i + 1}.1", mask);
            if (i != 0) NetSim.Core.Assessment.LabSeedFactory.Wire(p, nodes[i - 1], right, d, left, CableType.CopperCrossOver);
            LabScenarioTests.Cli(p, d.Hostname, "en", "conf t", "router ospf 1", $"router-id 1.1.1.{i+1}",
                $"network 10.1.{i}.0 0.0.0.255 area {areas[i]}", $"network 10.1.{i+1}.0 0.0.0.255 area {areas[i+1]}", "end");
        }
        var a = NetSim.Core.Assessment.LabSeedFactory.Add(p, DeviceType.Pc, 100, 300);
        var b = NetSim.Core.Assessment.LabSeedFactory.Add(p, DeviceType.Pc, 700, 300);
        a.SetIp("FastEthernet0", "10.1.0.10", mask, "10.1.0.2");
        b.SetIp("FastEthernet0", "10.1.4.10", mask, "10.1.4.1");
        NetSim.Core.Assessment.LabSeedFactory.Wire(p, a, "FastEthernet0", nodes[0], left, CableType.CopperCrossOver);
        NetSim.Core.Assessment.LabSeedFactory.Wire(p, b, "FastEthernet0", nodes[3], right, CableType.CopperCrossOver);
        var e = new SimulationEngine(p);
        var cli = new TerminalSession(nodes[1], p, e);
        Assert.Contains("1.1.1.3", cli.Execute("show ip ospf neighbor").Output);
        Assert.True(e.Ping(a, 0x0a01040a).Success);
        Assert.True(e.Ping(b, 0x0a01000a).Success);
        Assert.Contains(e.GetDynamicRoutes(nodes[0]), r => r.InterArea && r.Network == 0x0a010400 && r.Metric == 4);
        nodes[2].FindInterface(left)!.AdminUp = false;
        Assert.DoesNotContain("1.1.1.3", cli.Execute("show ip ospf neighbor").Output);
        Assert.False(e.Ping(a, 0x0a01040a).Success);
    }

    [Fact]
    public void TwoBorderRoutersConnectAreasOnlyAcrossBackbone()
    {
        var p = ExtendedLabTests.SolveRouting(true);
        var e = new SimulationEngine(p);
        foreach (int i in new[] { 1, 2 })
            LabScenarioTests.Cli(p, $"R{i}", "en", "conf t", $"router ospf {i}", $"network 10.10.{i}.0 0.0.0.255 area {i}", "end", "wr", "reload");
        Assert.True(e.Ping(p.FindDevice("PC1")!, 0x0a0a020a).Success);
        var a = p.FindDevice("R1")!;
        Assert.True(Assert.Single(e.GetDynamicRoutes(a)).InterArea);
        Assert.Contains("O IA 10.10.2.0/24", new TerminalSession(a, p, e).Execute("show ip route").Output);
        foreach (int i in new[] { 1, 2 })
            LabScenarioTests.Cli(p, $"R{i}", "en", "conf t", $"router ospf {i}", "network 172.16.0.0 0.0.0.3 area 3", "end");
        Assert.Empty(e.GetDynamicRoutes(a));
        Assert.False(e.Ping(p.FindDevice("PC1")!, 0x0a0a020a).Success);
    }
}
