using NetSim.Core.Assessment;
using NetSim.Core.Cli;
using NetSim.Core.Enums;
using NetSim.Core.Simulation;
using NetSim.Data.Serialization;

namespace NetSim.Core.Tests;

public class TcpTests
{
    private static TcpFlag[] Flags(ServiceResult r) =>
        r.Events.Select(e => e.Frame?.Ip?.App ?? e.Frame?.Ip6?.App).OfType<TcpProbe>().Select(t => t.Flag).Distinct().ToArray();

    [Fact]
    public void LegacyDatabaseGetsItsListenerButAnExplicitlyClosedOneStaysClosed()
    {
        var p = LabScenarioTests.Lab05Solved();
        p.FindDevice("SRV-DB")!.Services!.TcpListeners.Clear();
        var json = NsimJsonSerializer.Serialize(p);
        Assert.Empty(NsimJsonSerializer.Deserialize(json).FindDevice("SRV-DB")!.Services!.TcpListeners);
        var legacy = json.Replace("\"TcpListeners\": [],", "");
        var loaded = NsimJsonSerializer.Deserialize(legacy);
        Assert.Contains(1433, loaded.FindDevice("SRV-DB")!.Services!.TcpListeners);
    }

    [Fact]
    public void ClosedPortSendsResetAndAclDoesNot()
    {
        var p = LabScenarioTests.Lab05Solved();
        var e = new SimulationEngine(p);
        var client = p.FindDevice("PC-HQ")!;
        const uint db = 0xac140a14;
        var blocked = e.TcpConnect(p.FindDevice("PC-BR")!, db, 1433);
        Assert.False(blocked.Success);
        Assert.Contains("DMZ-IN", e.LastDropReason);
        Assert.Equal([TcpFlag.Syn], Flags(blocked));
        p.FindDevice("SRV-DB")!.Services!.TcpListeners.Clear();
        var closed = e.TcpConnect(client, db, 1433);
        Assert.False(closed.Success);
        Assert.Null(e.LastDropReason);
        Assert.Equal([TcpFlag.Syn, TcpFlag.Rst], Flags(closed));
        Assert.Contains("Connection refused", new HostCommandSession(client, e).Execute("telnet 172.20.10.20 1433").Output);
    }

    [Fact]
    public void CustomListenerSurvivesFileAndUnlistedPortsReject()
    {
        var p = ServicesTests.Lab03Solved();
        p.FindDevice("SRV-WEB")!.Services!.TcpListeners.Add(8080);
        p = NsimJsonSerializer.Deserialize(NsimJsonSerializer.Serialize(p));
        var e = new SimulationEngine(p);
        var client = p.FindDevice("PC1")!;
        Assert.True(e.RenewDhcp(client).Success);
        var open = e.TcpConnect(client, 0xc0a81414, 8080);
        Assert.True(open.Success, open.Message);
        Assert.Equal([TcpFlag.Syn, TcpFlag.SynAck, TcpFlag.Ack], Flags(open));
        Assert.Contains("RST", e.TcpConnect(client, 0xc0a81414, 8081).Message);
        Assert.Empty(e.TcpConnect(client, 0xc0a81414, 65536).Events);
    }

    [Theory]
    [InlineData("http://[2001:db8:30::10]/")]
    [InlineData("http://portal.lab/")]
    public void HttpWaitsForAck(string url)
    {
        var p = ServiceExample.Build();
        var e = new SimulationEngine(p);
        var client = p.FindDevice("HQ-PC-01")!;
        var result = e.Browse(client, url);
        Assert.True(result.Success, result.Message);
        Assert.Equal([TcpFlag.Syn, TcpFlag.SynAck, TcpFlag.Ack], Flags(result));
        var events = result.Events.ToList();
        Assert.True(events.FindLastIndex(x => x.Protocol == ProtocolType.Tcp) < events.FindIndex(x => x.Protocol == ProtocolType.Http));
    }

    [Fact]
    public void UdpBypassesHandshakeAndFtpUsesItsActualSourcePort()
    {
        var p = ServiceExample.Build();
        var e = new SimulationEngine(p);
        var client = p.FindDevice("HQ-PC-01")!;
        Assert.Empty(Flags(e.Resolve6(client, "servis.lab")));
        var result = e.Request(client, "servis.lab", new(ProtocolType.Ftp, "GET", "demo", "netsim", "ornek.txt"));
        Assert.True(result.Success);
        Assert.Equal([TcpFlag.Syn, TcpFlag.SynAck, TcpFlag.Ack], Flags(result));
        Assert.All(result.Events.Select(x => x.Frame?.Ip?.App).OfType<TcpProbe>(), t => Assert.Equal(1030, t.ClientPort));
    }
}
