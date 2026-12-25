using System.Text;
using NetSim.Core.Enums;
using NetSim.Core.Models;
using NetSim.Core.Simulation;
using NetSim.Core.Validation;

namespace NetSim.Core.Cli;

public enum CliMode { User, Privileged, Config, ConfigIf, ConfigVlan, ConfigAcl, ConfigRouter, ConfigDhcp }

/// <summary>Bir komutun çıktısı; Changed = model değişti; Events = üretilen trafik (Simulation modunda oynatılabilir).</summary>
public sealed record CliResult(string Output, bool Changed = false, IReadOnlyList<SimulationEvent>? Events = null);

/// <summary>
/// Router/Switch IOS CLI (Bölüm 4.4). GUI ile aynı Device modelini değiştirir (tek doğruluk kaynağı).
/// Anahtar sözcükler IOS gibi kısaltılabilir: "conf t", "int g0/0", "sh ip int br".
/// </summary>
public sealed class TerminalSession(Device device, Project project, SimulationEngine engine)
{
    private const string Invalid = "% Invalid input detected at '^' marker.";
    private const string Incomplete = "% Incomplete command.";

    private List<NetworkInterface> _ifaces = []; // interface range birden çok port seçer
    private Vlan? _vlan;
    private AccessList? _acl;
    private RoutingProcess? _router;
    private DhcpPool? _pool;

    public CliMode Mode { get; private set; } = CliMode.User;

    public string Prompt => device.Hostname + Mode switch
    {
        CliMode.User => ">",
        CliMode.Privileged => "#",
        CliMode.Config => "(config)#",
        CliMode.ConfigIf => _ifaces.Count > 1 ? "(config-if-range)#" : _ifaces[0].ParentInterfaceName is null ? "(config-if)#" : "(config-subif)#",
        CliMode.ConfigVlan => "(config-vlan)#",
        CliMode.ConfigRouter => "(config-router)#",
        CliMode.ConfigDhcp => "(dhcp-config)#",
        _ => "(config-ext-nacl)#",
    };

    public CliResult Execute(string line)
    {
        var t = line.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (t.Length == 0 || t[0].StartsWith('!')) return new("");
        if (!device.Powered) return new("% Cihaz kapalı.");
        if (t[^1] == "?") return new(Help(showCommands: t.Length > 1 && Is(t[0], "show")));
        return Mode switch
        {
            CliMode.User or CliMode.Privileged => Exec(t),
            CliMode.Config => Config(t),
            CliMode.ConfigIf => InterfaceConfig(t),
            CliMode.ConfigVlan => VlanConfig(t),
            CliMode.ConfigRouter => RouterConfig(t),
            CliMode.ConfigDhcp => DhcpConfig(t),
            _ => AclConfig(t),
        };
    }

    /// <summary>Bulunulan modda bu cihazın kabul ettiği komutlar.</summary>
    private string Help(bool showCommands)
    {
        bool router = device.IsRouter, sw = device.IsSwitch;
        var lines = new List<string>();
        void Add(bool available, params string[] commands) { if (available) lines.AddRange(commands); }
        if (showCommands)
        {
            Add(true, "arp", "cdp neighbors", "interfaces [<ad>]", "ip interface brief", "ipv6 interface brief", "ipv6 route", "running-config", "startup-config", "terminal");
            Add(router, "access-lists", "ip dhcp binding", "ip dhcp pool", "ip nat translations", "ip ospf neighbor", "ip protocols", "ip route");
            Add(sw, "interfaces trunk", "mac address-table", "spanning-tree [vlan <no>]", "vlan [brief]");
            return string.Join("\n", lines.Order(StringComparer.Ordinal).Select(c => "  show " + c));
        }
        switch (Mode)
        {
            case CliMode.User: Add(true, "enable", "exit", "ping <ip>", "show ?", "traceroute <ip>"); break;
            case CliMode.Privileged:
                Add(true, "configure terminal", "copy running-config startup-config", "disable", "exit", "ping <ip>", "reload", "show ?", "traceroute <ip>", "write");
                Add(router, "clear ip nat translation *");
                break;
            case CliMode.Config:
                Add(true, "hostname <ad>", "interface <ad>", "interface range <ad>-<son>", "ip route <ağ> <maske> <sonraki-ip | arayüz> [AD]", "ipv6 route <önek> <sonraki-ip>");
                Add(router, "access-list <1-199> permit|deny ...", "ip access-list extended <ad>", "ip dhcp excluded-address <ilk> [son]", "ip dhcp pool <ad>", "ip nat inside source ...", "router ospf <no>", "router rip");
                Add(sw, "vlan <no>");
                Add(device.Type == DeviceType.SwitchL3, "interface vlan <no>", "ip routing");
                break;
            case CliMode.ConfigIf:
                bool l2 = sw && _ifaces[0].Media != PortMedia.Svi;
                Add(true, "description <metin>", "duplex auto|full|half", "shutdown", "speed auto|10|100|1000");
                Add(l2, "switchport access vlan <no>", "switchport mode access|trunk", "switchport trunk allowed vlan [add|remove] <liste> | all", "switchport trunk native vlan <no>");
                Add(!l2, "ip address <ip> <maske> | dhcp", "ipv6 address <adres/önek> | autoconfig");
                Add(!l2 && router, "ip access-group <ad> in|out", "ip helper-address <ip>", "ip nat inside|outside", "ip ospf cost <1-65535>");
                Add(_ifaces[0].Media == PortMedia.Serial, "clock rate <bps>");
                Add(_ifaces[0].ParentInterfaceName != null, "encapsulation dot1Q <vlan>");
                break;
            case CliMode.ConfigVlan: Add(true, "name <ad>"); break;
            case CliMode.ConfigRouter:
                Add(true, "default-information originate", "passive-interface <ad> | default");
                if (_router == device.Rip) Add(true, "auto-summary", "network <ağ>", "version 2");
                else Add(true, "auto-cost reference-bandwidth <Mbps>", "network <ağ> <wildcard> area <no>", "router-id <ip>");
                break;
            case CliMode.ConfigDhcp: Add(true, "default-router <ip>", "dns-server <ip>", "network <ağ> <maske>"); break;
            default: Add(true, "deny <protokol> <kaynak> <hedef> [eq <port>]", "permit <protokol> <kaynak> <hedef> [eq <port>]"); break;
        }
        if (Mode is not (CliMode.User or CliMode.Privileged)) Add(true, "do <exec komutu>", "end", "exit", "no <komut>");
        return string.Join("\n", lines.Order(StringComparer.Ordinal).Select(c => "  " + c));
    }

    private static bool Is(string token, string keyword) =>
        token.Length > 0 && keyword.StartsWith(token, StringComparison.OrdinalIgnoreCase);

    private static bool Is(string[] t, int i, string keyword) => t.Length > i && Is(t[i], keyword);

    // ================= EXEC (> ve #) =================

    private CliResult Exec(string[] t)
    {
        bool priv = Mode == CliMode.Privileged;
        if (Is(t[0], "enable") && t[0].Length >= 2) { Mode = CliMode.Privileged; return new(""); }
        if (Is(t[0], "disable") && t.Length == 1) { Mode = CliMode.User; return new(""); }
        if (Is(t[0], "exit") || Is(t[0], "logout")) { Mode = CliMode.User; return new(""); }
        if (Is(t[0], "show")) return Show(t);
        if (t.Length >= 2 && t[^1].Contains(':') && (Is(t[0], "ping") || Is(t[0], "traceroute")))
        {
            var result = Is(t[0], "ping") ? engine.Ping6(device, t[^1]) : engine.Trace6(device, t[^1]);
            return new(result.Message, Events: result.Events);
        }
        if (Is(t[0], "ping")) return PingCommand(t);
        if (Is(t[0], "traceroute") && t[0].Length >= 2) return TraceCommand(t);
        if (!priv) return new(Invalid);
        if (device.IsRouter && t.Length == 5 && Is(t, 0, "clear") && Is(t, 1, "ip") && Is(t, 2, "nat") && Is(t, 3, "translation") && t[4] == "*")
        {
            engine.ClearTranslations(device);
            return new("");
        }

        if (Is(t[0], "configure") && t[0].Length >= 4 && Is(t, 1, "terminal")) { Mode = CliMode.Config; return new("Enter configuration commands, one per line.  End with CNTL/Z."); }
        if (Is(t[0], "configure") && t.Length == 1) return new(Incomplete);
        if ((Is(t[0], "copy") && Is(t, 1, "running-config") && Is(t, 2, "startup-config")) || (Is(t[0], "write") && t[0].Length >= 2))
        {
            ConfigRenderer.SaveStartup(device, project);
            return new("Destination filename [startup-config]?\nBuilding configuration...\n[OK]", Changed: true);
        }
        if (Is(t[0], "reload") && t[0].Length >= 3)
        {
            Reload();
            return new("Proceed with reload? [confirm]\n% Cihaz yeniden başlatıldı; startup-config yüklendi (kaydedilmemiş değişiklikler kayboldu).", Changed: true);
        }
        return new(Invalid);
    }

