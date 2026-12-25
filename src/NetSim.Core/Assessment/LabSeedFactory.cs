using NetSim.Core.Enums;
using NetSim.Core.Models;
using NetSim.Core.Simulation;

namespace NetSim.Core.Assessment;

public sealed record LabTemplate(string Code, string Title, string Difficulty, string Description, Func<Project> Build);

/// <summary>Start Hub şablonları (plan Bölüm 8); her LAB 100 puanlık değerlendirme kuralıyla gelir.</summary>
public static class LabSeedFactory
{
    public static IReadOnlyList<LabTemplate> Templates { get; } =
    [
        new("EMPTY", "Boş Proje", "-", "Boş mantıksal tuval.", () => new Project()),
        new("LAB-01", "Temel Yıldız LAN", "Beginner", "PC2 kablosunu düzeltin, PC3 (.12) ve SRV1 (.50) IP atayın.", Lab01),
        new("LAB-02", "Statik Yönlendirme", "Beginner–Intermediate", "Serial'i açın, clock rate verin, iki yönlü statik rota yazın.", Lab02),
        new("LAB-03", "Merkezi DHCP ve DNS", "Intermediate", "SRV-CORE'da DHCP havuzu (.50, 50 kullanıcı) ve portal.lab A kaydı kurun.", Lab03),
        new("LAB-04", "VLAN, Trunk ve Router-on-a-Stick", "Intermediate–Advanced", "VLAN 10/20, native 99 trunk, R1 dot1Q alt arayüzleri.", Lab04),
        new("LAB-05", "Şube, DMZ ve Firewall ACL", "Advanced", "Varsayılan rota; ACL: Web herkese, DB yalnız HQ'ya.", Lab05),
        new("LAB-06", "RIP v2 ile yönlendirme", "Intermediate", "İki yönlendiricide LAN ve seri ağları RIP ile duyurun.", Lab06),
        new("LAB-07", "Tek alanlı OSPF", "Intermediate", "Her iki LAN ve seri hattı OSPF alan 0 üzerinden bağlayın.", Lab07),
        new("LAB-08", "DHCP relay", "Advanced", "R2 üzerinde havuz kurun. R1 ile PC1’in DHCP isteklerini iletin.", Lab08),
        new("LAB-09", "IPv6 ile iki yerel ağ", "Intermediate", "İki bilgisayara IPv6 adresi ve ağ geçidi verin. ICMPv6 ile sınayın.", Lab09),
    ];

