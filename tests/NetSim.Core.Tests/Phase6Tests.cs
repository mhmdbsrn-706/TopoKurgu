using NetSim.Core.Assessment;
using NetSim.Core.Cli;
using NetSim.Core.Enums;
using NetSim.Core.Models;
using NetSim.Core.Simulation;
using NetSim.Core.Validation;
using NetSim.Data.Serialization;
using static NetSim.Core.Assessment.LabSeedFactory;

namespace NetSim.Core.Tests;

/// <summary>Her laboratuvar senaryosu çözülünce 100 puan alır.</summary>
public class LabScenarioTests
{
    internal static void Cli(Project p, string host, params string[] lines)
    {
        var s = new TerminalSession(p.FindDevice(host)!, p, new SimulationEngine(p));
        foreach (var line in lines)
        {
            var output = s.Execute(line).Output;
            Assert.False(output.StartsWith('%') && !output.StartsWith("%LINK") && !output.StartsWith("% Access VLAN"), $"{host}: '{line}' → {output}");
        }
    }

    internal static Project Lab04Solved()
    {
        var p = Lab04();
        string[] trunk = ["switchport mode trunk", "switchport trunk native vlan 99", "switchport trunk allowed vlan 10,20,99"];
        Cli(p, "SW1", ["en", "conf t", "vlan 10", "name SALES", "vlan 20", "name HR", "vlan 99", "name NATIVE", "exit",
            "int fa0/1", "switchport access vlan 10", "int fa0/2", "switchport access vlan 20",
            "int g0/1", .. trunk, "int g0/2", .. trunk, "end"]);
        Cli(p, "SW2", ["en", "conf t", "int fa0/1", "switchport access vlan 10", "int fa0/2", "switchport access vlan 20", "int g0/1", .. trunk, "end"]);
        Cli(p, "R1", "en", "conf t", "int g0/0", "no shut", "int g0/0.10", "encapsulation dot1Q 10", "ip address 10.20.10.1 255.255.255.0",
            "int g0/0.20", "encapsulation dot1Q 20", "ip address 10.20.20.1 255.255.255.0", "end");
        return p;
    }

    internal static Project Lab05Solved()
    {
        var p = Lab05();
        Cli(p, "R-BR", "en", "conf t", "ip route 0.0.0.0 0.0.0.0 10.30.0.1", "end");
        Cli(p, "FW1", "en", "conf t", "ip access-list extended DMZ-IN",
            "permit tcp any host 172.20.10.10 eq www", "permit tcp any host 172.20.10.10 eq 443",
            "permit tcp 10.30.1.0 0.0.0.255 host 172.20.10.20 eq 1433", "exit",
            "int g1/2", "ip access-group DMZ-IN out", "end", "copy run start");
        return p;
    }

    [Fact]
    public void AllLabs_UnsolvedScoreLow_SolvedScore100()
    {
        var solved = new Dictionary<string, Func<Project>>
        {
            ["LAB-01"] = AssessmentTests.Lab01Solved,
            ["LAB-02"] = () =>
            {
                var p = Lab02();
                Cli(p, "R1", "en", "conf t", "int s0/0/0", "no shut", "clock rate 64000", "exit", "ip route 10.10.2.0 255.255.255.0 172.16.0.2");
                Cli(p, "R2", "en", "conf t", "ip route 10.10.1.0 255.255.255.0 172.16.0.1");
                return p;
            },
            ["LAB-03"] = () =>
            {
                var p = ServicesTests.Lab03Solved();
                var engine = new SimulationEngine(p);
                engine.RenewDhcp(p.FindDevice("PC1")!);
                engine.RenewDhcp(p.FindDevice("PC2")!);
                return p;
            },
            ["LAB-04"] = Lab04Solved,
            ["LAB-05"] = Lab05Solved,
            ["LAB-06"] = () => ExtendedLabTests.SolveRouting(false),
            ["LAB-07"] = () => ExtendedLabTests.SolveRouting(true),
            ["LAB-08"] = ExtendedLabTests.SolveRelay,
            ["LAB-09"] = ExtendedLabTests.SolveV6,
        };
        foreach (var t in Templates.Where(t => t.Code != "EMPTY"))
        {
            var before = AssessmentEngine.Run(t.Build());
            Assert.True(before.Percent < 50, $"{t.Code} başlangıçta %{before.Percent}");
            var completed = solved[t.Code]();
            var after = AssessmentEngine.Run(completed);
            var restored = NsimJsonSerializer.Deserialize(NsimJsonSerializer.Serialize(completed));
            Assert.Equal(after.Percent, AssessmentEngine.Run(restored).Percent);
            Assert.True(after.Percent == 100, $"{t.Code}: " + string.Join(" | ", after.Results.Where(r => !r.Passed).Select(r => r.Detail)));
            Assert.DoesNotContain(after.Diagnostics, d => d.Severity <= Severity.High);
        }
    }