    // ================= GLOBAL CONFIG =================

    private CliResult Config(string[] t)
    {
        if (Common(t) is { } common) return common;

        if (device.IsRouter && t.Length == 2 && Is(t[0], "no") && t[1].Equals("remote-terminal", StringComparison.OrdinalIgnoreCase))
        {
            device.RemoteAccount = null;
            return new("", true);
        }
        if (device.IsRouter && NatCommand(t, null) is { } nat) return nat;
        if (Is(t[0], "hostname"))
        {
            if (t.Length < 2) return new(Incomplete);
            if (TopologyValidator.CheckHostname(project, device, t[1]) is { } error) return new($"% {error}");
            device.Hostname = t[1];
            return new("", Changed: true);
        }
        if (device.Type == DeviceType.SwitchL3)
        {
            bool no = Is(t[0], "no");
            int start = no ? 1 : 0;
            if (t.Length == start + 2 && Is(t, start, "ip") && t[start + 1].Equals("routing", StringComparison.OrdinalIgnoreCase))
            {
                device.IpRoutingEnabled = !no;
                return new("", Changed: true);
            }
            if (no && Is(t, 1, "interface") && ResolveInterface(string.Concat(t.Skip(2)), false) is { Media: PortMedia.Svi } old)
            {
                device.PortForwards.RemoveAll(f => f.Outside == old.Name);
                return new("", Changed: device.Interfaces.Remove(old));
            }
        }
        if (Is(t[0], "interface") && t[0].Length >= 3)
        {
            if (t.Length < 2) return new(Incomplete);
            if (t[1].Length >= 2 && Is(t[1], "range"))
            {
                if (t.Length < 3) return new(Incomplete);
                var text = string.Concat(t.Skip(2));
                if (ResolveRange(text) is not { } range) return new($"% Invalid interface range: {text}");
                _ifaces = range;
                Mode = CliMode.ConfigIf;
                return new("");
            }
            var name = string.Concat(t.Skip(1));
            int before = device.Interfaces.Count;
            var iface = ResolveInterface(name, create: device.IsRouter || device.Type == DeviceType.SwitchL3);
            if (iface is null) return new($"% Invalid interface: {name}");
            _ifaces = [iface];
            Mode = CliMode.ConfigIf;
            return new("", Changed: device.Interfaces.Count != before); // alt arayüz oluşturulduysa
        }
        if (device.IsRouter && Is(t[0], "access-list") && t.Length > 1 && int.TryParse(t[1], out var number))
        {
            if (number is < 1 or > 199) return new("% ACL numarası 1–99 (standart) ya da 100–199 (genişletilmiş) olmalı.");
            if (ParseAclEntry(t, 2, standard: number < 100, out var entry) is { } error) return new(error);
            AclNamed(t[1], create: true)!.Entries.Add(entry);
            return new("", Changed: true);
        }
        if (device.IsRouter && Is(t[0], "no") && Is(t, 1, "access-list") && t.Length > 2)
            return new("", Changed: device.AccessLists.RemoveAll(a => a.Name == t[2]) > 0);
        if (device.IsRouter && Is(t[0], "ip") && Is(t, 1, "access-list") && t[1].Length >= 2)
        {
            if (t.Length < 4 || !Is(t[2], "extended")) return new("% Kullanım: ip access-list extended <ad>");
            if (int.TryParse(t[3], out var id) && id is < 100 or > 199) return new("% Genişletilmiş ACL numarası 100–199 olmalı.");
            int before = device.AccessLists.Count;
            _acl = AclNamed(t[3], create: true);
            Mode = CliMode.ConfigAcl;
            return new("", Changed: device.AccessLists.Count != before);
        }
        if (device.IsRouter && Is(t[0], "no") && Is(t, 1, "ip") && Is(t, 2, "access-list") && t.Length > 4)
            return new("", Changed: device.AccessLists.RemoveAll(a => a.Name.Equals(t[4], StringComparison.OrdinalIgnoreCase)) > 0);
        if (device.IsRouter && Is(t[0], "router") && t.Length > 1)
        {
            if (Is(t[1], "rip")) { bool created = device.Rip is null; _router = device.Rip ??= new RoutingProcess(); Mode = CliMode.ConfigRouter; return new("", Changed: created); }
            if (Is(t[1], "ospf"))
            {
                if (t.Length < 3 || !int.TryParse(t[2], out var pid) || pid is < 1 or > 65535) return new("% Kullanım: router ospf <1-65535>");
                bool created = device.Ospf?.ProcessId != pid;
                _router = device.Ospf ??= new RoutingProcess { ProcessId = pid };
                _router.ProcessId = pid; // shortcut: cihaz başına tek OSPF süreci; çoklu süreç gerekirse liste yapılır
                Mode = CliMode.ConfigRouter;
                return new("", Changed: created);
            }
            return new(Invalid);
        }
        if (device.IsRouter && Is(t[0], "no") && Is(t, 1, "router") && t.Length > 2)
        {
            bool had = Is(t[2], "rip") ? device.Rip is not null : device.Ospf is not null;
            if (Is(t[2], "rip")) device.Rip = null; else if (Is(t[2], "ospf")) device.Ospf = null; else return new(Invalid);
            return new("", Changed: had);
        }
        if (device.IsRouter && Is(t[0], "ip") && Is(t, 1, "dhcp") && Is(t, 2, "pool"))
        {
            if (t.Length < 4) return new(Incomplete);
            var services = device.Services ??= new ServerServices { HttpEnabled = false, DhcpEnabled = true };
            _pool = services.DhcpPools.FirstOrDefault(p => p.PoolName == t[3]);
            bool created = _pool is null;
            if (_pool is null) services.DhcpPools.Add(_pool = new DhcpPool { PoolName = t[3], StartIp = "", SubnetMask = "", DefaultGateway = "" });
            Mode = CliMode.ConfigDhcp;
            return new("", Changed: created);
        }
        if (device.IsRouter && Is(t[0], "no") && Is(t, 1, "ip") && Is(t, 2, "dhcp") && Is(t, 3, "pool") && t.Length > 4)
            return new("", Changed: device.Services?.DhcpPools.RemoveAll(p => p.PoolName == t[4]) > 0);
        if (device.IsRouter && Is(t[0], "ip") && Is(t, 1, "dhcp") && Is(t, 2, "excluded-address"))
        {
            var range = t.Skip(3).ToArray();
            if (range.Length is < 1 or > 2 || range.Any(a => !IpMath.TryParseIpv4(a, out _))) return new("% Kullanım: ip dhcp excluded-address <ilk-ip> [son-ip]");
            var services = device.Services ??= new ServerServices { HttpEnabled = false, DhcpEnabled = true };
            var text = string.Join(" ", range);
            if (!services.DhcpExcluded.Contains(text)) services.DhcpExcluded.Add(text);
            return new("", Changed: true);
        }
        if (device.IsRouter && Is(t[0], "no") && Is(t, 1, "ip") && Is(t, 2, "dhcp") && Is(t, 3, "excluded-address"))
            return new("", Changed: device.Services?.DhcpExcluded.Remove(string.Join(" ", t.Skip(4))) == true);
        int offset6 = Is(t[0], "no") ? 1 : 0;
        if (t.Length == offset6 + 4 && t[offset6].Equals("ipv6", StringComparison.OrdinalIgnoreCase) && Is(t, offset6 + 1, "route"))
        {
            var error = Ipv6.SetRoute(device, t[^2], t[^1], offset6 != 0);
            return new(error ?? "", Changed: error == null);
        }
        if (Is(t[0], "ip") && Is(t, 1, "route")) return Route(t, 2, add: true);
        if (Is(t[0], "no") && Is(t, 1, "ip") && Is(t, 2, "route")) return Route(t, 3, add: false);
        if (Is(t[0], "vlan") && device.IsSwitch)
        {
            if (t.Length < 2 || !int.TryParse(t[1], out var id) || !TopologyValidator.IsValidVlan(id) || id is >= 1002 and <= 1005)
                return new("% VLAN 1–4094 olmalı (1002–1005 rezerve).");
            _vlan = project.Vlans.FirstOrDefault(v => v.VlanId == id);
            bool created = _vlan is null;
            if (_vlan is null) project.Vlans.Add(_vlan = new Vlan { VlanId = id, VlanName = $"VLAN{id:0000}" });
            Mode = CliMode.ConfigVlan;
            return new("", Changed: created);
        }
        if (Is(t[0], "no") && Is(t, 1, "vlan") && device.IsSwitch && t.Length > 2 && int.TryParse(t[2], out var removeId))
            return new("", Changed: project.Vlans.RemoveAll(v => v.VlanId == removeId) > 0);
        return new(Invalid);
    }