    public static Project Lab03()
    {
        var p = new Project { ProjectName = "LAB-03 Merkezi DHCP ve DNS", TopologyType = "Client-Server", Difficulty = "Intermediate" };
        var r1 = Add(p, DeviceType.Router, 460, 140);
        var sw1 = Add(p, DeviceType.SwitchL2, 300, 280);
        var sw2 = Add(p, DeviceType.SwitchL2, 640, 280);
        var core = Add(p, DeviceType.Server, 160, 420);
        var pc1 = Add(p, DeviceType.Pc, 300, 440);
        var pc2 = Add(p, DeviceType.Pc, 440, 420);
        var web = Add(p, DeviceType.Server, 640, 420);
        core.Hostname = "SRV-CORE";
        web.Hostname = "SRV-WEB";

        r1.SetIp("GigabitEthernet0/0", "192.168.10.1", "255.255.255.0");
        r1.SetIp("GigabitEthernet0/1", "192.168.20.1", "255.255.255.0");
        core.SetIp("FastEthernet0", "192.168.10.10", "255.255.255.0", "192.168.10.1");
        core.DnsServer = "192.168.10.10";
        core.Services!.HttpEnabled = false; // öğrenci DHCP ve DNS'i açıp yapılandıracak
        web.SetIp("FastEthernet0", "192.168.20.20", "255.255.255.0", "192.168.20.1");
        web.Services!.HttpContent = "<h1>portal.lab</h1><p>LAB-03: DHCP + DNS başarıyla çalışıyor.</p>";
        foreach (var pc in new[] { pc1, pc2 }) pc.FindInterface("FastEthernet0")!.DhcpEnabled = true;
        p.AssessmentRules.AddRange(
        [
            Rule("Servisler", RuleOperator.ServiceEnabled, "SRV-CORE", 15, "SRV-CORE DHCP servisi ve havuzu", "Services → DHCP: On, havuz Start .50, 50 kullanıcı, gateway .1, DNS .10.", value: "DHCP"),
            Rule("Servisler", RuleOperator.ServiceEnabled, "SRV-CORE", 15, "SRV-CORE DNS servisi ve kaydı", "Services → DNS: On, portal.lab A 192.168.20.20.", value: "DNS"),
            Rule("DHCP", RuleOperator.DhcpLease, "PC1", 15, "PC1 DHCP'den 192.168.10.0/24 adresi aldı", "PC1 IP Configuration → DHCP ya da ipconfig /renew.", "FastEthernet0", "192.168.10.0/24", "SRV-CORE"),
            Rule("DHCP", RuleOperator.DhcpLease, "PC2", 15, "PC2 DHCP'den 192.168.10.0/24 adresi aldı", "PC2 IP Configuration → DHCP ya da ipconfig /renew.", "FastEthernet0", "192.168.10.0/24", "SRV-CORE"),
            Rule("DNS", RuleOperator.DnsResolves, "PC1", 20, "PC1 portal.lab adını 192.168.20.20'ye çözer", "DNS kaydını ve PC1'in DNS sunucusunu (.10) kontrol edin.", value: "portal.lab", expected: "192.168.20.20"),
            Rule("Bağlantı", RuleOperator.PingReachable, "PC1", 20, "PC1 → portal.lab erişilebilir", "Ad çözümleme ve router üzerinden yolu kontrol edin.", value: "portal.lab"),
        ]);

        Wire(p, sw1, "GigabitEthernet0/1", r1, "GigabitEthernet0/0", CableType.CopperStraightThrough);
        Wire(p, sw2, "GigabitEthernet0/1", r1, "GigabitEthernet0/1", CableType.CopperStraightThrough);
        Wire(p, core, "FastEthernet0", sw1, "FastEthernet0/1", CableType.CopperStraightThrough);
        Wire(p, pc1, "FastEthernet0", sw1, "FastEthernet0/2", CableType.CopperStraightThrough);
        Wire(p, pc2, "FastEthernet0", sw1, "FastEthernet0/3", CableType.CopperStraightThrough);
        Wire(p, web, "FastEthernet0", sw2, "FastEthernet0/1", CableType.CopperStraightThrough);
        return p;
    }

    public static Project Lab01()
    {
        var p = new Project { ProjectName = "LAB-01 Temel Yıldız LAN", TopologyType = "Star", Difficulty = "Beginner" };
        var sw = Add(p, DeviceType.SwitchL2, 400, 220);
        var pc1 = Add(p, DeviceType.Pc, 180, 380);
        var pc2 = Add(p, DeviceType.Pc, 330, 420);
        var pc3 = Add(p, DeviceType.Pc, 480, 420);
        var srv = Add(p, DeviceType.Server, 630, 380);
        pc1.SetIp("FastEthernet0", "192.168.1.10", "255.255.255.0");
        pc2.SetIp("FastEthernet0", "192.168.1.11", "255.255.255.0");
        Wire(p, pc1, "FastEthernet0", sw, "FastEthernet0/1", CableType.CopperStraightThrough);
        Wire(p, pc2, "FastEthernet0", sw, "FastEthernet0/2", CableType.CopperCrossOver); // kasıtlı hata
        Wire(p, pc3, "FastEthernet0", sw, "FastEthernet0/3", CableType.CopperStraightThrough);
        Wire(p, srv, "FastEthernet0", sw, "FastEthernet0/4", CableType.CopperStraightThrough);
        p.AssessmentRules.AddRange(
        [
            Rule("Fiziksel", RuleOperator.LinkUp, "PC2", 20, "PC2 bağlantısı Link Up", "PC2–SW1 arası düz (straight-through) kablo olmalı.", "FastEthernet0"),
            Rule("Adresleme", RuleOperator.IpEquals, "PC3", 20, "PC3 IP = 192.168.1.12", "PC3 IP Configuration: 192.168.1.12 / 255.255.255.0.", "FastEthernet0", "192.168.1.12"),
            Rule("Adresleme", RuleOperator.IpEquals, "SRV1", 20, "SRV1 IP = 192.168.1.50", "SRV1 IP Configuration: 192.168.1.50 / 255.255.255.0.", "FastEthernet0", "192.168.1.50"),
            Rule("Bağlantı", RuleOperator.PingReachable, "PC1", 20, "PC1 → SRV1 ping", "SRV1 IP'sini ve kablosunu kontrol edin.", value: "SRV1"),
            Rule("Bağlantı", RuleOperator.PingReachable, "PC3", 20, "PC3 → PC2 ping", "PC2 kablosunu ve PC3 IP'sini kontrol edin.", value: "PC2"),
        ]);
        return p;
    }