    [Fact]
    public void Lab04_NativeMismatchAndMissingVlanOnTrunkDetected()
    {
        var p = Lab04Solved();
        Cli(p, "SW2", "en", "conf t", "int g0/1", "switchport trunk native vlan 1", "end");
        var report = AssessmentEngine.Run(p);
        Assert.Contains(report.Diagnostics, d => d.Message.Contains("Native VLAN uyuşmazlığı"));
        Assert.Contains(report.Results, r => r.Rule.Operator == RuleOperator.TrunkNative && !r.Passed);

        p = Lab04Solved();
        Cli(p, "SW1", "en", "conf t", "int g0/2", "switchport trunk allowed vlan 20,99", "end");
        report = AssessmentEngine.Run(p);
        Assert.False(report.Cell("PC1", "PC3")!.Success); // VLAN 10 trunk'tan geçemez
        Assert.True(report.Cell("PC2", "PC4")!.Success);
    }

    [Fact]
    public void Lab05_AclDecisionsAndReasons()
    {
        var p = Lab05Solved();
        var engine = new SimulationEngine(p);
        IpMath.TryParseIpv4("172.20.10.20", out var db);
        IpMath.TryParseIpv4("172.20.10.10", out var web);

        var blocked = engine.TcpConnect(p.FindDevice("PC-BR")!, db, 1433);
        Assert.False(blocked.Success);
        Assert.Contains("FW1", blocked.Message);
        Assert.Contains("DMZ-IN", blocked.Message);
        Assert.True(engine.TcpConnect(p.FindDevice("PC-HQ")!, db, 1433).Success);
        Assert.False(engine.TcpConnect(p.FindDevice("PC-HQ")!, db, 80).Success);   // DB'de yalnız 1433
        Assert.False(engine.Ping(p.FindDevice("PC-HQ")!, web).Success);           // ICMP implicit deny
        Assert.True(engine.Browse(p.FindDevice("PC-BR")!, "172.20.10.10").Success); // HTTP 80 açık

        var pc = new HostCommandSession(p.FindDevice("PC-BR")!, engine);
        Assert.Contains("Connection timed out", pc.Execute("telnet SRV-DB 1433").Output + pc.Execute("telnet 172.20.10.20 1433").Output);
        Assert.Contains("...Open", pc.Execute("telnet 172.20.10.10 443").Output);

        // ACL kaldırılırsa engel de kalkar → AclBlocks kuralı kalır
        Cli(p, "FW1", "en", "conf t", "int g1/2", "no ip access-group DMZ-IN out", "end");
        var report = AssessmentEngine.Run(p);
        Assert.Contains(report.Results, r => r.Rule.Operator == RuleOperator.AclBlocks && !r.Passed && r.Detail.Contains("engellenmeliydi"));
    }

    [Fact]
    public void Acl_CliRendering_ShowAndReloadRoundtrip()
    {
        var p = Lab05Solved();
        var fw = p.FindDevice("FW1")!;
        var run = ConfigRenderer.RunningConfig(fw, p);
        Assert.Contains(" ip access-group DMZ-IN out", run);
        Assert.Contains("ip access-list extended DMZ-IN", run);
        Assert.Contains(" permit tcp 10.30.1.0 0.0.0.255 host 172.20.10.20 eq 1433", run);
        Assert.Contains(" permit tcp any host 172.20.10.10 eq 80", run); // eq www → 80

        var s = new TerminalSession(fw, p, new SimulationEngine(p));
        s.Execute("en");
        Assert.Contains("30 permit tcp 10.30.1.0 0.0.0.255 host 172.20.10.20 eq 1433", s.Execute("show access-lists").Output);
        Assert.StartsWith("%", s.Execute("conf t") is var _ ? s.Execute("access-list 300 permit ip any any").Output : "");
        Assert.StartsWith("%", s.Execute("access-list 101 permit tcp any any eq 99999").Output);
        Assert.StartsWith("%", s.Execute("access-list 101 permit icmp any any eq 80").Output);
        s.Execute("access-list 10 permit host 10.30.1.10");
        s.Execute("end");
        Assert.Contains("access-list 10 permit host 10.30.1.10", ConfigRenderer.RunningConfig(fw, p));

        s.Execute("reload"); // standart ACL kaydedilmemişti → gider; DMZ-IN kalır
        Assert.Equal(["DMZ-IN"], fw.AccessLists.Select(a => a.Name));
        Assert.Equal(3, fw.AccessLists[0].Entries.Count);
        Assert.Equal("DMZ-IN", fw.FindInterface("GigabitEthernet1/2")!.AclOut);
        Assert.False(ConfigRenderer.IsNvramDirty(fw, p));

        var back = NsimJsonSerializer.Deserialize(NsimJsonSerializer.Serialize(p));
        Assert.Equal(run.Replace("access-list 10 permit host 10.30.1.10" + Environment.NewLine + "!" + Environment.NewLine, ""),
            ConfigRenderer.RunningConfig(back.FindDevice("FW1")!, back));
    }

