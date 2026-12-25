using NetSim.Core.Assessment;
using NetSim.Core.Cli;
using NetSim.Core.Enums;
using NetSim.Core.Models;
using NetSim.Core.Simulation;
using NetSim.Core.Validation;
using NetSim.Data.Serialization;

namespace NetSim.Core.Tests;

public sealed class ActiveFeatureTests
{
    private readonly Project p = CampusExample.Build();
    private Device Client => p.FindDevice("HQ-PC-01")!;
    private Device Server => p.FindDevice("DNS-Server-01")!;
    private Device Router => p.FindDevice("Core-Router-01")!;
    private ServerServices Services => Server.Services!;
    private const string Host = "172.16.10.20";
    private const string Secret = "lab-only-test";
    private SimulationEngine Engine => new(p);
    private ServiceResult Run(LabRequest q) => Engine.Request(Client, Host, q);

    [Fact]
    public void IPv6_SlaacNeighborDiscoveryAndLinkFailure()
    {
        var e = Engine;
        var nic = Client.Interfaces[0];
        Assert.False(e.AutoConfigure6(Client, nic).Success);
        Assert.Null(e.Configure6(Router, Router.Interfaces[0], "2001:db8:10::1/64", null));
        var result = e.AutoConfigure6(Client, nic);
        Assert.True(result.Success, result.Message);
        Assert.StartsWith("2001:db8:10:", nic.Ipv6Address);
        Assert.Equal("2001:db8:10::1", nic.Ipv6Gateway);
        var ping = e.Ping6(Client, nic.Ipv6Gateway!);
        Assert.True(ping.Success, ping.Message);
        Assert.Contains(ping.Events, x => x.Protocol == ProtocolType.Ndp);
        Assert.Contains(ping.Events, x => x.Protocol == ProtocolType.IcmpV6);
        Assert.Contains("Reply", new HostCommandSession(Client, e).Execute("ping -6 2001:db8:10::1").Output);
        p.FindDevice("HQ-Access-01")!.PowerOn = false;
        Assert.False(e.Ping6(Client, nic.Ipv6Gateway!).Success);
    }

    [Fact]
    public void IPv6_StaticAndDuplicateAndVlanIsolation()
    {
        var other = p.FindDevice("HQ-PC-02")!;
        var e = Engine;
        Assert.NotNull(e.Configure6(Client, Client.Interfaces[0], "1.2.3.4/64", null));
        Assert.NotNull(e.Configure6(Client, Client.Interfaces[0], "2001:db8::1/129", null));
        Assert.NotNull(e.Configure6(Client, Client.Interfaces[0], "2001:db8::1/64", "2001:db8:1::1"));
        Assert.Null(e.Configure6(Client, Client.Interfaces[0], "2001:db8::1/64", null));
        Assert.NotNull(e.Configure6(other, other.Interfaces[0], "2001:db8::1/64", null));
        Assert.Null(e.Configure6(other, other.Interfaces[0], "2001:db8::2/64", null));
        Assert.True(e.Ping6(Client, "2001:db8::2").Success);
        var id = other.Interfaces[0].InterfaceId;
        var peer = p.FindInterfaceOwner(p.FindLink(id)!.PeerOf(id))!.Value.Interface;
        peer.AccessVlanId = 90;
        Assert.False(e.Ping6(Client, "2001:db8::2").Success);
        Ipv6.Clear(other.Interfaces[0]);
        Assert.Null(other.Interfaces[0].Ipv6Address);
    }

