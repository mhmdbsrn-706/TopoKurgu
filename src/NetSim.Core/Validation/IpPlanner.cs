using System.Text;
using NetSim.Core.Enums;
using NetSim.Core.Models;

namespace NetSim.Core.Validation;

public sealed record SubnetRow(string Network, int Prefix, string Vlan, string Gateway, int Used, long Capacity, string Members)
{
    public double Utilization => Capacity == 0 ? 0 : Math.Min(1.0, (double)Used / Capacity);
}

public sealed record IpConflict(string Ip, string Owners, string Suggestion, bool IsOverlap = false);

public sealed record IpAssignment(Device Device, NetworkInterface Interface, string Ip, string Mask, string? Gateway)
{
    public string Hostname => Device.Hostname;
    public string Port => Interface.Name;
}

public sealed record PlanReport(IReadOnlyList<SubnetRow> Subnets, IReadOnlyList<IpConflict> Conflicts, int UsedIps, int VlanCount);

/// <summary>Alt Alan 2 (IP &amp; VLAN Planner): alt ağ özeti, çakışma tespiti, otomatik adresleme.</summary>
public static class IpPlanner
{
    private sealed record Entry(Device Device, NetworkInterface Iface, uint Ip, uint Mask);

    private static List<Entry> Entries(Project p) =>
        p.Devices.SelectMany(d => d.Interfaces.Select(i => (d, i)))
            .Where(x => x.i.TryGetIpv4(out _, out _))
            .Select(x => { x.i.TryGetIpv4(out var ip, out var m); return new Entry(x.d, x.i, ip, m); })
            .ToList();

    public static PlanReport Analyze(Project p)
    {
        var entries = Entries(p);
        var used = entries.Select(e => e.Ip).ToHashSet();

        int? VlanOf(Entry entry)
        {
            if (entry.Iface.EncapsulationVlan is int tag) return tag;
            if (p.FindLink(entry.Iface.InterfaceId) is not { } link ||
                p.FindInterfaceOwner(link.PeerOf(entry.Iface.InterfaceId)) is not { } peer ||
                !peer.Device.IsSwitch || peer.Interface.PortMode != SwitchPortMode.Access) return null;
            return peer.Interface.AccessVlanId;
        }

        var subnets = entries
            .GroupBy(e => (Net: e.Ip & e.Mask, e.Mask))
            .OrderBy(g => g.Key.Net)
            .Select(g =>
            {
                int prefix = IpMath.GetPrefixLength(g.Key.Mask);
                var gw = g.FirstOrDefault(e => e.Device.IsRouter);
                long capacity = prefix >= 31 ? 1L << (32 - prefix) : (1L << (32 - prefix)) - 2;
                var vlansInSubnet = g.Select(VlanOf).OfType<int>().Distinct().ToArray();
                return new SubnetRow(
                    IpMath.FormatIpv4(g.Key.Net), prefix,
                    vlansInSubnet.Length == 1 ? vlansInSubnet[0].ToString() : "-",
                    gw is null ? "-" : IpMath.FormatIpv4(gw.Ip),
                    g.Count(), capacity,
                    string.Join(", ", g.Select(e => e.Device.Hostname)));
            })
            .ToList();

        var conflicts = entries
            .GroupBy(e => e.Ip)
            .Where(g => g.Count() > 1)
            .Select(g =>
            {
                var first = g.First();
                var free = FindFree(first.Ip & first.Mask, first.Mask, used);
                return new IpConflict(
                    IpMath.FormatIpv4(g.Key),
                    string.Join(", ", g.Select(e => $"{e.Device.Hostname} {e.Iface.Name}")),
                    free is uint f ? $"{g.Last().Device.Hostname} için boş adres: {IpMath.FormatIpv4(f)}" : "Alt ağda boş adres kalmadı.");
            })
            .ToList();

        // Aynı CIDR zaten tek satırda gruplanmıştır. İç içe geçen farklı blokları karşılaştır.
        for (int i = 0; i < subnets.Count; i++)
        {
            var a = subnets[i];
            IpMath.TryParseIpv4(a.Network, out var first);
            uint mask = uint.MaxValue << (32 - a.Prefix);
            foreach (var b in subnets.Skip(i + 1))
            {
                IpMath.TryParseIpv4(b.Network, out var second);
                if (second > (first | ~mask)) break;
                conflicts.Add(new IpConflict(b.Network, $"{a.Network}/{a.Prefix} ↔ {b.Network}/{b.Prefix}",
                    "Kesişen bloklardan birini VLSM ile yeniden planlayın ve ilgili arayüzlerin maskelerini kontrol edin.", true));
            }
        }

        var vlans = p.Vlans.Select(v => v.VlanId)
            .Concat(p.Devices.Where(d => d.IsSwitch).SelectMany(d => d.Interfaces).Where(i => i.PortMode == SwitchPortMode.Access).Select(i => i.AccessVlanId))
            .Concat(entries.Where(e => e.Iface.EncapsulationVlan is not null).Select(e => e.Iface.EncapsulationVlan!.Value))
            .Distinct().Count();

        return new PlanReport(subnets, conflicts, entries.Count, vlans);
    }