    public static Project Lab02()
    {
        var p = new Project { ProjectName = "LAB-02 Statik Yönlendirme", TopologyType = "Multi-Subnet", Difficulty = "Beginner" };
        var r1 = Add(p, DeviceType.Router, 300, 160);
        var r2 = Add(p, DeviceType.Router, 600, 160);
        var sw1 = Add(p, DeviceType.SwitchL2, 300, 300);
        var sw2 = Add(p, DeviceType.SwitchL2, 600, 300);
        var pc1 = Add(p, DeviceType.Pc, 300, 440);
        var pc2 = Add(p, DeviceType.Pc, 600, 440);

        r1.SetIp("GigabitEthernet0/0", "10.10.1.1", "255.255.255.0");
        r1.SetIp("Serial0/0/0", "172.16.0.1", "255.255.255.252").AdminUp = false; // öğrenci açacak
        r2.SetIp("GigabitEthernet0/0", "10.10.2.1", "255.255.255.0");
        r2.SetIp("Serial0/0/0", "172.16.0.2", "255.255.255.252");
        pc1.SetIp("FastEthernet0", "10.10.1.10", "255.255.255.0", "10.10.1.1");
        pc2.SetIp("FastEthernet0", "10.10.2.10", "255.255.255.0", "10.10.2.1");

        Wire(p, r1, "Serial0/0/0", r2, "Serial0/0/0", CableType.SerialDCE); // R1 = DCE, clock rate eksik
        Wire(p, sw1, "GigabitEthernet0/1", r1, "GigabitEthernet0/0", CableType.CopperStraightThrough);
        Wire(p, sw2, "GigabitEthernet0/1", r2, "GigabitEthernet0/0", CableType.CopperStraightThrough);
        Wire(p, pc1, "FastEthernet0", sw1, "FastEthernet0/1", CableType.CopperStraightThrough);
        Wire(p, pc2, "FastEthernet0", sw2, "FastEthernet0/1", CableType.CopperStraightThrough);
        p.AssessmentRules.AddRange(
        [
            Rule("WAN", RuleOperator.LinkUp, "R1", 20, "R1 Serial0/0/0 Link Up (no shutdown + clock rate)", "interface s0/0/0 → no shutdown, clock rate 64000 (R1 DCE).", "Serial0/0/0"),
            Rule("Yönlendirme", RuleOperator.HasRoute, "R1", 20, "R1 → 10.10.2.0/24 rotası", "ip route 10.10.2.0 255.255.255.0 172.16.0.2", value: "10.10.2.0/24", expected: "Static"),
            Rule("Yönlendirme", RuleOperator.HasRoute, "R2", 20, "R2 → 10.10.1.0/24 dönüş rotası", "ip route 10.10.1.0 255.255.255.0 172.16.0.1", value: "10.10.1.0/24", expected: "Static"),
            Rule("Bağlantı", RuleOperator.PingReachable, "PC1", 40, "PC1 → PC2 ping, TTL = 62", "İki yönlü statik rota ve Serial bağlantıyı kontrol edin.", value: "PC2", expected: "62"),
        ]);
        return p;
    }

