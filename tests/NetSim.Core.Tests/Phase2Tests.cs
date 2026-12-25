using NetSim.Core.Cli;
using NetSim.Core.Enums;
using NetSim.Core.Models;
using NetSim.Core.Simulation;
using NetSim.Core.Validation;
using static NetSim.Core.Assessment.LabSeedFactory;

namespace NetSim.Core.Tests;

public class ConfigRendererTests
{
    [Fact]
    public void RouterConfig_RendersInterfacesRoutesAndNvramState()
    {
        var p = Lab02();
        var r1 = p.FindDevice("R1")!;
        r1.FindInterface("Serial0/0/0")!.ClockRate = 64000;
        r1.StaticRoutes.Add(new RouteEntry { NetworkIp = "10.10.2.0", SubnetMask = "255.255.255.0", NextHopIp = "172.16.0.2" });

        var cfg = ConfigRenderer.RunningConfig(r1, p);
        Assert.Contains("hostname R1", cfg);
        Assert.Contains(" ip address 172.16.0.1 255.255.255.252", cfg);
        Assert.Contains(" clock rate 64000", cfg);
        Assert.Contains(" shutdown", cfg); // Serial seed'de kapalı
        Assert.Contains("ip route 10.10.2.0 255.255.255.0 172.16.0.2", cfg);
        Assert.DoesNotContain("Console", cfg);

        Assert.True(ConfigRenderer.IsNvramDirty(r1, p));
        r1.StartupConfigText = cfg;
        Assert.False(ConfigRenderer.IsNvramDirty(r1, p));
    }

    [Fact]
    public void SwitchTrunk_RendersWithPrompts()
    {
        var p = new Project();
        var sw = Add(p, DeviceType.SwitchL2, 0, 0);
        var port = sw.FindInterface("GigabitEthernet0/1")!;
        port.PortMode = SwitchPortMode.Trunk;
        port.NativeVlanId = 99;
        port.TrunkAllowedVlans = [10, 20, 99];

        var lines = ConfigRenderer.WithPrompts(sw.Hostname, ConfigRenderer.InterfaceBlock(sw, port)).ToList();
        Assert.Equal(
        [
            "SW1(config)#interface GigabitEthernet0/1",
            "SW1(config-if)#switchport mode trunk",
            "SW1(config-if)#switchport trunk native vlan 99",
            "SW1(config-if)#switchport trunk allowed vlan 10,20,99",
            "SW1(config-if)#no shutdown",
        ], lines);
    }
}

public class IpPlannerTests
{
    private static Project RoasWithoutHostIps(out Device a, out Device b)
    {
        var p = new Project();
        var r1 = Add(p, DeviceType.Router, 0, 0);
        var sw = Add(p, DeviceType.SwitchL2, 0, 0);
        a = Add(p, DeviceType.Pc, 0, 0);
        b = Add(p, DeviceType.Pc, 0, 0);
        r1.AddSubinterface("GigabitEthernet0/0", 10, "10.20.10.1", "255.255.255.0");
        r1.AddSubinterface("GigabitEthernet0/0", 20, "10.20.20.1", "255.255.255.0");
        Wire(p, sw, "GigabitEthernet0/1", r1, "GigabitEthernet0/0", CableType.CopperStraightThrough);
        Wire(p, a, "FastEthernet0", sw, "FastEthernet0/1", CableType.CopperStraightThrough);
        Wire(p, b, "FastEthernet0", sw, "FastEthernet0/2", CableType.CopperStraightThrough);
        sw.FindInterface("GigabitEthernet0/1")!.PortMode = SwitchPortMode.Trunk;
        sw.FindInterface("FastEthernet0/1")!.AccessVlanId = 10;
        sw.FindInterface("FastEthernet0/2")!.AccessVlanId = 20;
        return p;
    }

    [Fact]
    public void AutoAssign_UsesGatewayOfOwnVlan_ThenPingWorks()
    {
        var p = RoasWithoutHostIps(out var a, out var b);
        var plan = IpPlanner.AutoAssign(p);
        Assert.Equal(2, plan.Count);
        Assert.Contains(plan, x => x.Device == a && x.Ip == "10.20.10.2" && x.Gateway == "10.20.10.1");
        Assert.Contains(plan, x => x.Device == b && x.Ip == "10.20.20.2" && x.Gateway == "10.20.20.1");
        Assert.Null(a.FindInterface("FastEthernet0")!.IpAddress); // öneri modeli değiştirmez

        IpPlanner.Apply(plan);
        IpMath.TryParseIpv4("10.20.20.2", out var dst);
        Assert.True(new SimulationEngine(p).Ping(a, dst).Success);
    }

    [Fact]
    public void Analyze_ReportsSubnetsAndConflictWithSuggestion()
    {
        var p = Lab02();
        p.FindDevice("PC2")!.SetIp("FastEthernet0", "10.10.1.10", "255.255.255.0", "10.10.1.1"); // PC1 ile aynı
        var report = IpPlanner.Analyze(p);

        var conflict = Assert.Single(report.Conflicts);
        Assert.Equal("10.10.1.10", conflict.Ip);
        Assert.Contains("10.10.1.2", conflict.Suggestion);

        var lan = report.Subnets.Single(s => s.Network == "10.10.1.0");
        Assert.Equal(24, lan.Prefix);
        Assert.Equal("10.10.1.1", lan.Gateway);
        Assert.Equal(254, lan.Capacity);
        Assert.Contains(report.Subnets, s => s.Network == "172.16.0.0" && s.Capacity == 2);
    }

    [Theory]
    [InlineData("10.0.0.5", "255.255.255.0", null)]
    [InlineData("10.0.0.0", "255.255.255.0", "Network ID")]
    [InlineData("10.0.0.5", "255.0.255.0", "kesintisiz")]
    [InlineData("10.10.1.9", "255.255.255.0", "çakışıyor")] // R1 Gi0/0 alt ağıyla aynı
    public void CheckInterfaceIp(string ip, string mask, string? errorPart)
    {
        var r1 = Lab02().FindDevice("R1")!;
        var error = TopologyValidator.CheckInterfaceIp(r1, r1.FindInterface("GigabitEthernet0/1")!, ip, mask);
        if (errorPart is null) Assert.Null(error); else Assert.Contains(errorPart, error);
    }

    [Fact]
    public void VlanListParsing()
    {
        Assert.True(TopologyValidator.TryParseVlanList("20, 10,10", out var v));
        Assert.Equal([10, 20], v);
        Assert.False(TopologyValidator.TryParseVlanList("10,5000", out _));
    }
}