    /// <summary>
    /// IP'siz uç cihazlara, aynı yayın alanındaki router arayüzünün alt ağından boş adres + gateway önerir.
    /// Topolojiyi değiştirmez; <see cref="Apply"/> ile uygulanır.
    /// </summary>
    public static List<IpAssignment> AutoAssign(Project p)
    {
        var used = Entries(p).Select(e => e.Ip).ToHashSet();
        var result = new List<IpAssignment>();
        foreach (var host in p.Devices.Where(d => d.IsHost))
        {
            var nic = host.Interfaces.FirstOrDefault(i => i.Media == PortMedia.Copper);
            if (nic is null || nic.TryGetIpv4(out _, out _)) continue;
            var gw = L3Neighbors(p, nic).Select(x => x.Interface).FirstOrDefault(i => i.TryGetIpv4(out _, out _) && p.FindInterfaceOwner(i.InterfaceId)?.Device.IsRouter == true);
            if (gw is null || !gw.TryGetIpv4(out var gwIp, out var mask)) continue;
            if (FindFree(gwIp & mask, mask, used) is not uint ip) continue;
            used.Add(ip);
            result.Add(new IpAssignment(host, nic, IpMath.FormatIpv4(ip), gw.SubnetMask!, gw.IpAddress));
        }
        return result;
    }

    /// <summary>Yalnızca statik uç adreslerini değiştirir. Ağ geçitleri ve DHCP kiraları korunur.</summary>
    public static List<IpAssignment> ResolveDuplicates(Project p, IEnumerable<IpAssignment> pending)
    {
        var entries = Entries(p);
        var used = entries.Select(e => e.Ip).ToHashSet();
        foreach (var address in pending.Select(a => a.Ip)
            .Concat(entries.Select(e => e.Iface.DefaultGateway))
            .Concat(p.Devices.SelectMany(d => d.Services?.Leases.Select(l => l.IpAddress) ?? [])))
            if (IpMath.TryParseIpv4(address, out var ip)) used.Add(ip);
        var result = new List<IpAssignment>();
        foreach (var group in entries.GroupBy(e => e.Ip).Where(g => g.Count() > 1))
        {
            bool Movable(Entry e) => e.Device.Type is DeviceType.Pc or DeviceType.Laptop && !e.Iface.DhcpEnabled;
            foreach (var e in group.OrderBy(Movable).Skip(1).Where(Movable))
            {
                if (FindFree(e.Ip & e.Mask, e.Mask, used) is not uint free || !IpMath.IsUsableHostIp(free, e.Mask)) continue;
                used.Add(free);
                result.Add(new IpAssignment(e.Device, e.Iface, IpMath.FormatIpv4(free), e.Iface.SubnetMask!, e.Iface.DefaultGateway));
            }
        }
        return result;
    }