    [Fact]
    public void IPv6_SerialRoutesTraceReturnPathAndOsi()
    {
        var e = Engine;
        var branch = p.FindDevice("Branch-Router")!;
        var target = p.FindDevice("Branch-PC-01")!;
        void Set(Device d, string ip, string? gateway = null, string? name = null) =>
            Assert.Null(e.Configure6(d, name == null ? d.Interfaces[0] : d.FindInterface(name)!, ip + "/64", gateway));
        Set(Client, "2001:db8:1::2", "2001:db8:1::1");
        Set(Router, "2001:db8:1::1");
        Set(Router, "2001:db8:2::1", name: "Serial0/0/0");
        Set(branch, "2001:db8:2::2", name: "Serial0/0/0");
        Set(branch, "2001:db8:3::1");
        const string dst = "2001:db8:3::2";
        Set(target, dst, "2001:db8:3::1");
        Assert.False(e.Ping6(Client, dst).Success);
        Assert.Null(Ipv6.SetRoute(Router, "2001:db8:3::/64", "2001:db8:2::2"));
        Assert.False(e.Ping6(Client, dst).Success);
        Assert.Null(Ipv6.SetRoute(branch, "::/0", "2001:db8:2::1"));
        var result = e.Trace6(Client, dst);
        Assert.True(result.Success, result.Message);
        Assert.Contains("3   " + dst, result.Message);
        var ping = e.Ping6(Client, dst);
        var index = ping.Events.ToList().FindIndex(x => x.AtDevice == Router.Hostname && x.Protocol == ProtocolType.IcmpV6);
        var report = OsiAnalyzer.Analyze(p, ping.Events, index);
        Assert.Contains("IPv6", report.InLayers[4].Detail);
        Assert.Contains("63", report.OutLayers![4].Detail);
        var loaded = NsimJsonSerializer.Deserialize(NsimJsonSerializer.Serialize(p));
        Assert.True(new SimulationEngine(loaded).Ping6(loaded.FindDevice(Client.Hostname)!, dst).Success);
    }

    [Fact]
    public void RouterCli_StaticAutoRemoveAndDhcp()
    {
        var cli = new TerminalSession(Router, p, Engine);
        cli.Execute("enable"); cli.Execute("conf t");
        Assert.True(cli.Execute("ipv6 route ::/0 2001:db8::f").Changed);
        cli.Execute("int g0/0");
        Assert.True(cli.Execute("ipv6 address 2001:db8::1/64").Changed);
        Assert.Contains("ipv6 address 2001:db8::1/64", ConfigRenderer.RunningConfig(Router, p));
        Assert.True(cli.Execute("no ipv6 address").Changed);
        Assert.Null(Router.Interfaces[0].Ipv6Address);
        Router.Interfaces[0].IpAddress = null;
        Assert.DoesNotContain(cli.Execute("ip address dhcp").Events!, ev => ev.Info.Contains("ACK"));
        Assert.Null(Router.Interfaces[0].IpAddress);
        var provider = p.FindDevice("HQ-PC-02")!;
        provider.Services = new ServerServices { DhcpEnabled = true };
        provider.Services.DhcpPools.Add(new() { StartIp = "10.10.10.100", SubnetMask = "255.255.255.0", DefaultGateway = "10.10.10.12" });
        var result = cli.Execute("ip address dhcp");
        Assert.Equal("10.10.10.100", Router.Interfaces[0].IpAddress);
        Assert.Contains(result.Events!, ev => ev.Info.Contains("ACK"));
    }

    [Theory]
    [InlineData(ProtocolType.Ftp, "FTP")]
    [InlineData(ProtocolType.Tftp, "TFTP")]
    [InlineData(ProtocolType.Syslog, "SYSLOG")]
    [InlineData(ProtocolType.Ntp, "NTP")]
    [InlineData(ProtocolType.Aaa, "AAA")]
    [InlineData(ProtocolType.Smtp, "EMAIL")]
    [InlineData(ProtocolType.Pop3, "EMAIL")]
    public void Service_OffOnAndDisconnected(ProtocolType protocol, string name)
    {
        LabAccounts.Save(Services, "user", Secret, true);
        var request = new LabRequest(protocol, "PUT", "user", Secret, protocol == ProtocolType.Smtp ? "user@lab.local" : "lab.txt", "sample");
        Assert.False(Run(request).Success);
        Services.Enable(name, true);
        Server.ClockOffsetSeconds = 120;
        var response = Run(request);
        Assert.True(response.Success, response.Message);
        Assert.Contains(response.Events, ev => ev.Protocol == protocol && ev.AtDevice == Server.Hostname);
        Assert.DoesNotContain(response.Events, ev => ev.ToString().Contains(Secret));
        if (protocol == ProtocolType.Ntp) Assert.InRange(Client.ClockOffsetSeconds, 118, 120);
        if (protocol == ProtocolType.Syslog) Assert.Contains("sample", Assert.Single(Services.Logs));
        Router.PowerOn = false;
        Assert.False(Run(request).Success);
    }

