using NetSim.Core.Assessment;
using NetSim.Core.Cli;
using NetSim.Core.Simulation;
using NetSim.Data.Serialization;

namespace NetSim.Core.Tests;

public class RemoteTerminalTests
{
    [Fact]
    public void DisabledInvalidAndViewerCannotChangeDevice()
    {
        var p = LabSeedFactory.Lab03();
        var r = p.FindDevice("R1")!;
        var terminal = new RemoteTerminal(p, new SimulationEngine(p), p.FindDevice("SRV-CORE")!);
        const string address = "192.168.10.1";
        Assert.Contains("RST", terminal.Connect(address, "lab", "test-only").Output);
        Assert.Null(RemoteTerminal.Configure(r, "lab", "test-only", false));
        Assert.Contains("reddedildi", terminal.Connect(address, "lab", "yanlış").Output);
        Assert.False(terminal.Connected);
        Assert.False(terminal.Execute("enable").Changed);
        var result = terminal.Connect(address, "lab", "test-only");
        Assert.True(terminal.Connected, result.Output);
        Assert.Contains(result.Events!, e => e.Frame?.Ip?.App is TcpProbe { Flag: TcpFlag.Ack, DstPort: 23 });
        Assert.Contains("GigabitEthernet", terminal.Execute("sh ip int br").Output);
        foreach (var cmd in new[] { "en", "enable", "conf t", "do reload", "hostname Other" })
            Assert.Contains("İzleyici", terminal.Execute(cmd).Output);
        Assert.Equal("R1", r.Hostname);
        terminal.Execute("logout");
        Assert.False(terminal.Connected);
        Assert.DoesNotContain("test-only", NsimJsonSerializer.Serialize(p));
        Assert.DoesNotContain("test-only", string.Join(" ", result.Events!.Select(e => e.Info)));
    }

    [Fact]
    public void AdminChangesSurviveReloadAndFileAndRevocationEndsSession()
    {
        var p = LabSeedFactory.Lab03();
        var r = p.FindDevice("R1")!;
        Assert.Null(RemoteTerminal.Configure(r, "admin", "only-demo", true));
        ConfigRenderer.SaveStartup(r, p);
        p = NsimJsonSerializer.Deserialize(NsimJsonSerializer.Serialize(p));
        var term = new RemoteTerminal(p, new SimulationEngine(p), p.FindDevice("SRV-CORE")!);
        term.Connect("192.168.10.1", "admin", "only-demo");
        Assert.True(term.Connected);
        term.Execute("enable");
        term.Execute("conf t");
        Assert.True(term.Execute("hostname Merkez").Changed);
        term.Execute("end");
        term.Execute("wr");
        term.Execute("reload");
        Assert.False(term.Connected);
        term.Connect("192.168.10.1", "admin", "only-demo");
        Assert.True(term.Connected);
        Assert.Equal("Merkez>", term.Prompt);
        p.FindDevice("Merkez")!.RemoteAccount = null;
        Assert.Contains("kesildi", term.Execute("enable").Output);
        Assert.False(term.Connected);
    }

    [Fact]
    public void AccessListOrLinkLossInterruptsActiveSession()
    {
        var p = LabSeedFactory.Lab03();
        var r = p.FindDevice("R1")!;
        RemoteTerminal.Configure(r, "lab", "demo", true);
        var term = new RemoteTerminal(p, new SimulationEngine(p), p.FindDevice("SRV-CORE")!);
        term.Connect("192.168.20.1", "lab", "demo");
        Assert.True(term.Connected);
        LabScenarioTests.Cli(p, "R1", "en", "conf t", "ip access-list extended MANAGEMENT", "deny tcp any any eq 23",
            "permit ip any any", "exit", "int g0/0", "ip access-group MANAGEMENT in", "end");
        Assert.Contains("MANAGEMENT", term.Execute("enable").Output);
        Assert.False(term.Connected);
        Assert.Contains("MANAGEMENT", term.Connect("192.168.10.1", "lab", "demo").Output);
        r.FindInterface("GigabitEthernet0/0")!.AclIn = null;
        term.Connect("192.168.10.1", "lab", "demo");
        Assert.True(term.Connected);
        r.PowerOn = false;
        term.Execute("show ip route");
        Assert.False(term.Connected);
    }
}
