using NetSim.Core.Enums;
using NetSim.Core.Models;
using NetSim.Core.Validation;

namespace NetSim.Core.Simulation;

public sealed record OsiLayer(int Number, string Name, string Detail, bool Active);

public sealed record OsiReport(
    string AtDevice, string FromDevice, string Summary,
    IReadOnlyList<OsiLayer> InLayers, IReadOnlyList<OsiLayer>? OutLayers, IReadOnlyList<string> Decisions);

/// <summary>
/// Alt Alan 6 (PDU Information / OSI Model). Cihazın çalıştığı en üst katmanın üstü pasif (gri) gösterilir:
/// switch/hub L2, router L3, uç cihaz L7.
/// </summary>
public static class OsiAnalyzer
{
    private static readonly string[] Names = ["", "Fiziksel", "Veri Bağlantı", "Ağ", "Taşıma", "Oturum", "Sunum", "Uygulama"];

    public static SimulationEvent? NextTransmission(IReadOnlyList<SimulationEvent> events, int index)
    {
        var e = events[index];
        // ARP çözümlemesi, yönlendirilen IP paketinin çıkışından önce gerçekleşebilir.
        foreach (var next in events.Skip(index + 1))
        {
            if (next.FromDevice != e.AtDevice || next.Time < e.Time || next.Protocol != e.Protocol) continue;
            if (e.Frame is not { } input || next.Frame is not { } output || input.Id == output.Id) return next;
            if (input.Arp is { IsRequest: true } query && output.Arp is { IsRequest: false } reply &&
                query.SenderIp == reply.TargetIp && query.TargetIp == reply.SenderIp) return next;
            if (input.Ip6 is { } a6 && output.Ip6 is { } b6 && a6.Seq == b6.Seq &&
                (b6 == (a6 with { HopLimit = a6.HopLimit - 1 }) || a6.Source == b6.Target && a6.Target == b6.Source)) return next;
            if (input.Ip is not { } ip || output.Ip is not { } packet) continue;
            if (packet == (ip with { Ttl = ip.Ttl - 1 })) return next;
            if (ip.Src == packet.Dst && ip.Dst == packet.Src &&
                (ip.App != null || ip.Kind == IcmpKind.EchoRequest && packet.Kind == IcmpKind.EchoReply && ip.Seq == packet.Seq)) return next;
            if (ip.App is DhcpMessage a && packet.App is DhcpMessage b && a.ClientMac == b.ClientMac) return next;
        }
        return null;
    }

    public static OsiReport Analyze(Project project, IReadOnlyList<SimulationEvent> events, int index)
    {
        var e = events[index];
        var dev = project.FindDevice(e.AtDevice);
        int top = dev is null ? 7 : dev.IsSwitch || dev.Type == DeviceType.Hub ? 2 : dev.IsRouter ? 3 : 7;

        var outEvent = NextTransmission(events, index);
        string? outPort = outEvent is null ? null : EgressPort(project, outEvent);

        var inLayers = Layers(e.Frame, e.InPort, top);
        var outLayers = outEvent is null ? null : Layers(outEvent.Frame, outPort, top);
        return new OsiReport(e.AtDevice, e.FromDevice, e.Info, inLayers, outLayers, Decisions(dev, e, outEvent, outPort));
    }

    private static string? EgressPort(Project project, SimulationEvent outEvent)
    {
        var peer = project.FindDevice(outEvent.AtDevice)?.FindInterface(outEvent.InPort ?? "");
        if (peer is null || project.FindLink(peer.InterfaceId) is not { } link) return null;
        return project.FindInterfaceOwner(link.PeerOf(peer.InterfaceId))?.Interface.Name;
    }

    private static List<OsiLayer> Layers(Frame? f, string? port, int top)
    {
        string l7 = "", l4 = "", l3 = "", l2 = "", l1 = $"Port: {port ?? "?"}";
        if (f is not null)
        {
            l2 = port?.StartsWith("Serial", StringComparison.OrdinalIgnoreCase) == true
                ? "HDLC çerçevesi (noktadan noktaya)"
                : $"Ethernet II  Src MAC: {f.SrcMac}  Dst MAC: {f.DstMac}{(f.Vlan is int v ? $"  802.1Q VLAN {v}" : "")}";
            if (f.Arp is { } a)
                l3 = $"ARP {(a.IsRequest ? "Request" : "Reply")}  Sender: {IpMath.FormatIpv4(a.SenderIp)}  Target: {IpMath.FormatIpv4(a.TargetIp)}";
            else if (f.Ip6 is { } v6)
            {
                l3 = $"IPv6 {v6.Source} → {v6.Target} | {v6.Kind} | Hop Limit {v6.HopLimit}";
                if (v6.App is { } app)
                {
                    l4 = $"{app.Transport} • {app.SrcPort} → {app.DstPort}";
                    l7 = SimulationEngine.Describe(f).Info;
                }
            }
            else if (f.Ip is { } p)
            {
                l3 = $"IPv4  Src: {IpMath.FormatIpv4(p.Src)}  Dst: {IpMath.FormatIpv4(p.Dst)}  TTL: {p.Ttl}" + (p.App is null ? $"  ICMP {p.Kind}" : "");
                if (p.App is { } app)
                {
                    l4 = $"{app.Transport}  Src Port: {app.SrcPort}  Dst Port: {app.DstPort}";
                    l7 = SimulationEngine.Describe(f).Info;
                }
            }
        }
        if ((f?.Ip?.App ?? f?.Ip6?.App) is TcpProbe tcp)
        {
            l4 = tcp.Summary;
            l7 = "";
        }
        string[] detail = ["", l1, l2, l3, l4, "", "", l7];
        return Enumerable.Range(1, 7).Reverse()
            .Select(n => new OsiLayer(n, $"Katman {n}: {Names[n]}", detail[n], n <= top && detail[n].Length > 0))
            .ToList();
    }