    [Theory]
    [InlineData("any", "1.2.3.4", true)]
    [InlineData("host 10.0.0.1", "10.0.0.1", true)]
    [InlineData("host 10.0.0.1", "10.0.0.2", false)]
    [InlineData("10.30.1.0 0.0.0.255", "10.30.1.77", true)]
    [InlineData("10.30.1.0 0.0.0.255", "10.30.2.77", false)]
    [InlineData("10.0.0.0 0.255.255.255", "10.200.1.1", true)]
    public void AclAddressMatching(string spec, string ip, bool expected)
    {
        IpMath.TryParseIpv4(ip, out var a);
        Assert.Equal(expected, AccessList.AddressMatches(spec, a));
    }
}

public class VlsmTests
{
    [Fact]
    public void ClassicExample_AllocatesLargestFirst()
    {
        Assert.Null(VlsmPlanner.Plan("192.168.10.0/24", [new("LAN-A", 100), new("LAN-B", 50), new("WAN", 2), new("LAN-C", 20)], out var s));
        Assert.Equal(["LAN-A 192.168.10.0/25", "LAN-B 192.168.10.128/26", "LAN-C 192.168.10.192/27", "WAN 192.168.10.224/30"],
            s.Select(x => $"{x.Name} {x.Cidr}"));
        Assert.Equal((126, "192.168.10.1", "192.168.10.126"), (s[0].UsableHosts, s[0].FirstHost, s[0].LastHost));
        Assert.Equal(2, s[3].UsableHosts);
    }

    [Theory]
    [InlineData("192.168.10.0/24", 300, "sığmıyor")]
    [InlineData("192.168.10.5/24", 10, "ağ adresi değil")]
    [InlineData("10.0.0.0", 10, "CIDR")]
    [InlineData("10.0.0.0/24", 0, "host sayısı")]
    public void Errors(string cidr, int hosts, string part)
    {
        Assert.Contains(part, VlsmPlanner.Plan(cidr, [new("X", hosts)], out _));
    }
}

public class ScaleTests
{
    /// <summary>Cihaz sınırına yakın: 4 switch zinciri × 22 PC = 92 cihaz, 88×87 ping.</summary>
    internal static Project BigLan()
    {
        var p = new Project { ProjectName = "Büyük LAN" };
        Device? previous = null;
        for (int s = 0; s < 4; s++)
        {
            var sw = Add(p, DeviceType.SwitchL2, 100 + s * 200, 100);
            if (previous is not null) Wire(p, previous, "GigabitEthernet0/2", sw, "GigabitEthernet0/1", CableType.CopperCrossOver);
            for (int k = 1; k <= 22; k++)
            {
                var pc = Add(p, DeviceType.Pc, 100 + s * 200, 200 + k * 10);
                pc.SetIp("FastEthernet0", $"10.0.{s}.{k}", "255.255.0.0");
                Wire(p, pc, "FastEthernet0", sw, $"FastEthernet0/{k}", CableType.CopperStraightThrough);
            }
            previous = sw;
        }
        return p;
    }

    [Fact]
    public void FullSuiteOnNearLimitProject_IsFastEnough()
    {
        var p = BigLan();
        Assert.Equal(92, p.Devices.Count);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var report = AssessmentEngine.Run(p);
        watch.Stop();
        Assert.Equal(88 * 87, report.PingMatrix.Count);
        Assert.All(report.PingMatrix, c => Assert.True(c.Success, $"{c.Source}→{c.Target}: {c.Message}"));
        Console.WriteLine($"PERF full suite 92 cihaz: {watch.ElapsedMilliseconds} ms");
        Assert.True(watch.ElapsedMilliseconds < 15000, $"{watch.ElapsedMilliseconds} ms");
    }
}

