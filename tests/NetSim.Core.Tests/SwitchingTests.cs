using NetSim.Core.Cli;
using NetSim.Core.Enums;
using NetSim.Core.Models;
using NetSim.Core.Simulation;
using NetSim.Data.Serialization;
using static NetSim.Core.Assessment.LabSeedFactory;

namespace NetSim.Core.Tests;

public class SwitchingTests
{
    private static Project Routed()
    {
        var p = new Project();
        var sw = Add(p, DeviceType.SwitchL3, 350, 100);
        foreach (int n in new[] { 1, 2 })
        {
            var pc = Add(p, DeviceType.Pc, n * 200, 280);
            pc.SetIp("FastEthernet0", $"10.0.{n}.10", "255.255.255.0", $"10.0.{n}.1");
            Wire(p, pc, "FastEthernet0", sw, $"GigabitEthernet1/0/{n}", CableType.CopperStraightThrough);
            LabScenarioTests.Cli(p, sw.Hostname, "en", "conf t", $"int g1/0/{n}", $"switchport access vlan {n * 10}",
                "exit", $"interface vlan {n * 10}", $"ip address 10.0.{n}.1 255.255.255.0", "no shut", "end");
        }
        return p;
    }

    [Fact]
    public void SviRoutingNeedsEnabledRoutingAndActiveMembers()
    {
        var p = Routed();
        var sw = p.Devices[0];
        var engine = new SimulationEngine(p);
        var a = p.FindDevice("PC1")!;
        var b = p.FindDevice("PC2")!;
        Assert.False(engine.Ping(a, 0x0a00020a).Success);
        LabScenarioTests.Cli(p, sw.Hostname, "en", "conf t", "ip routing", "end");
        var result = engine.Ping(a, 0x0a00020a);
        Assert.True(result.Success, result.Message);
        Assert.Equal(63, result.ReplyTtl);
        Assert.True(engine.Ping(b, 0x0a00010a).Success);
        var svi = sw.FindInterface("Vlan20")!;
        svi.AdminUp = false;
        Assert.False(engine.Ping(a, 0x0a00020a).Success);
        svi.AdminUp = true;
        sw.Interfaces[1].AdminUp = false;
        Assert.False(engine.IsInterfaceUp(sw, svi));
        sw.Interfaces[1].AdminUp = true;
        LabScenarioTests.Cli(p, sw.Hostname, "en", "conf t", "no ip routing", "end");
        Assert.False(engine.Ping(a, 0x0a00020a).Success);
    }

