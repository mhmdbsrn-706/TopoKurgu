using NetSim.Core.Assessment;
using NetSim.Core.Enums;
using NetSim.Core.Models;
using NetSim.Core.Simulation;
using NetSim.Core.Validation;
using NetSim.Data.Serialization;
using static NetSim.Core.Assessment.LabSeedFactory;

namespace NetSim.Core.Tests;

public class IpMathTests
{
    [Theory]
    [InlineData("255.255.255.0", true)]
    [InlineData("255.255.0.255", false)]
    [InlineData("255.255.255.252", true)]
    public void ContiguousMask(string mask, bool expected)
    {
        Assert.True(IpMath.TryParseIpv4(mask, out var m));
        Assert.Equal(expected, IpMath.IsContiguousMask(m));
    }

    [Theory]
    [InlineData("256.1.1.1")]
    [InlineData("1.2.3")]
    [InlineData(" +1.2.3.4")]
    [InlineData("")]
    public void RejectsInvalidIp(string text) => Assert.False(IpMath.TryParseIpv4(text, out _));

    [Theory]
    [InlineData("192.168.1.0", "255.255.255.0", false)]   // network
    [InlineData("192.168.1.255", "255.255.255.0", false)] // broadcast
    [InlineData("127.0.0.1", "255.0.0.0", false)]         // rezerve
    [InlineData("192.168.1.10", "255.255.255.0", true)]
    [InlineData("10.0.0.0", "255.255.255.254", true)]     // /31 istisnası
    public void UsableHost(string ip, string mask, bool expected)
    {
        IpMath.TryParseIpv4(ip, out var i);
        IpMath.TryParseIpv4(mask, out var m);
        Assert.Equal(expected, IpMath.IsUsableHostIp(i, m));
    }

    [Fact]
    public void Overlap()
    {
        IpMath.TryParseIpv4("10.0.0.0", out var a);
        IpMath.TryParseIpv4("10.0.1.0", out var b);
        Assert.True(IpMath.SubnetsOverlap(a, 0xFFFF0000, b, 0xFFFFFF00));
        Assert.False(IpMath.SubnetsOverlap(a, 0xFFFFFF00, b, 0xFFFFFF00));
    }
}

public class SimulationTests
{
    private static uint Ip(string s) { IpMath.TryParseIpv4(s, out var ip); return ip; }

    private static Project Lab02Solved()
    {
        var p = Lab02();
        var r1 = p.FindDevice("R1")!;
        var r2 = p.FindDevice("R2")!;
        var se = r1.FindInterface("Serial0/0/0")!;
        se.AdminUp = true;
        se.ClockRate = 64000;
        r1.StaticRoutes.Add(new RouteEntry { NetworkIp = "10.10.2.0", SubnetMask = "255.255.255.0", NextHopIp = "172.16.0.2" });
        r2.StaticRoutes.Add(new RouteEntry { NetworkIp = "10.10.1.0", SubnetMask = "255.255.255.0", NextHopIp = "172.16.0.1" });
        return p;
    }

    [Fact]
    public void Lab01_WrongCableFails_ThenFixedCableSucceeds()
    {
        var p = Lab01();
        var engine = new SimulationEngine(p);
        var pc1 = p.FindDevice("PC1")!;
        var pc2 = p.FindDevice("PC2")!;

        Assert.False(engine.Ping(pc1, Ip("192.168.1.11")).Success);

        p.FindLink(pc2.FindInterface("FastEthernet0")!.InterfaceId)!.CableType = CableType.CopperStraightThrough;
        var r = engine.Ping(pc1, Ip("192.168.1.11"));
        Assert.True(r.Success, r.Message);
        Assert.Equal(64, r.ReplyTtl);
        Assert.Contains(r.Events, e => e.Protocol == ProtocolType.Arp);

        // ARP önbelleği dolu: ikinci ping ARP üretmez
        Assert.DoesNotContain(engine.Ping(pc1, Ip("192.168.1.11")).Events, e => e.Protocol == ProtocolType.Arp);
    }

    [Fact]
    public void Lab02_UnsolvedSerialDown_Fails()
    {
        var p = Lab02();
        var r = new SimulationEngine(p).Ping(p.FindDevice("PC1")!, Ip("10.10.2.10"));
        Assert.False(r.Success);
    }