/// <summary>Uç senaryolar: "kritik çökme yok" kabul kriteri.</summary>
public class EdgeCaseTests
{
    [Fact]
    public void RoutingLoopBetweenRouters_EndsWithTtlExpired()
    {
        var p = Lab02();
        LabScenarioTests.Cli(p, "R1", "en", "conf t", "int s0/0/0", "no shut", "clock rate 64000", "exit", "ip route 10.99.0.0 255.255.0.0 172.16.0.2");
        LabScenarioTests.Cli(p, "R2", "en", "conf t", "ip route 10.99.0.0 255.255.0.0 172.16.0.1", "ip route 10.10.1.0 255.255.255.0 172.16.0.1"); // dönüş rotası: ICMP hatası PC1e ulaşsın
        IpMath.TryParseIpv4("10.99.1.1", out var dst);
        var r = new SimulationEngine(p).Ping(p.FindDevice("PC1")!, dst);
        Assert.False(r.Success);
        Assert.Contains("TTL expired", r.Message);
    }

    [Fact]
    public void DhcpPoolExhausted_SecondClientFails()
    {
        var p = ServicesTests.Lab03Solved();
        p.FindDevice("SRV-CORE")!.Services!.DhcpPools[0].MaxUsers = 1;
        var engine = new SimulationEngine(p);
        Assert.True(engine.RenewDhcp(p.FindDevice("PC1")!).Success);
        Assert.False(engine.RenewDhcp(p.FindDevice("PC2")!).Success);
        Assert.Null(p.FindDevice("PC2")!.FindInterface("FastEthernet0")!.IpAddress);
    }

    private static readonly string[] Garbage =
    [
        "", "   ", "?", "do", "show", "int", "interface", "interface g9/9/9", "interface g0/0.0", "interface g0/0.5000", "ip", "ip address",
        "ip address 999.1.1.1 255.0.0.0", "ip address 10.1.1.1 255.0.255.0", "ip route 0.0.0.0", "ip route 1.1.1.1 255.255.255.255 g9/9",
        "vlan 0", "vlan 99999", "vlan abc", "switchport access vlan -1", "switchport trunk allowed vlan 1-", "clock rate -5",
        "encapsulation dot1Q 0", "access-list", "access-list abc permit", "access-list 101 permit tcp", "access-list 101 permit tcp any",
        "ip access-list extended", "permit", "deny ip host", "ip access-group", "no", "no ip", "no shutdown extra words", "hostname",
        "hostname " + new string('x', 5000), "çğüşıö İ", "\t", "end", "exit", "exit", "exit", "en", "conf t", "reload", "copy", "write",
        "ping", "ping abc", "traceroute 1.2.3", "show ip route", "show vlan brief", "show access-lists", "show running-config",
    ];

    [Fact]
    public void Cli_GarbageInputInEveryModeNeverThrows()
    {
        foreach (var t in Templates)
        {
            var p = t.Build();
            var engine = new SimulationEngine(p);
            foreach (var device in p.Devices.ToList())
            {
                if (device.IsHost)
                {
                    var host = new HostCommandSession(device, engine);
                    foreach (var line in Garbage.Concat(["ipconfig /renew", "ping", "ping 300.1.1.1", "tracert x", "nslookup", "telnet", "telnet a b", "arp", "arp -a"]))
                        Assert.NotNull(host.Execute(line).Output);
                    continue;
                }
                var s = new TerminalSession(device, p, engine);
                foreach (var prefix in new[] { "", "en", "conf t", "int g0/0", "vlan 10", "ip access-list extended X" })
                    foreach (var line in Garbage.Prepend(prefix).Prepend("en").Prepend("conf t"))
                        Assert.NotNull(s.Execute(line).Output);
            }
            Assert.NotNull(AssessmentEngine.Run(p)); // CLI çöpünden sonra da değerlendirme çalışır
        }
    }

    [Fact]
    public void AllLabs_SolvedState_SurvivesSaveLoadWithSameScore()
    {
        foreach (var build in new Func<Project>[] { LabScenarioTests.Lab04Solved, LabScenarioTests.Lab05Solved, AssessmentTests.Lab01Solved })
        {
            var p = build();
            var back = NsimJsonSerializer.Deserialize(NsimJsonSerializer.Serialize(p));
            Assert.Equal(AssessmentEngine.Run(p).Score, AssessmentEngine.Run(back).Score);
            Assert.Equal(100, AssessmentEngine.Run(back).Score);
        }
    }
}
