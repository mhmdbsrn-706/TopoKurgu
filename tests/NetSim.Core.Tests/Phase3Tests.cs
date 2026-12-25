using NetSim.Core.Enums;
using NetSim.Core.Simulation;
using NetSim.Core.Validation;
using static NetSim.Core.Assessment.LabSeedFactory;

namespace NetSim.Core.Tests;

public class SimulationPlaybackTests
{
    private static readonly ProtocolType[] All = [ProtocolType.Arp, ProtocolType.Icmp];

    // LAB-01 (kablo düzeltilmiş) PC1 → PC2: ARP req (SW1) → flood 3 port → ARP reply (SW1) → PC1 → ICMP 4 sekme
    private static IReadOnlyList<SimulationEvent> Lab01PingEvents()
    {
        var p = Lab01();
        p.Links.First(l => l.CableType == CableType.CopperCrossOver).CableType = CableType.CopperStraightThrough;
        IpMath.TryParseIpv4("192.168.1.11", out var dst);
        var r = new SimulationEngine(p).Ping(p.FindDevice("PC1")!, dst);
        Assert.True(r.Success, r.Message);
        return r.Events;
    }

    [Fact]
    public void Steps_GroupEventsByTime_FloodIsOneStep()
    {
        var play = new SimulationPlayback(Lab01PingEvents(), All);
        Assert.Equal(8, play.StepCount);
        Assert.Equal(-1, play.Step);
        Assert.Empty(play.CurrentEvents);

        play.Forward();
        var first = Assert.Single(play.CurrentEvents);
        Assert.Equal(("SW1", "PC1", ProtocolType.Arp), (first.AtDevice, first.FromDevice, first.Protocol));

        play.Forward();
        Assert.Equal(["PC2", "PC3", "SRV1"], play.CurrentEvents.Select(e => e.AtDevice).Order());
        Assert.Equal(4, play.Played.Count);
    }

    [Fact]
    public void ForwardBack_StopAtEnds()
    {
        var play = new SimulationPlayback(Lab01PingEvents(), All);
        Assert.False(play.Back());
        while (play.Forward()) { }
        Assert.True(play.IsFinished);
        Assert.Equal(ProtocolType.Icmp, Assert.Single(play.CurrentEvents).Protocol);
        Assert.Equal("PC1", play.CurrentEvents[0].AtDevice); // echo reply kaynağa döndü
        Assert.True(play.Back());
        Assert.Equal(6, play.Step);
    }

    [Fact]
    public void Filter_HidesArpAndKeepsTimePosition()
    {
        var play = new SimulationPlayback(Lab01PingEvents(), All);
        for (int i = 0; i < 6; i++) play.Forward(); // Step 5 = ICMP request PC2'ye vardı
        Assert.Equal("PC2", Assert.Single(play.CurrentEvents).AtDevice);

        play.SetFilter([ProtocolType.Icmp]);
        Assert.Equal(4, play.StepCount);
        Assert.Equal(1, play.Step);
        Assert.Equal("PC2", Assert.Single(play.CurrentEvents).AtDevice);
        Assert.All(play.Played, e => Assert.Equal(ProtocolType.Icmp, e.Protocol));

        play.SetFilter([]);
        Assert.Equal(0, play.StepCount);
        Assert.True(play.IsFinished);
    }
}
