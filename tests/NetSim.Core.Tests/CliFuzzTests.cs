using NetSim.Core.Assessment;
using NetSim.Core.Cli;
using NetSim.Core.Models;
using NetSim.Core.Simulation;
using NetSim.Data.Serialization;

namespace NetSim.Core.Tests;

/// <summary>Rastgele ama tekrarlanabilir CLI oturumları: proje her zaman kaydedilebilir, NVRAM yapılandırmayı eksiksiz geri getirir.</summary>
public class CliFuzzTests
{
    private static readonly string[] Commands =
    [
        "hostname X{n}", "int g0/0", "int g0/1", "int fa0/{n}", "int g1/{n}", "int s0/0/0", "int g0/0.{n}", "no int g0/0.{n}", "int vlan {n}", "no int vlan {n}", "int range fa0/1-{n}",
        "ip address 10.{n}.{m}.1 255.255.255.0", "ip address 10.{n}.0.1 255.255.0.0", "ip address dhcp", "no ip address", "shutdown", "no shutdown",
        "description Kat {n}  oda {m}", "no description", "speed 10", "speed 100", "speed auto", "duplex half", "duplex auto", "clock rate 64000",
        "encapsulation dot1Q {n}", "switchport mode trunk", "switchport mode access", "switchport access vlan {n}", "switchport trunk native vlan {n}",
        "switchport trunk allowed vlan {n},{m}", "switchport trunk allowed vlan add {n}", "switchport trunk allowed vlan remove {n}", "switchport trunk allowed vlan all",
        "ip access-group {n} in", "ip access-group WEB out", "no ip access-group {n} in", "ip helper-address 10.{n}.0.2", "ip ospf cost {n}", "ip nat inside", "ip nat outside", "no ip nat inside",
        "ipv6 address 2001:db8:{n}::1/64", "ipv6 address autoconfig", "no ipv6 address", "ipv6 route 2001:db8:{n}::/64 2001:db8::2", "exit",
        "vlan {n}", "name Ad{m}", "ip routing", "no ip routing",
        "ip route 10.{n}.0.0 255.255.0.0 10.0.0.2", "ip route 0.0.0.0 0.0.0.0 g0/0", "ip route 10.{n}.0.0 255.255.0.0 g0/1 10.0.0.2 {m}", "no ip route 10.{n}.0.0 255.255.0.0",
        "access-list {n} permit 10.0.0.0 0.255.255.255", "access-list 1{n} deny tcp any host 10.0.0.1 eq www", "no access-list {n}",
        "ip access-list extended WEB", "ip access-list extended {n}", "ip access-list extended 1{n}", "permit tcp any any eq {n}", "deny ip any any", "no permit tcp any any eq {n}", "no ip access-list extended WEB",
        "router rip", "network 10.0.0.0", "no auto-summary", "passive-interface g0/0", "passive-interface default", "default-information originate", "no router rip",
        "router ospf {n}", "network 10.{n}.0.0 0.0.255.255 area {m}", "router-id 1.1.1.{n}", "auto-cost reference-bandwidth 1000", "default-information originate always", "no router ospf 1",
        "ip dhcp pool P{n}", "network 10.{n}.0.0 255.255.255.0", "default-router 10.{n}.0.1", "dns-server 10.{n}.0.3", "no ip dhcp pool P{n}", "ip dhcp excluded-address 10.0.0.1 10.0.0.{n}",
        "ip nat inside source list {n} interface g0/1 overload", "ip nat inside source static tcp 10.0.0.{n} 80 interface g0/1 80{n}",
    ];

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void RandomSessions_StaySavableAndSurviveReload(int seed)
    {
        var random = new Random(seed);
        foreach (var create in new Func<Project>[] { LabSeedFactory.Lab04, LabSeedFactory.Lab05, CampusExample.Build })
            foreach (var hostname in create().Devices.Where(d => d.IsRouter || d.IsSwitch).Select(d => d.Hostname))
            {
                var p = create();
                var d = p.FindDevice(hostname)!;
                var cli = new TerminalSession(d, p, new SimulationEngine(p));
                cli.Execute("en");
                cli.Execute("conf t");
                var log = new List<string>();
                for (int k = 0; k < 60; k++)
                {
                    var line = Commands[random.Next(Commands.Length)].Replace("{n}", random.Next(1, 25).ToString()).Replace("{m}", random.Next(1, 9).ToString());
                    log.Add(line);
                    if (!cli.Execute(line).Changed) continue;
                    var error = Record.Exception(() => NsimJsonSerializer.Deserialize(NsimJsonSerializer.Serialize(p)));
                    Assert.True(error is null, $"{hostname}: {error?.Message}\n{string.Join("\n", log)}");
                }
                cli.Execute("end");
                AssessmentEngine.Run(p); // hiçbir yapılandırma F8 ve ping matrisini çökertmemeli
                cli.Execute("write");
                string saved = ConfigRenderer.RunningConfig(d, p);
                cli.Execute("reload");
                string restored = ConfigRenderer.RunningConfig(d, p);
                if (saved == restored) continue;
                string[] a = saved.Split('\n'), b = restored.Split('\n');
                int at = a.Zip(b).TakeWhile(x => x.First == x.Second).Count();
                Assert.Fail($"{hostname} reload farkı, satır {at + 1}\n- {string.Join("\n- ", a.Skip(at - 2).Take(6))}\n+ {string.Join("\n+ ", b.Skip(at - 2).Take(6))}\n{string.Join("\n", log)}");
            }
    }
}