    [Fact]
    public void SviIpv6AndNvramSurviveReloadAndFile()
    {
        var p = Routed();
        var sw = p.Devices[0];
        foreach (int n in new[] { 1, 2 })
        {
            Assert.Null(Ipv6.Configure(sw.FindInterface($"Vlan{n * 10}")!, $"2001:db8:{n}::1/64"));
            Assert.Null(Ipv6.Configure(p.FindDevice($"PC{n}")!.Interfaces[0], $"2001:db8:{n}::10/64", $"2001:db8:{n}::1"));
        }
        LabScenarioTests.Cli(p, sw.Hostname, "en", "conf t", "ip routing", "end", "write", "reload");
        Assert.Contains("interface Vlan10", ConfigRenderer.RunningConfig(sw, p));
        var copy = NsimJsonSerializer.Deserialize(NsimJsonSerializer.Serialize(p));
        var e = new SimulationEngine(copy);
        Assert.True(e.Ping(copy.FindDevice("PC1")!, 0x0a00020a).Success);
        Assert.True(e.Ping6(copy.FindDevice("PC2")!, "2001:db8:1::10").Success);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AdjacencyFollowsVlanAndTrunk(bool ospf)
    {
        var p = new Project();
        var switches = new[] { Add(p, DeviceType.SwitchL2, 0, 0), Add(p, DeviceType.SwitchL2, 0, 0) };
        foreach (int n in new[] { 1, 2 })
        {
            var sw = switches[n - 1];
            var router = Add(p, DeviceType.Router, 0, 0);
            var pc = Add(p, DeviceType.Pc, 0, 0);
            router.SetIp("GigabitEthernet0/0", $"172.16.0.{n}", "255.255.255.252");
            router.SetIp("GigabitEthernet0/1", $"10.0.{n}.1", "255.255.255.0");
            pc.SetIp("FastEthernet0", $"10.0.{n}.2", "255.255.255.0", $"10.0.{n}.1");
            Wire(p, pc, "FastEthernet0", router, "GigabitEthernet0/1", CableType.CopperCrossOver);
            Wire(p, router, "GigabitEthernet0/0", sw, "FastEthernet0/1", CableType.CopperStraightThrough);
            sw.Interfaces[0].AccessVlanId = 10;
            sw.Interfaces[1].PortMode = SwitchPortMode.Trunk;
            if (ospf) router.Ospf = new() { Networks = ["0.0.0.0 255.255.255.255 area 0"] };
            else router.Rip = new() { Networks = ["10.0.0.0", "172.16.0.0"] };
        }
        var e = new SimulationEngine(p);
        var source = p.FindDevice("R1")!;
        Assert.Empty(e.GetDynamicRoutes(source));
        Wire(p, switches[0], "FastEthernet0/2", switches[1], "FastEthernet0/2", CableType.CopperCrossOver);
        Assert.Single(e.GetDynamicRoutes(source));
        Assert.True(e.Ping(p.FindDevice("PC1")!, 0x0a000202).Success);
        switches[1].Interfaces[1].TrunkAllowedVlans = [20];
        Assert.Empty(e.GetDynamicRoutes(source));
        switches[1].Interfaces[1].TrunkAllowedVlans = [10];
        switches[1].Interfaces[0].AccessVlanId = 20;
        Assert.Empty(e.GetDynamicRoutes(source));
        switches[1].Interfaces[0].AccessVlanId = 10;
        Assert.Single(e.GetDynamicRoutes(source));
    }

    [Fact]
    public void RingBlocksOnePortAndUsesBackupAfterFailure()
    {
        var p = new Project();
        var sw = Enumerable.Range(0, 3).Select(i => Add(p, DeviceType.SwitchL2, i * 100, 100)).ToArray();
        for (int i = 0; i < sw.Length; i++)
            Wire(p, sw[i], "FastEthernet0/1", sw[(i + 1) % 3], "FastEthernet0/2", CableType.CopperCrossOver);
        var engine = new SimulationEngine(p);
        var blocked = Assert.Single(sw.SelectMany(d => engine.SpanningTree(d, 1)
            .Where(t => t.State == "Blocking").Select(t => (Device: d, Port: d.FindInterface(t.Port)!))));
        var cli = new TerminalSession(blocked.Device, p, engine);
        Assert.Contains("Alternate", cli.Execute("show spanning-tree vlan 1").Output);
        var standby = p.FindLink(blocked.Port.InterfaceId)!;
        for (int i = 0; i < 3; i++)
        {
            var host = Add(p, DeviceType.Pc, 0, 0);
            host.SetIp("FastEthernet0", $"10.1.1.{i+1}", "255.255.255.0");
            Wire(p, sw[i], "FastEthernet0/3", host, "FastEthernet0", CableType.CopperStraightThrough);
        }
        void Verify()
        {
            foreach (int i in new[] { 1, 2, 3 })
                foreach (int j in new[] { 1, 2, 3 }.Where(j => j != i))
                    Assert.True(engine.Ping(p.FindDevice($"PC{i}")!, (uint)(0x0a010100 + j)).Success);
        }
        Verify();
        p.Links.Remove(p.Links.First(l => l != standby));
        Assert.DoesNotContain(sw.SelectMany(d => engine.SpanningTree(d, 1)), port => port.State == "Blocking");
        Verify();
    }
}