    /// <summary>Tüm config modlarında geçerli: exit, end, do.</summary>
    private CliResult? Common(string[] t)
    {
        if (Is(t[0], "end")) { Mode = CliMode.Privileged; return new(""); }
        if (Is(t[0], "exit"))
        {
            Mode = Mode == CliMode.Config ? CliMode.Privileged : CliMode.Config;
            return new("");
        }
        if (t[0].Equals("do", StringComparison.OrdinalIgnoreCase) && t.Length > 1)
        {
            var mode = Mode;
            Mode = CliMode.Privileged;
            var r = Exec(t[1..]);
            if (Mode == CliMode.Privileged) Mode = mode;
            return r;
        }
        return null;
    }

    private CliResult Route(string[] t, int i, bool add)
    {
        if (t.Length < i + 2) return new(Incomplete);
        if (!IpMath.TryParseIpv4(t[i], out var net) || !IpMath.TryParseIpv4(t[i + 1], out var mask) || !IpMath.IsContiguousMask(mask, allowZero: true))
            return new("% Invalid network or mask.");
        if ((net & mask) != net) return new("%Inconsistent address and mask");

        if (!add)
        {
            int removed = device.StaticRoutes.RemoveAll(r => r.NetworkIp == t[i] && r.SubnetMask == t[i + 1]
                && (t.Length <= i + 2 || r.NextHopIp == t[i + 2] || string.Equals(r.ExitInterfaceName, ResolveInterface(t[i + 2], false)?.Name, StringComparison.OrdinalIgnoreCase)));
            return new(removed > 0 ? "" : "%No matching route to delete", Changed: removed > 0);
        }
        if (t.Length < i + 3) return new(Incomplete);

        var route = new RouteEntry { NetworkIp = t[i], SubnetMask = t[i + 1] };
        int next = i + 2;
        if (IpMath.TryParseIpv4(t[next], out _)) route.NextHopIp = t[next++];
        else if (ResolveInterface(t[next], false) is { } exit)
        {
            route.ExitInterfaceName = exit.Name;
            next++;
            if (t.Length > next && IpMath.TryParseIpv4(t[next], out _)) route.NextHopIp = t[next++];
        }
        else return new(Invalid);
        if (t.Length > next)
        {
            if (!int.TryParse(t[next], out var ad) || ad is < 1 or > 255) return new(Invalid);
            route.AdminDistance = ad;
        }
        device.StaticRoutes.RemoveAll(r => r.NetworkIp == route.NetworkIp && r.SubnetMask == route.SubnetMask
            && r.NextHopIp == route.NextHopIp && r.ExitInterfaceName == route.ExitInterfaceName);
        device.StaticRoutes.Add(route);
        return new("", Changed: true);
    }

    private CliResult? NatCommand(string[] tokens, NetworkInterface? nic)
    {
        bool remove = Is(tokens[0], "no");
        var t = remove ? tokens[1..] : tokens;
        if (!Is(t, 0, "ip") || !Is(t, 1, "nat")) return null;
        if (nic != null && Is(t, 3, "source")) return null; // Genel komut, Config üzerinden işlenir.
        if (nic != null)
        {
            if (t.Length != 3 || !Is(t, 2, "inside") && !Is(t, 2, "outside")) return new(Invalid);
            var side = Is(t, 2, "inside") ? NatSide.Inside : NatSide.Outside;
            if (remove && nic.NatSide != side) return new("");
            nic.NatSide = remove ? NatSide.None : side;
        }
        else if (Is(t, 2, "inside") && Is(t, 3, "source"))
        {
            if (t.Length == 9 && Is(t, 4, "list") && Is(t, 6, "interface") && Is(t, 8, "overload")
                && ResolveInterface(t[7], false) is { } outside)
            {
                if (remove && !string.Equals(outside.NatOverloadAcl, t[5], StringComparison.OrdinalIgnoreCase)) return new("");
                outside.NatOverloadAcl = remove ? null : t[5];
            }
            else if (t.Length == 11 && Is(t, 4, "static") && Is(t, 5, "tcp") && Is(t, 8, "interface")
                && IpMath.TryParseIpv4(t[6], out var ip) && int.TryParse(t[7], out var local) && local is > 0 and <= 65535
                && ResolveInterface(t[9], false) is { } target && int.TryParse(t[10], out var port) && port is > 0 and <= 65535)
            {
                var mapping = new PortForward(target.Name, port, IpMath.FormatIpv4(ip), local);
                if (remove) device.PortForwards.Remove(mapping);
                else if (device.PortForwards.Any(f => f.Outside == target.Name &&
                    (f.PublicPort == port || f.InsideIp == mapping.InsideIp && f.LocalPort == local)))
                    return new("% Bu port için bir NAT eşlemesi zaten var.");
                else device.PortForwards.Add(mapping);
            }
            else return new(Invalid);
        }
        else return new(Invalid);
        engine.ClearTranslations(device);
        return new("", true);
    }

    // ================= INTERFACE CONFIG =================

    private CliResult InterfaceConfig(string[] t)
    {
        if (Common(t) is { } common) return common;
        var results = _ifaces.Select(i => InterfaceCommand(t, i)).OfType<CliResult>().ToList();
        if (results.Count == 0) return Config(t); // IOS gibi: config-if içinde global komutlar da çalışır
        if (results.Count == 1) return results[0];
        return new(string.Join("\n", results.Select(r => r.Output).Where(o => o.Length > 0).Distinct()),
            results.Any(r => r.Changed), results.SelectMany(r => r.Events ?? []).ToList());
    }