    [Fact]
    public void Lab02_Solved_PingTtl62_AndTraceroute()
    {
        var p = Lab02Solved();
        var engine = new SimulationEngine(p);
        var pc1 = p.FindDevice("PC1")!;

        var r = engine.Ping(pc1, Ip("10.10.2.10"));
        Assert.True(r.Success, r.Message);
        Assert.Equal(62, r.ReplyTtl);

        var hops = engine.Traceroute(pc1, Ip("10.10.2.10")).Select(h => h.Address).ToList();
        Assert.Equal(["10.10.1.1", "172.16.0.2", "10.10.2.10"], hops);
    }

    [Fact]
    public void Lab02_MissingRoute_RouterReportsUnreachable()
    {
        var p = Lab02Solved();
        p.FindDevice("R1")!.StaticRoutes.Clear();
        var r = new SimulationEngine(p).Ping(p.FindDevice("PC1")!, Ip("10.10.2.10"));
        Assert.False(r.Success);
        Assert.Contains("unreachable", r.Message);
        Assert.Equal(Ip("10.10.1.1"), r.RespondedBy);
    }

    [Fact]
    public void Lab02_MissingReturnRoute_TimesOut()
    {
        var p = Lab02Solved();
        p.FindDevice("R2")!.StaticRoutes.Clear();
        var r = new SimulationEngine(p).Ping(p.FindDevice("PC1")!, Ip("10.10.2.10"));
        Assert.Equal("Request timed out.", r.Message);
    }

    [Fact]
    public void PoweredOffDeviceDropsTraffic()
    {
        var p = Lab02Solved();
        p.FindDevice("R2")!.PowerOn = false;
        Assert.False(new SimulationEngine(p).Ping(p.FindDevice("PC1")!, Ip("10.10.2.10")).Success);
    }

    [Fact]
    public void Vlan_IsolatesAccessPorts()
    {
        var p = new Project();
        var sw = Add(p, DeviceType.SwitchL2, 0, 0);
        var a = Add(p, DeviceType.Pc, 0, 0);
        var b = Add(p, DeviceType.Pc, 0, 0);
        a.SetIp("FastEthernet0", "10.0.0.1", "255.255.255.0");
        b.SetIp("FastEthernet0", "10.0.0.2", "255.255.255.0");
        Wire(p, a, "FastEthernet0", sw, "FastEthernet0/1", CableType.CopperStraightThrough);
        Wire(p, b, "FastEthernet0", sw, "FastEthernet0/2", CableType.CopperStraightThrough);
        sw.FindInterface("FastEthernet0/1")!.AccessVlanId = 10;
        sw.FindInterface("FastEthernet0/2")!.AccessVlanId = 20;
        var engine = new SimulationEngine(p);
        Assert.False(engine.Ping(a, Ip("10.0.0.2")).Success);

        sw.FindInterface("FastEthernet0/2")!.AccessVlanId = 10;
        engine.ResetTables();
        Assert.True(engine.Ping(a, Ip("10.0.0.2")).Success);
    }

    [Fact]
    public void RouterOnAStick_InterVlanPing()
    {
        var p = new Project();
        var r1 = Add(p, DeviceType.Router, 0, 0);
        var sw = Add(p, DeviceType.SwitchL2, 0, 0);
        var a = Add(p, DeviceType.Pc, 0, 0);
        var b = Add(p, DeviceType.Pc, 0, 0);
        r1.AddSubinterface("GigabitEthernet0/0", 10, "10.20.10.1", "255.255.255.0");
        r1.AddSubinterface("GigabitEthernet0/0", 20, "10.20.20.1", "255.255.255.0");
        a.SetIp("FastEthernet0", "10.20.10.5", "255.255.255.0", "10.20.10.1");
        b.SetIp("FastEthernet0", "10.20.20.5", "255.255.255.0", "10.20.20.1");
        Wire(p, sw, "GigabitEthernet0/1", r1, "GigabitEthernet0/0", CableType.CopperStraightThrough);
        Wire(p, a, "FastEthernet0", sw, "FastEthernet0/1", CableType.CopperStraightThrough);
        Wire(p, b, "FastEthernet0", sw, "FastEthernet0/2", CableType.CopperStraightThrough);
        var trunk = sw.FindInterface("GigabitEthernet0/1")!;
        trunk.PortMode = SwitchPortMode.Trunk;
        trunk.NativeVlanId = 99;
        sw.FindInterface("FastEthernet0/1")!.AccessVlanId = 10;
        sw.FindInterface("FastEthernet0/2")!.AccessVlanId = 20;

        var r = new SimulationEngine(p).Ping(a, Ip("10.20.20.5"));
        Assert.True(r.Success, r.Message);
        Assert.Equal(63, r.ReplyTtl);
        Assert.Contains(r.Events, e => e.Info.Contains("VLAN 20"));
    }