    [Theory]
    [InlineData(ProtocolType.Ftp)]
    [InlineData(ProtocolType.Tftp)]
    public void FileRoundTrip(ProtocolType proto)
    {
        Services.Enable(proto.ToString(), true);
        LabAccounts.Save(Services, "u", Secret, true);
        var put = new LabRequest(proto, "PUT", "u", Secret, "config.txt", "hostname R1");
        Assert.False(Run(put with { Operation = "GET" }).Success);
        Assert.True(Run(put).Success);
        Assert.Equal(put.Data, Run(put with { Operation = "GET" }).Body);
        if (proto == ProtocolType.Ftp)
        {
            LabAccounts.Save(Services, "u", Secret, false);
            Assert.False(Run(put).Success);
            Assert.Contains(put.Name, Run(put with { Operation = "LIST" }).Message);
        }
    }

    [Fact]
    public void MailAuthAndPersistence()
    {
        Services.Enable("EMAIL", true);
        Services.Enable("AAA", true);
        LabAccounts.Save(Services, "sender", Secret, true);
        LabAccounts.Save(Services, "receiver", Secret, true);
        var mail = new LabRequest(ProtocolType.Smtp, "SEND", "sender", Secret, "receiver@lab.local", "Merhaba", "Deneme");
        Assert.False(Run(mail with { Name = "nobody@lab.local" }).Success);
        Assert.False(Run(mail with { Password = "wrong" }).Success);
        Assert.False(Run(new(ProtocolType.Aaa, User: "sender", Password: "wrong")).Success);
        Assert.True(Run(mail).Success);
        var json = NsimJsonSerializer.Serialize(p);
        Assert.DoesNotContain(Secret, json);
        var copy = NsimJsonSerializer.Deserialize(json);
        var inbox = new SimulationEngine(copy).Request(copy.FindDevice(Client.Hostname)!, Host, new(ProtocolType.Pop3, User: "receiver", Password: Secret));
        Assert.Contains("Merhaba", inbox.Message);
        Assert.DoesNotContain("Merhaba", Run(new(ProtocolType.Pop3, User: "sender", Password: Secret)).Message);
    }

    [Fact]
    public void DialUp_AuthenticationPppTrafficAndHangup()
    {
        Services.Enable("PPP", true);
        Services.DialNumber = "100";
        LabAccounts.Save(Services, "u", Secret, false);
        var e = Engine;
        Router.PowerOn = false;
        Assert.False(e.Dial(Client, "100", "u", "wrong").Success);
        var call = e.Dial(Client, "100", "u", Secret);
        Assert.True(call.Success);
        Assert.True(e.Ping(Client, call.Address!.Value).Success);
        Assert.True(e.Browse(Client, IpMath.FormatIpv4(call.Address.Value)).Success);
        Assert.True(e.Disconnect(Client, CableType.DialUp).Success);
        Assert.False(e.Ping(Client, call.Address.Value).Success);
    }

    [Fact]
    public void Wireless_AuthAndAccessVlan()
    {
        var client = p.FindDevice("Branch-Laptop")!;
        var ap = p.FindDevice("Wireless-AP-01")!;
        ap.Ssid = "Lab";
        ap.WifiKeyHash = LabAccounts.Hash(Secret);
        p.Links.Remove(p.FindLink(client.Interfaces[0].InterfaceId)!);
        var e = Engine;
        Assert.False(e.JoinWifi(client, "Lab", "wrong").Success);
        Assert.True(e.JoinWifi(client, "Lab", Secret).Success);
        Assert.True(e.Ping(client, 0xc0a80a01).Success);
        Assert.True(e.Disconnect(client, CableType.Wireless).Success);
        Assert.False(e.Ping(client, 0xc0a80a01).Success);
    }