    /// <summary>Tek arayüze uygulanır; arayüz komutu değilse null.</summary>
    private CliResult? InterfaceCommand(string[] t, NetworkInterface i)
    {
        if (Is(t[0], "description") && t[0].Length >= 3)
        {
            if (t.Length < 2) return new(Incomplete);
            var text = string.Join(' ', t.Skip(1));
            if (text.Length > 240) return new("% Açıklama en fazla 240 karakter olabilir.");
            i.Description = text;
            return new("", Changed: true);
        }
        if (Is(t[0], "no") && Is(t, 1, "description") && t[1].Length >= 3) { i.Description = null; return new("", Changed: true); }
        if (Is(t[0], "shutdown") && t[0].Length >= 2) { i.AdminUp = false; return new($"%LINK-5-CHANGED: Interface {i.Name}, changed state to administratively down", Changed: true); }
        if (Is(t[0], "no") && Is(t, 1, "shutdown")) { i.AdminUp = true; return new($"%LINK-5-CHANGED: Interface {i.Name}, changed state to up", Changed: true); }

        if ((!device.IsSwitch && device.Type != DeviceType.Hub) || i.Media == PortMedia.Svi)
        {
            if (device.IsRouter && NatCommand(t, i) is { } nat) return nat;
            int off = Is(t[0], "no") ? 1 : 0;
            if (device.IsRouter && Is(t, off, "ip") && Is(t, off + 1, "ospf") && Is(t, off + 2, "cost"))
            {
                if (off == 1 && t.Length == 4) i.OspfCost = null;
                else if (off == 0 && t.Length == 4 && int.TryParse(t[3], out int cost) && cost is >= 1 and <= 65535) i.OspfCost = cost;
                else return new(Invalid);
                return new("", true);
            }
            if (t.Length == 3 && t[0].Equals("ipv6", StringComparison.OrdinalIgnoreCase) && t[1].Equals("gateway", StringComparison.OrdinalIgnoreCase))
            {
                var error = engine.Configure6(device, i, $"{i.Ipv6Address}/{i.Ipv6Prefix}", t[2]);
                return new(error ?? "", error == null);
            }
            if (t[0].Equals("ipv6", StringComparison.OrdinalIgnoreCase) && Is(t, 1, "address") && t.Length == 3)
            {
                if (Is(t[2], "autoconfig"))
                {
                    var r = engine.AutoConfigure6(device, i);
                    return new(r.Message, r.Success, r.Events);
                }
                var error6 = engine.Configure6(device, i, t[2], null);
                return new(error6 ?? "", error6 == null);
            }
            if (Is(t[0], "no") && t.Length >= 3 && t[1].Equals("ipv6", StringComparison.OrdinalIgnoreCase) && Is(t, 2, "address"))
            { Ipv6.Clear(i); return new("", true); }
            if (Is(t[0], "ip") && Is(t, 1, "address") && Is(t, 2, "dhcp"))
            {
                i.DhcpEnabled = true;
                var r = engine.RenewDhcp(device, i);
                return new(r.Message, true, r.Events);
            }
            if (Is(t[0], "ip") && Is(t, 1, "address"))
            {
                if (t.Length < 4) return new(Incomplete);
                if (TopologyValidator.CheckInterfaceIp(device, i, t[2], t[3]) is { } error) return new($"% {error}");
                i.DhcpEnabled = false;
                i.IpAddress = t[2];
                i.SubnetMask = t[3];
                return new("", Changed: true);
            }
            if (Is(t[0], "no") && Is(t, 1, "ip") && Is(t, 2, "address")) { i.DhcpEnabled = false; i.IpAddress = i.SubnetMask = null; return new("", Changed: true); }
            if (device.IsRouter && Is(t[0], "ip") && Is(t, 1, "access-group") && t[1].Length >= 2)
            {
                if (t.Length < 4 || !(Is(t[3], "in") || Is(t[3], "out"))) return new(Incomplete);
                if (Is(t[3], "in")) i.AclIn = t[2]; else i.AclOut = t[2];
                return new("", Changed: true);
            }
            if (device.IsRouter && Is(t[0], "no") && Is(t, 1, "ip") && Is(t, 2, "access-group") && t.Length > 3)
            {
                if (Is(t[^1], "in")) i.AclIn = null; else if (Is(t[^1], "out")) i.AclOut = null; else return new(Invalid);
                return new("", Changed: true);
            }
            if (device.IsRouter && Is(t[0], "ip") && Is(t, 1, "helper-address"))
            {
                if (t.Length < 3 || !IpMath.TryParseIpv4(t[2], out _)) return new(Incomplete);
                i.HelperAddress = t[2];
                return new("", Changed: true);
            }
            if (device.IsRouter && Is(t[0], "no") && Is(t, 1, "ip") && Is(t, 2, "helper-address")) { i.HelperAddress = null; return new("", Changed: true); }
            if (Is(t[0], "clock") && Is(t, 1, "rate"))
            {
                if (i.Media != PortMedia.Serial) return new(Invalid);
                if (t.Length < 3 || !int.TryParse(t[2], out var rate) || rate <= 0) return new(Incomplete);
                i.ClockRate = rate;
                return new("", Changed: true);
            }
            if (Is(t[0], "encapsulation") && Is(t, 1, "dot1Q"))
            {
                if (i.ParentInterfaceName is null) return new("% Encapsulation yalnız alt arayüzde (ör. g0/0.10) yapılandırılır.");
                if (t.Length < 3 || !int.TryParse(t[2], out var tag) || !TopologyValidator.IsValidVlan(tag)) return new(Incomplete);
                i.EncapsulationVlan = tag;
                return new("", Changed: true);
            }
        }
        else if (device.IsSwitch && Is(t[0], "switchport"))
            return Switchport(i, t);
        else if (device.IsSwitch && Is(t[0], "no") && Is(t, 1, "switchport"))
        {
            if (Is(t, 2, "access") && Is(t, 3, "vlan")) i.AccessVlanId = 1;
            else if (Is(t, 2, "trunk") && Is(t, 3, "native") && Is(t, 4, "vlan")) i.NativeVlanId = 1;
            else if (Is(t, 2, "trunk") && Is(t, 3, "allowed") && Is(t, 4, "vlan")) i.TrunkAllowedVlans = new();
            else if (Is(t, 2, "mode")) i.PortMode = SwitchPortMode.Access;
            else return new(Invalid);
            return new("", Changed: true);
        }

        if (Is(t[0], "speed") && t.Length == 2 && i.ParentInterfaceName == null && i.Media is PortMedia.Copper or PortMedia.Fiber)
        {
            if (Is(t[1], "auto")) i.SetSpeed(null);
            else if (int.TryParse(t[1], out int speed) && speed is 10 or 100 or 1000 && speed <= (i.AutoBandwidthMbps ?? i.BandwidthMbps)) i.SetSpeed(speed);
            else return new(Invalid);
            return new("", Changed: true);
        }
        if (Is(t[0], "duplex") && t.Length > 1)
        {
            DuplexMode? mode = Is(t[1], "full") ? DuplexMode.Full : Is(t[1], "half") ? DuplexMode.Half : Is(t[1], "auto") ? DuplexMode.Auto : null;
            if (mode is null) return new(Invalid);
            i.Duplex = mode.Value;
            return new("", Changed: true);
        }

        return null;
    }