    public static Project Lab04()
    {
        var p = new Project { ProjectName = "LAB-04 VLAN ve Router-on-a-Stick", TopologyType = "VLAN", Difficulty = "Intermediate–Advanced" };
        var r1 = Add(p, DeviceType.Router, 400, 110);
        var sw1 = Add(p, DeviceType.SwitchL2, 250, 260);
        var sw2 = Add(p, DeviceType.SwitchL2, 550, 260);
        var pc1 = Add(p, DeviceType.Pc, 150, 420);
        var pc2 = Add(p, DeviceType.Pc, 320, 420);
        var pc3 = Add(p, DeviceType.Pc, 480, 420);
        var pc4 = Add(p, DeviceType.Pc, 650, 420);
        pc1.SetIp("FastEthernet0", "10.20.10.10", "255.255.255.0", "10.20.10.1");
        pc2.SetIp("FastEthernet0", "10.20.20.10", "255.255.255.0", "10.20.20.1");
        pc3.SetIp("FastEthernet0", "10.20.10.11", "255.255.255.0", "10.20.10.1");
        pc4.SetIp("FastEthernet0", "10.20.20.11", "255.255.255.0", "10.20.20.1");

        Wire(p, sw1, "GigabitEthernet0/1", r1, "GigabitEthernet0/0", CableType.CopperStraightThrough);
        Wire(p, sw1, "GigabitEthernet0/2", sw2, "GigabitEthernet0/1", CableType.CopperCrossOver);
        Wire(p, pc1, "FastEthernet0", sw1, "FastEthernet0/1", CableType.CopperStraightThrough);
        Wire(p, pc2, "FastEthernet0", sw1, "FastEthernet0/2", CableType.CopperStraightThrough);
        Wire(p, pc3, "FastEthernet0", sw2, "FastEthernet0/1", CableType.CopperStraightThrough);
        Wire(p, pc4, "FastEthernet0", sw2, "FastEthernet0/2", CableType.CopperStraightThrough);
        p.AssessmentRules.AddRange(
        [
            Rule("VLAN", RuleOperator.VlanAssigned, "SW1", 10, "SW1 Fa0/1 → VLAN 10", "interface fa0/1 → switchport access vlan 10", "FastEthernet0/1", "10"),
            Rule("VLAN", RuleOperator.VlanAssigned, "SW1", 10, "SW1 Fa0/2 → VLAN 20", "interface fa0/2 → switchport access vlan 20", "FastEthernet0/2", "20"),
            Rule("VLAN", RuleOperator.VlanAssigned, "SW2", 10, "SW2 Fa0/1 → VLAN 10", "interface fa0/1 → switchport access vlan 10", "FastEthernet0/1", "10"),
            Rule("VLAN", RuleOperator.VlanAssigned, "SW2", 10, "SW2 Fa0/2 → VLAN 20", "interface fa0/2 → switchport access vlan 20", "FastEthernet0/2", "20"),
            Rule("Trunk", RuleOperator.TrunkNative, "SW1", 10, "SW1 Gi0/2 trunk, native 99, izinli 10,20,99", "switchport mode trunk / trunk native vlan 99 / trunk allowed vlan 10,20,99", "GigabitEthernet0/2", "99", "10,20,99"),
            Rule("Trunk", RuleOperator.TrunkNative, "SW2", 10, "SW2 Gi0/1 trunk, native 99, izinli 10,20,99", "switchport mode trunk / trunk native vlan 99 / trunk allowed vlan 10,20,99", "GigabitEthernet0/1", "99", "10,20,99"),
            Rule("Bağlantı", RuleOperator.PingReachable, "PC1", 15, "PC1 → PC3 (VLAN 10, trunk üzerinden)", "Trunk izin listesinde VLAN 10 olmalı.", value: "PC3"),
            Rule("Bağlantı", RuleOperator.PingReachable, "PC1", 25, "PC1 → PC4 VLAN'lar arası ping, TTL = 63", "R1: g0/0 no shutdown; g0/0.10 / g0/0.20 encapsulation dot1Q + IP (.1); SW1 Gi0/1 trunk.", value: "PC4", expected: "63"),
        ]);
        return p;
    }