    [Fact]
    public void RackMainsBatteryPduPatchAndRecovery()
    {
        var e = Engine;
        bool Ping() => e.Ping(Client, 0xac100a14).Success;
        Assert.True(Ping());
        p.RackStates[0] = new(Mains: false);
        Assert.True(Ping());
        p.RackStates[0] = p.RackStates[0].Advance(RackState.Load(RackState.Layout(p)[0]), 30);
        Assert.False(Ping());
        Assert.True(Router.PowerOn);
        p.RackStates[0] = new(Pdu: false);
        Assert.False(Ping());
        p.RackStates[0] = new(Ups: false);
        Assert.False(Ping());
        p.RackStates[0] = new(Copper: false);
        Assert.False(Ping());
        p.RackStates[0] = new();
        Assert.True(Ping());
    }

    [Fact]
    public void ReadyLab_DualStackWirelessAndDnsServices()
    {
        var lab = ServiceExample.Build();
        var client = lab.FindDevice("HQ-PC-01")!;
        var engine = new SimulationEngine(lab);
        var address = engine.Resolve6(client, "servis.lab");
        Assert.Equal("2001:db8:30::20", address.Body);
        Assert.True(engine.Ping6(client, address.Body!).Success);
        Assert.True(engine.Browse(client, "http://[2001:db8:30::10]/").Success);
        Assert.True(engine.Request(client, address.Body!, new(ProtocolType.Ftp, "GET", "demo", "netsim", "ornek.txt")).Success);
        Assert.True(engine.Ping6(client, "2001:db8:50::13").Success);
        Assert.True(engine.Ping(client, 0xc0a80a0d).Success);
        Assert.True(engine.Request(client, "servis.lab", new(ProtocolType.Ftp, "GET", "demo", "netsim", "ornek.txt")).Success);
    }

    [Fact]
    public void IPv6_NvramReloadAndDiscard()
    {
        var cli = new TerminalSession(Router, p, Engine);
        cli.Execute("enable");
        cli.Execute("conf t");
        cli.Execute("int g0/0");
        cli.Execute("ipv6 address 2001:db8:1::1/64");
        cli.Execute("ipv6 gateway 2001:db8:1::2");
        cli.Execute("ipv6 route ::/0 2001:db8:1::2");
        cli.Execute("end");
        cli.Execute("write");
        cli.Execute("conf t");
        cli.Execute("int g0/1");
        cli.Execute("ipv6 address 2001:db8:2::1/64");
        cli.Execute("ipv6 route 2001:db8:5::/64 2001:db8:2::2");
        cli.Execute("end");
        cli.Execute("reload");
        Assert.Equal("2001:db8:1::1", Router.Interfaces[0].Ipv6Address);
        Assert.Equal("2001:db8:1::2", Router.Interfaces[0].Ipv6Gateway);
        Assert.Null(Router.Interfaces[1].Ipv6Address);
        Assert.Equal("::/0", Assert.Single(Router.Ipv6Routes).Prefix);
        Assert.Contains("::/0", cli.Execute("show ipv6 route").Output);
    }

    [Fact]
    public void PrintQueueAndOffline()
    {
        var printer = p.FindDevice("Branch-Printer")!;
        Assert.True(Engine.Request(Client, "192.168.10.12", new(ProtocolType.Print, Data: "Belge")).Success);
        Assert.Contains("Belge", Assert.Single(printer.PrintQueue));
        printer.PowerOn = false;
        Assert.False(Engine.Request(Client, "192.168.10.12", new(ProtocolType.Print, Data: "Belge")).Success);
    }
}