    private CliResult Switchport(NetworkInterface i, string[] t)
    {
        if (Is(t, 1, "mode") && t.Length > 2)
        {
            if (Is(t[2], "access")) i.PortMode = SwitchPortMode.Access;
            else if (Is(t[2], "trunk")) i.PortMode = SwitchPortMode.Trunk;
            else return new(Invalid);
            return new("", Changed: true);
        }
        if (Is(t, 1, "access") && Is(t, 2, "vlan"))
        {
            if (t.Length < 4 || !int.TryParse(t[3], out var id) || !TopologyValidator.IsValidVlan(id)) return new(Incomplete);
            i.AccessVlanId = id;
            bool created = !project.Vlans.Any(v => v.VlanId == id) && id != 1;
            if (created) project.Vlans.Add(new Vlan { VlanId = id, VlanName = $"VLAN{id:0000}" }); // IOS: erişim VLAN'ı yoksa oluşturur
            return new(created ? $"% Access VLAN does not exist. Creating vlan {id}" : "", Changed: true);
        }
        if (Is(t, 1, "trunk") && Is(t, 2, "native") && Is(t, 3, "vlan"))
        {
            if (t.Length < 5 || !int.TryParse(t[4], out var id) || !TopologyValidator.IsValidVlan(id)) return new(Incomplete);
            i.NativeVlanId = id;
            return new("", Changed: true);
        }
        if (Is(t, 1, "trunk") && Is(t, 2, "allowed") && Is(t, 3, "vlan"))
        {
            if (t.Length < 5) return new(Incomplete);
            if (Is(t[4], "all")) { i.TrunkAllowedVlans = new(); return new("", Changed: true); }
            bool add = Is(t[4], "add"), remove = Is(t[4], "remove");
            if ((add || remove) && t.Length < 6) return new(Incomplete);
            if (!TopologyValidator.TryParseVlanList(string.Concat(t.Skip(add || remove ? 5 : 4)), out var list) || list.Count == 0) return new(Invalid);
            if (add) list = i.TrunkAllowedVlans.Count == 0 ? [] : i.TrunkAllowedVlans.Union(list).Order().ToList(); // boş = zaten tümü
            if (remove)
            {
                list = (i.TrunkAllowedVlans.Count == 0 ? Enumerable.Range(1, 4094) : i.TrunkAllowedVlans).Except(list).ToList();
                if (list.Count == 0) return new("% Trunk üzerinde en az bir izinli VLAN kalmalı."); // boş liste modelde "tümü" demektir
            }
            i.TrunkAllowedVlans = list;
            return new("", Changed: true);
        }
        return new(Invalid);
    }

    private CliResult VlanConfig(string[] t)
    {
        if (Common(t) is { } common) return common;
        if (Is(t[0], "name"))
        {
            if (t.Length < 2) return new(Incomplete);
            _vlan!.VlanName = string.Join(' ', t.Skip(1)); // formdan girilen boşluklu adlar reload'da kısalmasın
            return new("", Changed: true);
        }
        return Config(t);
    }

    private CliResult RouterConfig(string[] t)
    {
        if (Common(t) is { } common) return common;
        var r = _router!;
        bool rip = r == device.Rip;
        bool remove = Is(t[0], "no");
        var a = remove ? t[1..] : t;
        if (Is(a, 0, "version")) return rip && a.Length == 2 && a[1] == "2" && !remove ? new("") : new(Invalid);
        if (rip && a.Length == 1 && Is(a[0], "auto-summary"))
        {
            r.AutoSummary = !remove;
            return new("", true);
        }
        if (Is(a, 0, "passive-interface") && a.Length == 2)
        {
            if (Is(a[1], "default"))
                r.PassiveInterfaces = remove ? [] : device.Interfaces.Where(i => i.Media is not (PortMedia.Console or PortMedia.Rs232)
                    && (!device.IsSwitch || i.Media == PortMedia.Svi)).Select(i => i.Name).ToList();
            else if (ResolveInterface(a[1], false) is { } nic)
            {
                r.PassiveInterfaces.RemoveAll(s => s == nic.Name);
                if (!remove) r.PassiveInterfaces.Add(nic.Name);
            }
            else return new(Invalid);
            return new("", true);
        }
        if (Is(a, 0, "default-information") && Is(a, 1, "originate"))
        {
            if (a.Length != 2 && (rip || a.Length != 3 || !Is(a[2], "always"))) return new(Invalid);
            r.OriginateDefault = !remove;
            r.AlwaysDefault = !remove && a.Length == 3;
            return new("", true);
        }
        if (!rip && Is(a, 0, "router-id") && a[0].Length > 6)
        {
            if (remove && a.Length == 1) r.RouterId = null;
            else if (!remove && a.Length == 2 && IpMath.TryParseIpv4(a[1], out uint id) && id != 0) r.RouterId = IpMath.FormatIpv4(id);
            else return new(Invalid);
            return new("", true);
        }
        if (!rip && Is(a, 0, "auto-cost") && Is(a, 1, "reference-bandwidth"))
        {
            if (remove && a.Length == 2) r.ReferenceBandwidth = 100;
            else if (!remove && a.Length == 3 && int.TryParse(a[2], out int bw) && bw is > 0 and <= 4294967) r.ReferenceBandwidth = bw;
            else return new(Invalid);
            return new("", true);
        }
        if (a.Length == 0 || !Is(a[0], "network")) return Config(t);
        string? entry = null;
        if (rip)
        {
            if (a.Length != 2 || !IpMath.TryParseIpv4(a[1], out var net)) return new(Incomplete);
            entry = IpMath.FormatIpv4(net & SimulationEngine.ClassfulMask(net)); // IOS gibi sınıflı ağa çevrilir
        }
        else
        {
            if (a.Length != 5 || !IpMath.TryParseIpv4(a[1], out var net) || !IpMath.TryParseIpv4(a[2], out var wc) || !Is(a[3], "area") || !uint.TryParse(a[4], out var area))
                return new("% Kullanım: network <ağ> <wildcard> area <no>");
            entry = $"{IpMath.FormatIpv4(net & ~wc)} {a[2]} area {area}";
        }
        if (remove) return new("", Changed: r.Networks.Remove(entry));
        if (r.Networks.Contains(entry)) return new("");
        if (!rip) r.Networks.RemoveAll(n => n.StartsWith(entry[..(entry.LastIndexOf(' ') + 1)], StringComparison.Ordinal));
        r.Networks.Add(entry);
        return new("", Changed: true);
    }

    private CliResult DhcpConfig(string[] t)
    {
        if (Common(t) is { } common) return common;
        var p = _pool!;
        if (Is(t[0], "network"))
        {
            if (t.Length < 3 || !IpMath.TryParseIpv4(t[1], out var net) || !IpMath.TryParseIpv4(t[2], out var mask) || !IpMath.IsContiguousMask(mask) || IpMath.GetPrefixLength(mask) > 30)
                return new("% Kullanım: network <ağ> <maske>");
            net &= mask;
            p.StartIp = IpMath.FormatIpv4(net + 1);
            p.SubnetMask = t[2];
            p.MaxUsers = (int)(~mask - 1); // ağ ve yayın adresi hariç tüm hostlar
            return new("", Changed: true);
        }
        if (Is(t[0], "default-router"))
        {
            if (t.Length < 2 || !IpMath.TryParseIpv4(t[1], out _)) return new(Incomplete);
            p.DefaultGateway = t[1];
            return new("", Changed: true);
        }
        if (Is(t[0], "dns-server"))
        {
            if (t.Length < 2 || !IpMath.TryParseIpv4(t[1], out _)) return new(Incomplete);
            p.DnsServer = t[1];
            return new("", Changed: true);
        }
        return Config(t);
    }

    private CliResult AclConfig(string[] t)
    {
        if (Common(t) is { } common) return common;
        if (Is(t[0], "permit") || Is(t[0], "deny"))
        {
            if (ParseAclEntry(t, 0, standard: false, out var entry) is { } error) return new(error);
            _acl!.Entries.Add(entry);
            return new("", Changed: true);
        }
        if (Is(t[0], "no") && t.Length > 1 && (Is(t[1], "permit") || Is(t[1], "deny")))
        {
            if (ParseAclEntry(t, 1, standard: false, out var entry) is { } error) return new(error);
            return new("", Changed: _acl!.Entries.RemoveAll(e => e.ToString() == entry.ToString()) > 0);
        }
        return Config(t);
    }