    public static Project Lab05()
    {
        var p = new Project { ProjectName = "LAB-05 Şube, DMZ ve Firewall ACL", TopologyType = "Enterprise", Difficulty = "Advanced" };
        var fw = Add(p, DeviceType.Firewall, 450, 110);
        var br = Add(p, DeviceType.Router, 750, 110);
        var swHq = Add(p, DeviceType.SwitchL2, 200, 260);
        var swDmz = Add(p, DeviceType.SwitchL2, 450, 260);
        var swBr = Add(p, DeviceType.SwitchL2, 750, 260);
        var pcHq = Add(p, DeviceType.Pc, 200, 420);
        var web = Add(p, DeviceType.Server, 380, 420);
        var db = Add(p, DeviceType.Server, 520, 420);
        var pcBr = Add(p, DeviceType.Pc, 750, 420);
        (fw.Hostname, br.Hostname, swHq.Hostname, swDmz.Hostname, swBr.Hostname) = ("FW1", "R-BR", "SW-HQ", "SW-DMZ", "SW-BR");
        (pcHq.Hostname, web.Hostname, db.Hostname, pcBr.Hostname) = ("PC-HQ", "SRV-Web", "SRV-DB", "PC-BR");

        fw.SetIp("GigabitEthernet1/1", "10.30.1.1", "255.255.255.0");
        fw.SetIp("GigabitEthernet1/2", "172.20.10.1", "255.255.255.0");
        fw.SetIp("GigabitEthernet1/3", "10.30.0.1", "255.255.255.252");
        fw.StaticRoutes.Add(new RouteEntry { NetworkIp = "10.30.2.0", SubnetMask = "255.255.255.0", NextHopIp = "10.30.0.2" });
        br.SetIp("GigabitEthernet0/0", "10.30.0.2", "255.255.255.252");
        br.SetIp("GigabitEthernet0/1", "10.30.2.1", "255.255.255.0");
        pcHq.SetIp("FastEthernet0", "10.30.1.10", "255.255.255.0", "10.30.1.1");
        web.SetIp("FastEthernet0", "172.20.10.10", "255.255.255.0", "172.20.10.1");
        db.SetIp("FastEthernet0", "172.20.10.20", "255.255.255.0", "172.20.10.1");
        db.Services!.HttpEnabled = false;
        db.Services.TcpListeners.Add(1433);
        pcBr.SetIp("FastEthernet0", "10.30.2.10", "255.255.255.0", "10.30.2.1");

        Wire(p, swHq, "GigabitEthernet0/1", fw, "GigabitEthernet1/1", CableType.CopperStraightThrough);
        Wire(p, swDmz, "GigabitEthernet0/1", fw, "GigabitEthernet1/2", CableType.CopperStraightThrough);
        Wire(p, fw, "GigabitEthernet1/3", br, "GigabitEthernet0/0", CableType.CopperCrossOver);
        Wire(p, swBr, "GigabitEthernet0/1", br, "GigabitEthernet0/1", CableType.CopperStraightThrough);
        Wire(p, pcHq, "FastEthernet0", swHq, "FastEthernet0/1", CableType.CopperStraightThrough);
        Wire(p, web, "FastEthernet0", swDmz, "FastEthernet0/1", CableType.CopperStraightThrough);
        Wire(p, db, "FastEthernet0", swDmz, "FastEthernet0/2", CableType.CopperStraightThrough);
        Wire(p, pcBr, "FastEthernet0", swBr, "FastEthernet0/1", CableType.CopperStraightThrough);
        p.AssessmentRules.AddRange(
        [
            Rule("Yönlendirme", RuleOperator.HasRoute, "R-BR", 15, "R-BR varsayılan rota", "ip route 0.0.0.0 0.0.0.0 10.30.0.1", value: "0.0.0.0/0"),
            Rule("Web", RuleOperator.TcpReachable, "PC-BR", 15, "PC-BR → SRV-Web TCP 80", "ACL: permit tcp any host 172.20.10.10 eq 80", value: "SRV-Web", expected: "80"),
            Rule("Web", RuleOperator.TcpReachable, "PC-BR", 10, "PC-BR → SRV-Web TCP 443", "ACL: permit tcp any host 172.20.10.10 eq 443", value: "SRV-Web", expected: "443"),
            Rule("Web", RuleOperator.TcpReachable, "PC-HQ", 15, "PC-HQ → SRV-Web TCP 443", "ACL: permit tcp any host 172.20.10.10 eq 443", value: "SRV-Web", expected: "443"),
            Rule("Veritabanı", RuleOperator.TcpReachable, "PC-HQ", 20, "PC-HQ → SRV-DB TCP 1433", "ACL: permit tcp 10.30.1.0 0.0.0.255 host 172.20.10.20 eq 1433", value: "SRV-DB", expected: "1433"),
            Rule("Güvenlik", RuleOperator.AclBlocks, "PC-BR", 25, "PC-BR → SRV-DB TCP 1433 ACL ile engelli", "FW1 Gi1/2'ye out yönünde ACL uygulayın (ip access-group <ad> out); implicit deny Branch'i keser.", value: "SRV-DB", expected: "1433", severity: Severity.Critical),
        ]);
        return p;
    }