    private static List<string> Decisions(Device? dev, SimulationEvent e, SimulationEvent? outEvent, string? outPort)
    {
        var list = new List<string> { $"1. Çerçeve {e.InPort} portundan alındı (kaynak: {e.FromDevice})." };
        void Add(string s) => list.Add($"{list.Count + 1}. {s}");
        var f = e.Frame;
        if (dev is null || f is null) return list;

        if (dev.Type == DeviceType.Hub) { Add("Hub katman 1 cihazıdır: sinyal geldiği port hariç tüm portlara tekrarlanır."); return list; }
        if (dev.IsSwitch)
        {
            Add($"Kaynak MAC {f.SrcMac} MAC tablosuna {e.InPort} portu için öğrenildi.");
            Add(f.DstMac == Frame.Broadcast
                ? "Hedef MAC broadcast: çerçeve aynı VLAN'daki diğer tüm portlara flood edildi."
                : outEvent is null ? "Çerçeve iletilmedi (VLAN uyuşmazlığı ya da hedef aynı portta)."
                : $"Hedef MAC {f.DstMac} için çıkış portu {outPort} (MAC tablosu ya da flood).");
            return list;
        }

        bool mine(uint ip) => dev.Interfaces.Any(i => i.TryGetIpv4(out var a, out _) && a == ip);
        if (f.Arp is { } arp)
        {
            Add(mine(arp.TargetIp)
                ? arp.IsRequest ? "ARP hedefi bu cihaz: gönderen ARP tablosuna eklendi, ARP Reply gönderildi." : "ARP Reply alındı: ARP tablosu güncellendi, bekleyen paketler gönderildi."
                : "ARP hedefi bu cihaz değil: çerçeve düşürüldü (ARP broadcast router sınırını geçmez).");
            return list;
        }
        if (f.Ip6 is { } v6)
        {
            Add(outEvent?.Frame?.Ip6 is { } sent && sent.HopLimit == v6.HopLimit - 1
                ? $"IPv6 yönlendirme • {outPort} • Hop Limit {v6.HopLimit} → {sent.HopLimit}"
                : $"IPv6 {v6.Kind} • {v6.Target} • {outEvent?.Frame?.Ip6?.Kind.ToString() ?? "İletim yok"}");
            return list;
        }
        if (f.Ip is not { } p) return list;
        if (p.Dst == 0xFFFFFFFF || mine(p.Dst))
        {
            Add("Hedef IP bu cihaza ait (ya da broadcast): paket üst katmanlara çıkarıldı.");
            Add(p.App switch
            {
                ServiceMessage m => $"{m.Protocol} {m.Operation} • {m.Status ?? outEvent?.Info ?? "Yanıt yok"}",
                DhcpMessage { Op: DhcpOp.Discover or DhcpOp.Request } => dev.Services?.DhcpEnabled == true ? "DHCP sunucusu isteği işledi ve yanıt gönderdi." : "DHCP servisi kapalı: istek yok sayıldı.",
                DhcpMessage d => $"DHCP istemcisi {d.Op} mesajını işledi.",
                DnsMessage { IsResponse: false } => dev.Services?.DnsEnabled == true ? "DNS sunucusu kayıtları arayıp yanıt gönderdi." : "DNS servisi kapalı: sorgu yanıtsız kaldı.",
                HttpMessage { IsResponse: false } => dev.Services?.HttpEnabled == true ? "HTTP sunucusu sayfayı (200 OK) gönderdi." : "HTTP servisi kapalı: istek yanıtsız kaldı.",
                null when p.Kind == IcmpKind.EchoRequest => "ICMP Echo Request: Echo Reply üretildi.",
                _ => "Yanıt, isteği yapan uygulamaya teslim edildi.",
            });
            return list;
        }
        if (!dev.IsRouter) { Add("Hedef IP bu cihaza ait değil: paket düşürüldü."); return list; }
        Add($"Hedef {IpMath.FormatIpv4(p.Dst)} bu router'a ait değil; TTL {p.Ttl} → {p.Ttl - 1}.");
        Add(outEvent is null
            ? "Uygun rota yok ya da TTL bitti: paket düşürüldü (ICMP hata mesajı üretilmiş olabilir)."
            : $"Yönlendirme tablosu (Longest Prefix Match) çıkış arayüzü olarak {outPort} seçti; L2 başlığı yeniden yazıldı.");
        return list;
    }
}