    private AccessList? AclNamed(string name, bool create)
    {
        var acl = device.AccessLists.FirstOrDefault(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (acl is null && create) device.AccessLists.Add(acl = new AccessList { Name = name });
        return acl;
    }

    /// <summary>permit|deny [proto] kaynak [hedef] [eq port]. Standart ACL yalnız kaynak alır. Hata metni ya da null.</summary>
    public static string? ParseAclEntry(string[] t, int i, bool standard, out AclEntry entry)
    {
        entry = new AclEntry();
        if (i >= t.Length) return Incomplete;
        if (Is(t[i], "permit")) entry.Permit = true;
        else if (!Is(t[i], "deny")) return Invalid;
        i++;
        if (!standard)
        {
            if (i >= t.Length) return Incomplete;
            entry.Protocol = t[i].ToLowerInvariant();
            if (entry.Protocol is not ("ip" or "tcp" or "udp" or "icmp")) return $"% Protokol ip, tcp, udp ya da icmp olmalı: {t[i]}";
            i++;
        }
        if (!AccessList.TryReadAddress(t, ref i, out var source)) return "% Kaynak adres bekleniyor (any | host A.B.C.D | ağ wildcard).";
        entry.Source = source;
        if (standard) return i == t.Length ? null : Invalid;
        if (!AccessList.TryReadAddress(t, ref i, out var destination)) return "% Hedef adres bekleniyor (any | host A.B.C.D | ağ wildcard).";
        entry.Destination = destination;
        if (i == t.Length) return null;
        if (entry.Protocol is not ("tcp" or "udp") || !Is(t[i], "eq") || i + 2 != t.Length) return Invalid;
        int? port = t[i + 1].ToLowerInvariant() switch { "www" => 80, "https" => 443, "domain" => 53, "telnet" => 23, var n => int.TryParse(n, out var p) && p is > 0 and < 65536 ? p : null };
        if (port is null) return $"% Geçersiz port: {t[i + 1]}";
        entry.DstPort = port;
        return null;
    }

    /// <summary>"g0/0", "gig 0/0", "Fa0/1", "se0/0/0", "g0/0.10" → arayüz. create: router alt arayüzü yoksa oluştur.</summary>
    private NetworkInterface? ResolveInterface(string text, bool create)
    {
        int split = 0;
        while (split < text.Length && char.IsLetter(text[split])) split++;
        string letters = text[..split], number = text[split..];
        if (letters.Length == 0 || number.Length == 0) return null;

        NetworkInterface? Find(string num) => device.Interfaces.FirstOrDefault(i =>
        {
            int k = 0;
            while (k < i.Name.Length && char.IsLetter(i.Name[k])) k++;
            return i.Name[..k].StartsWith(letters, StringComparison.OrdinalIgnoreCase) && i.Name[k..] == num;
        });

        if (Find(number) is { } found) return found;
        if (device.Type == DeviceType.SwitchL3)
            return create && letters.Equals("vlan", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(number, out int id) && TopologyValidator.IsValidVlan(id) && id is not (>= 1002 and <= 1005)
                ? device.EnsureSvi(id) : null;
        int dot = number.IndexOf('.');
        if (!create || dot < 0 || !int.TryParse(number[(dot + 1)..], out var sub) || !TopologyValidator.IsValidVlan(sub)) return null;
        var parent = Find(number[..dot]);
        // IOS gibi: alt arayüz numarası etiketin varsayılanıdır; encapsulation dot1Q ile değiştirilebilir.
        return parent is null || parent.Media != PortMedia.Copper ? null : device.AddSubinterface(parent.Name, sub);
    }

    /// <summary>"fa0/1-3", "fa0/1-3,g0/1" → arayüzler. Bir port bile yoksa null.</summary>
    private List<NetworkInterface>? ResolveRange(string text)
    {
        var found = new List<NetworkInterface>();
        foreach (var part in text.Split(','))
        {
            int dash = part.IndexOf('-');
            string first = dash < 0 ? part : part[..dash], last = dash < 0 ? part : part[(dash + 1)..];
            int slash = first.LastIndexOf('/');
            if (!int.TryParse(first[(slash + 1)..], out int from) || !int.TryParse(last[(last.LastIndexOf('/') + 1)..], out int to) || to < from) return null;
            for (int n = from; n <= to; n++)
            {
                if (ResolveInterface(first[..(slash + 1)] + n, false) is not { } port) return null;
                if (!found.Contains(port)) found.Add(port);
            }
        }
        return found;
    }

    // ================= SHOW =================

    private CliResult Show(string[] t)
    {
        if (device.IsSwitch && Is(t, 1, "spanning-tree"))
        {
            if (t.Length == 2)
            {
                var ids = project.Vlans.Select(v => v.VlanId)
                    .Concat(device.Interfaces.Select(i => i.AccessVlanId)).Append(1).Distinct().Order();
                return new(string.Join("\n", ids.Select(SpanningTree)));
            }
            if (t.Length == 4 && Is(t, 2, "vlan") && int.TryParse(t[3], out int vlan) && TopologyValidator.IsValidVlan(vlan))
                return new(SpanningTree(vlan));
            return new("% Kullanım: show spanning-tree [vlan <no>]");
        }
        if (Is(t, 1, "terminal")) return new(device.RemoteAccount is { } user
            ? $"TopoKurgu terminal • {user.User} • {(user.CanConfigure ? "Yönetici" : "İzleyici")} • TCP 23" : "Uzak terminal kapalı.");
        if (Is(t, 1, "running-config") && t[1].Length >= 2)
            return new($"Building configuration...\n\nCurrent configuration:\n{ConfigRenderer.RunningConfig(device, project)}");
        if (Is(t, 1, "startup-config") && t[1].Length >= 2)
            return new(device.StartupConfigText ?? "startup-config is not present");
        if (t.Length >= 3 && t[1].Equals("ipv6", StringComparison.OrdinalIgnoreCase))
        {
            if (Is(t[2], "interface")) return new(string.Join("\n", device.Interfaces.Select(i => $"{i.Name}  {(i.Ipv6Address == null ? "unassigned" : $"{i.Ipv6Address}/{i.Ipv6Prefix}")}")));
            if (Is(t[2], "route")) return new(string.Join("\n", device.Interfaces.Where(i => i.Ipv6Address != null)
                .Select(i => $"C {new System.Net.IPNetwork(System.Net.IPAddress.Parse(i.Ipv6Address!), i.Ipv6Prefix)} {i.Name}")
                .Concat(device.Ipv6Routes.Select(r => $"S {r.Prefix} via {r.NextHop}"))));
        }
        if (Is(t, 1, "interfaces") && t[1].Length >= 3)
        {
            if (device.IsSwitch && t.Length == 3 && Is(t[2], "trunk")) return new(InterfacesTrunk());
            if (t.Length == 2) return new(string.Join("\n", device.Interfaces.Where(i => i.Media is not (PortMedia.Console or PortMedia.Rs232)).Select(InterfaceDetail)));
            return ResolveInterface(string.Concat(t.Skip(2)), false) is { } one ? new(InterfaceDetail(one)) : new(Invalid);
        }
        if (Is(t, 1, "ip") && Is(t, 2, "interface") && Is(t, 3, "brief")) return new(IpInterfaceBrief());
        if (device.IsRouter && Is(t, 1, "ip") && Is(t, 2, "ospf") && Is(t, 3, "neighbor")) return new(engine.OspfNeighbors(device));
        if (device.IsRouter && Is(t, 1, "ip") && Is(t, 2, "nat") && Is(t, 3, "translations")) return new(engine.NatTable(device));
        if (Is(t, 1, "ip") && Is(t, 2, "route")) return device.IsRouter ? new(IpRoute()) : new(Invalid);
        if (Is(t, 1, "vlan") && (t.Length == 2 || Is(t, 2, "brief"))) return device.IsSwitch ? new(VlanBrief()) : new(Invalid);
        if (Is(t, 1, "arp") || (Is(t, 1, "ip") && Is(t, 2, "arp"))) return new(Arp());
        if (Is(t, 1, "ip") && Is(t, 2, "protocols")) return device.IsRouter ? new(IpProtocols()) : new(Invalid);
        if (Is(t, 1, "ip") && Is(t, 2, "dhcp") && Is(t, 3, "binding")) return device.IsRouter ? new(DhcpBinding()) : new(Invalid);
        if (Is(t, 1, "ip") && Is(t, 2, "dhcp") && Is(t, 3, "pool")) return device.IsRouter ? new(DhcpPools()) : new(Invalid);
        if (Is(t, 1, "mac") && Is(t, 2, "address-table") || Is(t, 1, "mac-address-table")) return device.IsSwitch ? new(MacTable()) : new(Invalid);
        if (Is(t, 1, "cdp") && Is(t, 2, "neighbors")) return new(CdpNeighbors());
        if (device.IsRouter && (Is(t, 1, "access-lists") || (Is(t, 1, "ip") && Is(t, 2, "access-lists"))))
            return new(device.AccessLists.Count == 0 ? "% ACL tanımlı değil." : string.Join("\n", device.AccessLists.Select(a =>
                $"{(int.TryParse(a.Name, out var n) && n < 100 ? "Standard" : "Extended")} IP access list {a.Name}\n" +
                string.Join("\n", a.Entries.Select((e, k) => $"    {(k + 1) * 10} {e}")))));
        return t.Length == 1 ? new(Incomplete) : new(Invalid);
    }

    private string SpanningTree(int vlan)
    {
        var ports = engine.SpanningTree(device, vlan);
        var sb = new StringBuilder($"VLAN{vlan:0000}  Root: {ports.FirstOrDefault()?.Root ?? device.Hostname}\n");
        sb.AppendLine($"{"Port",-27}{"Role",-14}State");
        foreach (var p in ports) sb.AppendLine($"{p.Port,-27}{p.Role,-14}{p.State}");
        return sb.ToString();
    }

    private string InterfaceDetail(NetworkInterface i)
    {
        bool up = engine.IsInterfaceUp(device, i);
        var sb = new StringBuilder($"{i.Name} is {(!i.AdminUp ? "administratively down" : up ? "up" : "down")}, line protocol is {(up ? "up" : "down")}\n");
        if (i.MacAddress.Length > 0) sb.Append($"  Hardware address is {i.MacAddress}\n");
        if (i.Description is { } description) sb.Append($"  Description: {description}\n");
        if (i.TryGetIpv4(out _, out var mask)) sb.Append($"  Internet address is {i.IpAddress}/{IpMath.GetPrefixLength(mask)}\n");
        return sb.Append($"  {i.Duplex}-duplex, {i.BandwidthMbps}Mb/s").ToString();
    }

    private string InterfacesTrunk()
    {
        var sb = new StringBuilder($"{"Port",-27}{"Mode",-6}{"Encapsulation",-15}{"Status",-14}{"Native vlan",-13}Vlans allowed\n");
        foreach (var i in device.Interfaces.Where(i => i.PortMode == SwitchPortMode.Trunk))
            sb.Append($"{i.Name,-27}{"on",-6}{"802.1q",-15}{(engine.IsInterfaceUp(device, i) ? "trunking" : "not-trunking"),-14}{i.NativeVlanId,-13}{(i.TrunkAllowedVlans.Count == 0 ? "1-4094" : TopologyValidator.FormatVlanList(i.TrunkAllowedVlans))}\n");
        return sb.ToString().TrimEnd();
    }

    private string IpInterfaceBrief()
    {
        var sb = new StringBuilder($"{"Interface",-27}{"IP-Address",-16}{"OK?",-4}{"Method",-7}{"Status",-22}Protocol\n");
        foreach (var i in device.Interfaces.Where(i => i.Media is not (PortMedia.Console or PortMedia.Rs232)))
        {
            bool up = engine.IsInterfaceUp(device, i);
            string status = !i.AdminUp ? "administratively down" : up ? "up" : "down";
            sb.Append($"{i.Name,-27}{i.IpAddress ?? "unassigned",-16}{"YES",-4}{(i.IpAddress is null ? "unset" : "manual"),-7}{status,-22}{(up ? "up" : "down")}\n");
        }
        return sb.ToString().TrimEnd();
    }

    private string IpRoute()
    {
        var sb = new StringBuilder("Codes: L - local, C - connected, S - static, R - RIP, O - OSPF, D - EIGRP\n\n");
        var defaultRoute = device.StaticRoutes.FirstOrDefault(r => r.NetworkIp == "0.0.0.0" && r.SubnetMask == "0.0.0.0");
        var dynamicRoutes = engine.GetDynamicRoutes(device);
        var learned = dynamicRoutes.Where(r => r.Mask == 0).OrderBy(r => r.Source).FirstOrDefault();
        string? gateway = defaultRoute?.NextHopIp ?? defaultRoute?.ExitInterfaceName ?? (learned == null ? null : IpMath.FormatIpv4(learned.NextHop));
        sb.Append(gateway is null
            ? "Gateway of last resort is not set\n\n"
            : $"Gateway of last resort is {gateway} to network 0.0.0.0\n\n");

        var entries = new List<(uint Net, int Len, string Text)>();
        foreach (var i in device.Interfaces.Where(i => engine.IsInterfaceUp(device, i) && i.TryGetIpv4(out _, out _)))
        {
            i.TryGetIpv4(out var ip, out var mask);
            int len = IpMath.GetPrefixLength(mask);
            entries.Add((ip & mask, len, $"C    {IpMath.FormatIpv4(ip & mask)}/{len} is directly connected, {i.Name}"));
            entries.Add((ip, 32, $"L    {IpMath.FormatIpv4(ip)}/32 is directly connected, {i.Name}"));
        }
        foreach (var r in device.StaticRoutes)
        {
            if (!IpMath.TryParseIpv4(r.NetworkIp, out var net) || !IpMath.TryParseIpv4(r.SubnetMask, out var mask)) continue;
            int len = IpMath.GetPrefixLength(mask);
            string via = r.NextHopIp is not null ? $"via {r.NextHopIp}" : $"is directly connected, {r.ExitInterfaceName}";
            entries.Add((net, len, $"S{(len == 0 ? "*" : " ")}   {r.NetworkIp}/{len} [{r.AdminDistance}/0] {via}"));
        }
        foreach (var r in dynamicRoutes)
        {
            int len = IpMath.GetPrefixLength(r.Mask);
            string code = r.Source == RouteSource.Rip ? "R" : r.InterArea ? "O IA" : "O";
            if (len == 0) code += "*";
            entries.Add((r.Network, len, $"{code,-5}{IpMath.FormatIpv4(r.Network)}/{len} [{(int)r.Source}/{r.Metric}] via {IpMath.FormatIpv4(r.NextHop)}, {r.Egress.Name}"));
        }
        foreach (var e in entries.OrderBy(e => e.Net).ThenBy(e => e.Len)) sb.Append(e.Text).Append('\n');
        return sb.ToString().TrimEnd();
    }

    private string IpProtocols()
    {
        var sb = new StringBuilder();
        if (device.Rip is { } rip)
        {
            sb.Append($"Routing Protocol is \"rip\"\n  Version 2\n  Auto-summary: {rip.AutoSummary}\n  Routing for Networks:\n");
            foreach (var n in rip.Networks) sb.Append($"\t{n}\n");
            sb.Append($"  Passive: {string.Join(", ", rip.PassiveInterfaces)}\n  Default originate: {rip.OriginateDefault}\n");
            sb.Append("  Distance: (default is 120)\n\n");
        }
        if (device.Ospf is { } ospf)
        {
            sb.Append($"Routing Protocol is \"ospf {ospf.ProcessId}\"\n  Routing for Networks:\n");
            foreach (var n in ospf.Networks) sb.Append($"    {n}\n");
            sb.Append($"  Router ID: {SimulationEngine.RouterId(device)}\n  Reference bandwidth: {ospf.ReferenceBandwidth} Mbps\n  Passive: {string.Join(", ", ospf.PassiveInterfaces)}\n  Default originate: {ospf.OriginateDefault}{(ospf.AlwaysDefault ? " always" : "")}\n");
            sb.Append("  Distance: (default is 110)\n");
        }
        return sb.Length == 0 ? "% Dinamik yönlendirme protokolü yapılandırılmamış." : sb.ToString().TrimEnd();
    }

    private string DhcpBinding()
    {
        var leases = device.Services?.Leases ?? [];
        var sb = new StringBuilder($"{"IP address",-18}{"Client-ID/Hardware address",-30}{"Lease expiration",-24}Type\n");
        foreach (var l in leases) sb.Append($"{l.IpAddress,-18}{l.MacAddress,-30}{"--",-24}Automatic\n");
        return sb.ToString().TrimEnd();
    }

    private string DhcpPools()
    {
        var pools = device.Services?.DhcpPools ?? [];
        if (pools.Count == 0) return "% DHCP havuzu yok.";
        return string.Join("\n\n", pools.Select(p =>
        {
            int leased = device.Services!.Leases.Count(l => IpMath.TryParseIpv4(l.IpAddress, out var a) && IpMath.TryParseIpv4(p.StartIp, out var st)
                && IpMath.TryParseIpv4(p.SubnetMask, out var m) && IpMath.SameSubnet(a, st, m));
            var error = TopologyValidator.CheckDhcpPool(p);
            return $"Pool {p.PoolName} :\n Leased addresses               : {leased}\n Total addresses                : {p.MaxUsers}\n" +
                   $" Network                        : {(IpMath.TryParseIpv4(p.StartIp, out var s0) && IpMath.TryParseIpv4(p.SubnetMask, out var m0) ? IpMath.FormatIpv4(s0 & m0) + " " + p.SubnetMask : "(tanımsız)")}\n" +
                   $" Default router                 : {(string.IsNullOrEmpty(p.DefaultGateway) ? "-" : p.DefaultGateway)}\n DNS server                     : {p.DnsServer ?? "-"}" +
                   (error is null ? "" : $"\n % Havuz kullanılamıyor: {error}");
        }));
    }

    private string MacTable()
    {
        var sb = new StringBuilder("          Mac Address Table\n-------------------------------------------\n\nVlan    Mac Address       Type        Ports\n----    -----------       --------    -----\n");
        foreach (var (vlan, mac, port) in engine.GetMacTable(device)) sb.Append($"{vlan,4}    {mac.ToLowerInvariant(),-18}{"DYNAMIC",-12}{port}\n");
        return sb.ToString().TrimEnd();
    }

    private string CdpNeighbors()
    {
        var sb = new StringBuilder($"{"Device ID",-17}{"Local Intrfce",-22}{"Platform",-12}Port ID\n");
        foreach (var i in device.Interfaces)
        {
            if (project.FindLink(i.InterfaceId) is not { CableType: not CableType.Console } link) continue;
            if (project.FindInterfaceOwner(link.PeerOf(i.InterfaceId)) is not var (peer, pi) || !peer.Powered) continue;
            if (!(peer.IsRouter || peer.IsSwitch)) continue; // CDP yalnız Cisco ağ cihazlarında
            sb.Append($"{peer.Hostname,-17}{i.Name,-22}{peer.ModelCode,-12}{pi.Name}\n");
        }
        return sb.ToString().TrimEnd();
    }

    private string VlanBrief()
    {
        var vlans = new SortedDictionary<int, string> { [1] = "default" };
        foreach (var v in project.Vlans) vlans[v.VlanId] = v.VlanName;
        var access = device.Interfaces.Where(i => i.PortMode == SwitchPortMode.Access && i.Media != PortMedia.Console).ToList();
        foreach (var i in access) vlans.TryAdd(i.AccessVlanId, $"VLAN{i.AccessVlanId:0000}");

        var sb = new StringBuilder($"{"VLAN",-5}{"Name",-33}{"Status",-10}Ports\n{new string('-', 4)} {new string('-', 32)} {new string('-', 9)} {new string('-', 30)}\n");
        foreach (var (id, name) in vlans)
        {
            var ports = string.Join(", ", access.Where(i => i.AccessVlanId == id).Select(i => i.Name.Replace("FastEthernet", "Fa").Replace("GigabitEthernet", "Gig")));
            sb.Append($"{id,-5}{name,-33}{"active",-10}{ports}\n");
        }
        return sb.ToString().TrimEnd();
    }

    private string Arp()
    {
        var table = engine.GetArpTable(device);
        if (table.Count == 0) return "% ARP tablosu boş.";
        var sb = new StringBuilder($"{"Protocol",-10}{"Address",-17}{"Age (min)",-11}{"Hardware Addr",-19}Type\n");
        foreach (var (ip, mac) in table) sb.Append($"{"Internet",-10}{IpMath.FormatIpv4(ip),-17}{"0",-11}{mac,-19}ARPA\n");
        return sb.ToString().TrimEnd();
    }

    // ================= ping / traceroute =================

    private CliResult PingCommand(string[] t)
    {
        if (t.Length < 2) return new(Incomplete);
        if (!IpMath.TryParseIpv4(t[1], out var dst)) return new($"% Unrecognized host or address: {t[1]}");
        var events = new List<SimulationEvent>();
        var marks = new StringBuilder();
        int ok = 0;
        for (int n = 0; n < 5; n++)
        {
            var r = engine.Ping(device, dst);
            events.AddRange(r.Events.Select(e => e with { Time = e.Time + n * 1000 }));
            marks.Append(r.Success ? '!' : r.Message.Contains("unreachable") ? 'U' : '.');
            if (r.Success) ok++;
        }
        return new($"Type escape sequence to abort.\nSending 5, 100-byte ICMP Echos to {t[1]}, timeout is 2 seconds:\n{marks}\n" +
                   $"Success rate is {ok * 20} percent ({ok}/5)", Events: events);
    }

    private CliResult TraceCommand(string[] t)
    {
        if (t.Length < 2) return new(Incomplete);
        if (!IpMath.TryParseIpv4(t[1], out var dst)) return new($"% Unrecognized host or address: {t[1]}");
        var hops = engine.Traceroute(device, dst);
        var sb = new StringBuilder($"Type escape sequence to abort.\nTracing the route to {t[1]}\n\n");
        foreach (var h in hops) sb.Append($"  {h.Hop,-3}{h.Address ?? "*"}\n");
        return new(sb.ToString().TrimEnd());
    }

    // ================= reload =================

    /// <summary>Running-config silinir, startup-config (NVRAM) yeniden uygulanır.</summary>
    private void Reload()
    {
        device.Interfaces.RemoveAll(i => i.ParentInterfaceName is not null || i.Media == PortMedia.Svi);
        if (device.Type == DeviceType.SwitchL3) device.IpRoutingEnabled = false;
        foreach (var i in device.Interfaces)
        {
            i.IpAddress = i.SubnetMask = i.DefaultGateway = null;
            i.Description = null;
            i.DhcpEnabled = false;
            Ipv6.Clear(i);
            i.OspfCost = null;
            i.ClockRate = 0;
            i.SetSpeed(null);
            i.Duplex = DuplexMode.Auto;
            i.AdminUp = true;
            i.PortMode = device.IsSwitch ? SwitchPortMode.Access : SwitchPortMode.Routed;
            i.AccessVlanId = i.NativeVlanId = 1;
            i.TrunkAllowedVlans = new();
        }
        device.StaticRoutes.Clear();
        device.Ipv6Routes.Clear();
        device.AccessLists.Clear();
        device.RemoteAccount = device.StartupAccount;
        device.PortForwards.Clear();
        engine.ClearTranslations(device);
        foreach (var i in device.Interfaces) { i.NatSide = NatSide.None; i.NatOverloadAcl = null; }
        device.Rip = device.Ospf = null;
        bool l3 = device.Type == DeviceType.SwitchL3;
        if (device.IsRouter || l3) device.Services = null;
        foreach (var i in device.Interfaces) { i.AclIn = i.AclOut = null; i.HelperAddress = null; }
        Mode = CliMode.Privileged;
        if (device.StartupConfigText is not { } startup) return;

        var loader = new TerminalSession(device, project, engine) { Mode = CliMode.Config };
        var lines = startup.Split('\n').Select(l => l.Trim()).ToList();
        // Yönlendirme kapalı kaydedilmişse bile RIP/OSPF/ACL satırları kabul edilsin; asıl durum sonda uygulanır.
        if (l3) device.IpRoutingEnabled = true;
        foreach (var line in lines)
            if (line.Length > 0 && line != "!" && line != "end") loader.Execute(line);
        if (l3) device.IpRoutingEnabled = lines.Contains("ip routing");
    }
}