    public static void Apply(IEnumerable<IpAssignment> assignments)
    {
        foreach (var a in assignments)
        {
            a.Interface.IpAddress = a.Ip;
            a.Interface.SubnetMask = a.Mask;
            a.Interface.DefaultGateway = a.Gateway;
        }
    }

    public static uint? FindFree(uint network, uint mask, IReadOnlySet<uint> used)
    {
        if (IpMath.GetPrefixLength(mask) >= 31) return null;
        uint broadcast = network | ~mask;
        for (uint ip = network + 1; ip < broadcast; ip++)
            if (!used.Contains(ip)) return ip;
        return null;
    }

    /// <summary>Bir porttan çıkan çerçevenin (VLAN kurallarıyla) ulaşabildiği L3 arayüzleri.</summary>
    public static List<(Device Device, NetworkInterface Interface)> L3Neighbors(Project p, NetworkInterface start)
    {
        var result = new List<(Device, NetworkInterface)>();
        var seen = new HashSet<(Guid, int?)>();
        var queue = new Queue<(Guid IfaceId, int? Tag)>();
        queue.Enqueue((start.InterfaceId, null));

        while (queue.TryDequeue(out var cur))
        {
            var link = p.FindLink(cur.IfaceId);
            if (link is null || link.CableType == CableType.Console) continue;
            if (p.FindInterfaceOwner(link.PeerOf(cur.IfaceId)) is not { } peer) continue;
            var (dev, ingress) = peer;

            if (dev.Type == DeviceType.Hub)
            {
                if (!seen.Add((dev.DeviceId, cur.Tag))) continue;
                foreach (var port in dev.Interfaces.Where(i => i != ingress)) queue.Enqueue((port.InterfaceId, cur.Tag));
            }
            else if (dev.IsSwitch)
            {
                int vlan;
                if (ingress.PortMode == SwitchPortMode.Trunk)
                {
                    vlan = cur.Tag ?? ingress.NativeVlanId;
                    if (!ingress.AllowsVlan(vlan)) continue;
                }
                else
                {
                    if (cur.Tag is not null) continue;
                    vlan = ingress.AccessVlanId;
                }
                if (!seen.Add((dev.DeviceId, vlan))) continue;
                foreach (var port in dev.Interfaces.Where(i => i != ingress))
                {
                    if (port.PortMode == SwitchPortMode.Trunk && port.AllowsVlan(vlan))
                        queue.Enqueue((port.InterfaceId, vlan == port.NativeVlanId ? null : vlan));
                    else if (port.PortMode != SwitchPortMode.Trunk && port.AccessVlanId == vlan)
                        queue.Enqueue((port.InterfaceId, null));
                }
            }
            else
            {
                var l3 = cur.Tag is int t
                    ? dev.Interfaces.FirstOrDefault(i => i.ParentInterfaceName == ingress.Name && i.EncapsulationVlan == t)
                    : ingress;
                if (l3 is not null) result.Add((dev, l3));
            }
        }
        return result;
    }

    public static string ToCsv(IEnumerable<SubnetRow> rows, Func<string, string>? translate = null)
    {
        var sb = new StringBuilder(translate?.Invoke("Ağ,Önek,VLAN,Ağ geçidi,Kullanılan,Kapasite,Kullanım,Üyeler") ?? "Network,Prefix,VLAN,Gateway,Used,Capacity,Utilization,Members").Append('\n');
        foreach (var r in rows)
            sb.Append($"{r.Network},/{r.Prefix},{r.Vlan},{r.Gateway},{r.Used},{r.Capacity},{r.Utilization:P0},\"{r.Members.Replace("\"", "\"\"")}\"\n");
        return sb.ToString();
    }
}