    [Fact]
    public void SwitchLoop_TerminatesAndStillDelivers()
    {
        var p = new Project();
        var s1 = Add(p, DeviceType.SwitchL2, 0, 0);
        var s2 = Add(p, DeviceType.SwitchL2, 0, 0);
        var s3 = Add(p, DeviceType.SwitchL2, 0, 0);
        Wire(p, s1, "GigabitEthernet0/1", s2, "GigabitEthernet0/1", CableType.CopperCrossOver);
        Wire(p, s2, "GigabitEthernet0/2", s3, "GigabitEthernet0/1", CableType.CopperCrossOver);
        Wire(p, s3, "GigabitEthernet0/2", s1, "GigabitEthernet0/2", CableType.CopperCrossOver);
        var a = Add(p, DeviceType.Pc, 0, 0);
        var b = Add(p, DeviceType.Pc, 0, 0);
        a.SetIp("FastEthernet0", "10.0.0.1", "255.255.255.0");
        b.SetIp("FastEthernet0", "10.0.0.2", "255.255.255.0");
        Wire(p, a, "FastEthernet0", s1, "FastEthernet0/1", CableType.CopperStraightThrough);
        Wire(p, b, "FastEthernet0", s3, "FastEthernet0/1", CableType.CopperStraightThrough);

        var r = new SimulationEngine(p).Ping(a, Ip("10.0.0.2"));
        Assert.True(r.Success, r.Message);
        Assert.True(r.Events.Count < Limits.MaxEventsPerSimulation);
    }

    [Fact]
    public void SerialWithoutClockRateIsDown()
    {
        var p = Lab02();
        p.FindDevice("R1")!.FindInterface("Serial0/0/0")!.AdminUp = true;
        var link = p.Links.Single(l => l.CableType == CableType.SerialDCE);
        Assert.Equal(LinkState.Down, CableCompatibility.EvaluateLink(p, link));
    }
}

public class ValidationAndDataTests
{
    [Fact]
    public void Validator_FindsConflictAndOffSubnetGateway()
    {
        var p = Lab01();
        p.FindDevice("PC3")!.SetIp("FastEthernet0", "192.168.1.10", "255.255.255.0", "10.0.0.1");
        var issues = TopologyValidator.Validate(p);
        Assert.Contains(issues, i => i.Severity == Severity.Critical && i.Message.Contains("IP çakışması"));
        Assert.Contains(issues, i => i.Message.Contains("Off-Subnet Gateway"));
    }

    [Fact]
    public void Nsim_RoundTripKeepsWorkingTopology()
    {
        var json = NsimJsonSerializer.Serialize(LabSeedFactory.Lab01());
        var p = NsimJsonSerializer.Deserialize(json);
        p.Links.First(l => l.CableType == CableType.CopperCrossOver).CableType = CableType.CopperStraightThrough;
        IpMath.TryParseIpv4("192.168.1.11", out var ip);
        Assert.True(new SimulationEngine(p).Ping(p.FindDevice("PC1")!, ip).Success);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("""{ "SchemaVersion": "2.0" }""")]
    [InlineData("""{ "Links": [ { "SourceInterfaceId": "00000000-0000-0000-0000-000000000001", "TargetInterfaceId": "00000000-0000-0000-0000-000000000002" } ] }""")]
    public void Nsim_RejectsBadFiles(string json) =>
        Assert.Throws<InvalidDataException>(() => NsimJsonSerializer.Deserialize(json));
}