    // Aynı fiziksel hat üzerinde öğrenciler statik, RIP ve OSPF sonuçlarını karşılaştırabilir.
    private static Project ReadyWan(string name, string difficulty = "Intermediate")
    {
        var p = Lab02();
        p.ProjectName = name;
        p.Difficulty = difficulty;
        p.AssessmentRules.Clear();
        var serial = p.FindDevice("R1")!.FindInterface("Serial0/0/0")!;
        serial.AdminUp = true;
        serial.ClockRate = 64000;
        return p;
    }

    public static Project Lab06() => DynamicLab("LAB-06 RIP v2 ile yönlendirme", RouteSource.Rip);
    public static Project Lab07() => DynamicLab("LAB-07 Tek alanlı OSPF", RouteSource.Ospf);

    private static Project DynamicLab(string name, RouteSource source)
    {
        var p = ReadyWan(name);
        string protocol = source == RouteSource.Rip ? "RIP" : "OSPF";
        foreach (var (router, remote, local) in new[] { ("R1", 2, 1), ("R2", 1, 2) })
        {
            string cidr = $"10.10.{remote}.0/24";
            string hint = source == RouteSource.Rip
                ? "router rip → version 2 → network 10.0.0.0 → network 172.16.0.0"
                : $"router ospf 1 → network 10.10.{local}.0 0.0.0.255 area 0 → network 172.16.0.0 0.0.0.3 area 0";
            if (source == RouteSource.Ospf)
                foreach (string port in new[] { "GigabitEthernet0/0", "Serial0/0/0" })
                    p.AssessmentRules.Add(Rule("Alan", RuleOperator.OspfArea, router, 5,
                        $"{router} {port} OSPF alan 0", hint, port, "0"));
            p.AssessmentRules.Add(Rule("Yönlendirme", RuleOperator.HasRoute, router, source == RouteSource.Ospf ? 20 : 30,
                $"{router} → {cidr} için {protocol} rotası", hint, value: cidr, expected: source.ToString()));
            p.AssessmentRules.Add(Rule("Bağlantı", RuleOperator.PingReachable, $"PC{local}", 20,
                $"PC{local} → PC{remote} ping", "show ip route ile iki yönü de denetleyin.", value: $"PC{remote}"));
        }
        return p;
    }

    public static Project Lab08()
    {
        var p = ReadyWan("LAB-08 DHCP relay", "Advanced");
        var r1 = p.FindDevice("R1")!;
        var r2 = p.FindDevice("R2")!;
        r1.StaticRoutes.Add(new() { NetworkIp = "10.10.2.0", SubnetMask = "255.255.255.0", NextHopIp = "172.16.0.2" });
        r2.StaticRoutes.Add(new() { NetworkIp = "10.10.1.0", SubnetMask = "255.255.255.0", NextHopIp = "172.16.0.1" });
        p.FindDevice("PC1")!.SetIp("FastEthernet0", null, null).DhcpEnabled = true;
        p.AssessmentRules.AddRange(
        [
            Rule("DHCP", RuleOperator.ServiceEnabled, "R2", 20, "R2 üzerinde geçerli DHCP havuzu",
                "ip dhcp pool LAN1 → network 10.10.1.0 255.255.255.0 → default-router 10.10.1.1", value: "DHCP"),
            Rule("DHCP", RuleOperator.DhcpRelay, "R1", 25, "R1 yerel yayınları R2’ye aktarır",
                "interface g0/0 → ip helper-address 172.16.0.2", "GigabitEthernet0/0", "172.16.0.2"),
            Rule("DHCP", RuleOperator.DhcpLease, "PC1", 30, "PC1 adresi R2 kira tablosunda",
                "PC1 üzerinde ipconfig /renew çalıştırın. R2 üzerinde show ip dhcp binding ile doğrulayın.",
                "FastEthernet0", "10.10.1.0/24", "R2"),
            Rule("Bağlantı", RuleOperator.PingReachable, "PC1", 25, "PC1 → PC2 ping",
                "R2 havuzunda varsayılan ağ geçidi 10.10.1.1 olmalı.", value: "PC2")
        ]);
        return p;
    }

    public static Project Lab09()
    {
        var p = new Project { ProjectName = "LAB-09 IPv6 ile iki yerel ağ", TopologyType = "IPv6", Difficulty = "Intermediate" };
        var r = Add(p, DeviceType.Router, 450, 100);
        for (int n = 1; n <= 2; n++)
        {
            int x = n == 1 ? 270 : 630;
            var sw = Add(p, DeviceType.SwitchL2, x, 260);
            var pc = Add(p, DeviceType.Pc, x, 410);
            string gateway = $"2001:db8:{n}::1", address = $"2001:db8:{n}::10/64", target = $"PC{3 - n}";
            var nic = r.FindInterface($"GigabitEthernet0/{n - 1}")!;
            Ipv6.Configure(nic, gateway + "/64");
            Wire(p, sw, "GigabitEthernet0/1", r, nic.Name, CableType.CopperStraightThrough);
            Wire(p, pc, "FastEthernet0", sw, "FastEthernet0/1", CableType.CopperStraightThrough);
            p.AssessmentRules.Add(Rule("Adresleme", RuleOperator.Ipv6Equals, pc.Hostname, 25,
                $"{pc.Hostname} adresi {address}", $"Statik IPv6 adresi {address}, ağ geçidi {gateway}.",
                "FastEthernet0", address, gateway));
            p.AssessmentRules.Add(Rule("ICMPv6", RuleOperator.Ping6Reachable, pc.Hostname, 25,
                $"{pc.Hostname} → {target} IPv6 ping", "İki bilgisayarın da IPv6 ağ geçidini denetleyin.", value: target));
        }
        return p;
    }

    private static AssessmentRule Rule(string category, RuleOperator op, string target, int points, string description, string hint,
        string? port = null, string? value = null, string? expected = null, Severity severity = Severity.High) => new()
    {
        Category = category, Operator = op, TargetHostname = target, Points = points, Description = description,
        RemediationHint = hint, Port = port, Value = value, Expected = expected, Severity = severity,
    };

    public static Device Add(Project p, DeviceType type, float x, float y)
    {
        var d = DeviceFactory.Create(type, p, x, y);
        p.Devices.Add(d);
        return d;
    }

    public static Link Wire(Project p, Device a, string ifA, Device b, string ifB, CableType cable) =>
        p.Connect(a.FindInterface(ifA)!, b.FindInterface(ifB)!, cable);
}
