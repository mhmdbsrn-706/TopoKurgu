using NetSim.Core.Enums;
using NetSim.Core.Models;
using NetSim.Core.Validation;

namespace NetSim.Core.Simulation;

public enum IcmpKind { EchoRequest, EchoReply, DestinationUnreachable, TimeExceeded }
public enum DhcpOp { Discover, Offer, Request, Ack }

/// <summary>Uygulama katmanı yükü (L7) ve taşıma portları (L4).</summary>
public abstract record AppMessage(ProtocolType Protocol, int SrcPort, int DstPort)
{
    public string Transport => Protocol is ProtocolType.Http or ProtocolType.Tcp or ProtocolType.Ftp or ProtocolType.Pop3 or ProtocolType.Smtp or ProtocolType.Print ? "TCP" : "UDP";
}

/// <summary>RelayIp ≠ 0: mesaj bir relay (ip helper-address) üzerinden geçiyor (giaddr).</summary>
public sealed record DhcpMessage(DhcpOp Op, string ClientMac, uint YourIp = 0, uint Mask = 0, uint Gateway = 0, uint Dns = 0, uint ServerIp = 0, uint RelayIp = 0)
    : AppMessage(ProtocolType.Dhcp, Op is DhcpOp.Discover or DhcpOp.Request ? 68 : 67, Op is DhcpOp.Discover or DhcpOp.Request ? 67 : 68);

public sealed record DnsMessage(bool IsResponse, string Name, uint? Answer = null, bool Query6 = false, string? Answer6 = null)
    : AppMessage(ProtocolType.Dns, IsResponse ? 53 : 1025, IsResponse ? 1025 : 53);

public sealed record HttpMessage(bool IsResponse, string Host, int Status = 0, string Body = "")
    : AppMessage(ProtocolType.Http, IsResponse ? 80 : 1025, IsResponse ? 1025 : 80);

/// <summary>App null ise paket ICMP'dir (Kind geçerli).</summary>
public sealed record IpPacket(uint Src, uint Dst, int Ttl, IcmpKind Kind, int Seq, AppMessage? App = null);
public sealed record ArpMessage(bool IsRequest, uint SenderIp, string SenderMac, uint TargetIp);

/// <summary>Kopyalar (flood) aynı Id'yi taşır; L2 döngü kesicisi bunu kullanır.</summary>
public sealed record Frame(Guid Id, string SrcMac, string DstMac, int? Vlan, ArpMessage? Arp, IpPacket? Ip)
{
    public Ipv6Packet? Ip6 { get; init; }
    public const string Broadcast = "FF:FF:FF:FF:FF:FF";
}

/// <summary>Bir çerçevenin bir cihaza varışı. Frame/InPort PDU Information (OSI) için tutulur.</summary>
public sealed record SimulationEvent(double Time, string AtDevice, string FromDevice, ProtocolType Protocol, string Info, Frame? Frame = null, string? InPort = null);
public sealed record PingResult(bool Success, string Message, int? ReplyTtl, uint? RespondedBy, IReadOnlyList<SimulationEvent> Events);
public sealed record ServiceResult(bool Success, string Message, IReadOnlyList<SimulationEvent> Events, uint? Address = null, string? Body = null);
public sealed record TraceHop(int Hop, string? Address);
/// <summary>RIP/OSPF ile öğrenilmiş rota (Source: Rip ya da Ospf).</summary>
public sealed record DynamicRoute(RouteSource Source, uint Network, uint Mask, uint NextHop, NetworkInterface Egress, int Metric, bool InterArea = false);

/// <summary>
/// Ayrık olay simülatörü: ARP, L2 MAC öğrenme/VLAN flood, L3 LPM yönlendirme, TTL, ICMP, DHCP (DORA), DNS, HTTP.
/// ARP/MAC/DNS tabloları çalıştırmalar arasında korunur; topoloji değişince <see cref="ResetTables"/> çağrılmalı.
/// </summary>
public sealed partial class SimulationEngine(Project project)
{
    private const uint BroadcastIp = 0xFFFFFFFF;

    private sealed record Delivery(Device Device, NetworkInterface Ingress, Frame Frame, Device From);

    private readonly PriorityQueue<Delivery, (double Time, long Order)> _queue = new();
    private readonly Dictionary<Guid, Dictionary<uint, string>> _arp = new();
    private readonly Dictionary<Guid, Dictionary<(int Vlan, string Mac), Guid>> _mac = new();
    private readonly Dictionary<Guid, Dictionary<string, uint>> _dnsCache = new();
    private readonly Dictionary<(Guid Device, uint NextHop), List<(NetworkInterface Egress, IpPacket Packet)>> _pending = new();
    private readonly HashSet<(Guid Frame, Guid Device)> _seenL2 = new();
    private readonly List<SimulationEvent> _events = new();
    private double _now;
    private long _order;
    private int _processed;
    private int _seq;
    private (Guid Device, int Seq) _awaiting;
    private IpPacket? _answer;
    private string? _dropReason;

    public IReadOnlyDictionary<uint, string> GetArpTable(Device device) =>
        _arp.TryGetValue(device.DeviceId, out var t) ? t : new Dictionary<uint, string>();

    /// <summary>Switch MAC tablosu: (VLAN, MAC) → port adı.</summary>
    public IReadOnlyList<(int Vlan, string Mac, string Port)> GetMacTable(Device device) =>
        _mac.TryGetValue(device.DeviceId, out var t)
            ? t.Select(kv => (kv.Key.Vlan, kv.Key.Mac, device.Interfaces.FirstOrDefault(i => i.InterfaceId == kv.Value)?.Name ?? "?"))
                .OrderBy(e => e.Vlan).ThenBy(e => e.Mac).ToList()
            : [];

    /// <summary>Cihazın RIP/OSPF ile öğrendiği rotalar (show ip route, Inspect).</summary>
    public IReadOnlyList<DynamicRoute> GetDynamicRoutes(Device device)
    {
        Index();
        return DynamicRoutes(device);
    }

    public void ResetTables() { _arp.Clear(); _mac.Clear(); _dnsCache.Clear(); _pat.Clear(); }

    // ================= Genel API =================

    public PingResult Ping(Device source, uint dstIp, int ttl = Limits.DefaultTtl)
    {
        Begin(source);
        if (!source.Powered) return Done(false, "Cihaz kapalı.");
        if (OwnsIp(source, dstIp)) return Done(true, $"Reply from {Fmt(dstIp)}: TTL={ttl}", ttl);
        if (!TryRoute(source, dstIp, out var egress, out var nextHop) || !egress.TryGetIpv4(out var srcIp, out _))
            return Done(false, source.IsRouter ? "Destination host unreachable." : "Request timed out.");

        Send(source, egress, nextHop, new IpPacket(srcIp, dstIp, ttl, IcmpKind.EchoRequest, _awaiting.Seq));
        Run();

        return _answer switch
        {
            { App: null, Kind: IcmpKind.EchoReply } a => Done(true, $"Reply from {Fmt(a.Src)}: TTL={a.Ttl}", a.Ttl),
            { App: null, Kind: IcmpKind.DestinationUnreachable } a => Done(false, $"Reply from {Fmt(a.Src)}: Destination host unreachable."),
            { App: null, Kind: IcmpKind.TimeExceeded } a => Done(false, $"Reply from {Fmt(a.Src)}: TTL expired in transit."),
            _ => Done(false, "Request timed out."),
        };
    }

    public IReadOnlyList<TraceHop> Traceroute(Device source, uint dstIp, int maxHops = 30)
    {
        var hops = new List<TraceHop>();
        for (int ttl = 1; ttl <= maxHops; ttl++)
        {
            var r = Ping(source, dstIp, ttl);
            hops.Add(new TraceHop(ttl, r.RespondedBy is uint a ? Fmt(a) : null));
            if (_answer is not { App: null, Kind: IcmpKind.TimeExceeded }) break;
        }
        return hops;
    }

    /// <summary>DHCP DORA: Discover → Offer → Request → Ack. Ack gelince istemcinin IP/maske/gateway/DNS'i güncellenir.</summary>
    public ServiceResult RenewDhcp(Device client, NetworkInterface? selected = null)
    {
        Begin(client);
        var nic = selected ?? HostNic(client);
        if (nic is null || !client.Interfaces.Contains(nic) || !client.Powered) return Svc(false, "DHCP istemcisi için arayüz yok veya cihaz kapalı.");
        if (!IsInterfaceUp(client, nic)) return Svc(false, "DHCP request failed: link down.");
        SendDhcp(client, nic, new DhcpMessage(DhcpOp.Discover, nic.MacAddress));
        Run();
        return _answer?.App is DhcpMessage { Op: DhcpOp.Ack } ack
            ? Svc(true, $"DHCP ile {Fmt(ack.YourIp)} adresi alındı.", ack.YourIp)
            : Svc(false, "DHCP request failed.");
    }

    /// <summary>DNS çözümleme: yerel önbellek → DNS sunucusu (A/CNAME) → NXDOMAIN.</summary>
    public ServiceResult Resolve(Device client, string name)
    {
        Begin(client);
        return ResolveInternal(client, name);
    }

    /// <summary>Basit Web Browser: ad çözümleme + HTTP GET.</summary>
    public ServiceResult Browse(Device client, string target)
    {
        Begin(client);
        var host = target.Trim();
        foreach (var scheme in new[] { "http://", "https://" })
            if (host.StartsWith(scheme, StringComparison.OrdinalIgnoreCase)) host = host[scheme.Length..];
        host = host.Split('/')[0];
        if (host.Length == 0) return Svc(false, "Adres girin.");

        if (Ipv6.Address(host.Trim('[', ']')) is { } ip6)
        {
            if (Handshake(client, 0, ip6, 80) is { } error6) return Svc(false, error6);
            NextExchange(client);
            if (!SendApp6(client, ip6, new HttpMessage(false, ip6))) return Svc(false, "IPv6 rotası bulunamadı.");
            return _answer6?.App is HttpMessage { IsResponse: true } web
                ? Svc(true, "HTTP 200 OK", body: web.Body) : Svc(false, "HTTP yanıt vermedi.");
        }
        int webPort = 80;
        int colon = host.IndexOf(':');
        if (colon >= 0)
        {
            if (!int.TryParse(host[(colon + 1)..], out webPort) || webPort is < 1 or > 65535) return Svc(false, "Geçersiz HTTP portu.");
            host = host[..colon];
        }
        var resolved = ResolveInternal(client, host);
        if (!resolved.Success) return resolved with { Message = $"Host Name Unresolved ({resolved.Message})" };

        NextExchange(client);
        if (Handshake(client, resolved.Address!.Value, null, webPort) is { } error) return Svc(false, error);
        NextExchange(client);
        if (!SendApp(client, resolved.Address.Value, new HttpMessage(false, host) { DstPort = webPort })) return Svc(false, "Request Timeout");
        Run();
        return _answer?.App is HttpMessage { IsResponse: true } h
            ? Svc(true, $"HTTP {h.Status} OK", resolved.Address, h.Body)
            : Svc(false, "Request Timeout");
    }

    /// <summary>TCP port yoklaması (telnet/ACL testi). Başarısızsa mesaj ACL düşürmesini belirtir.</summary>
    public ServiceResult TcpConnect(Device client, uint dst, int port)
    {
        Begin(client);
        if (!client.Powered) return Svc(false, "Cihaz kapalı.");
        return Handshake(client, dst, null, port) is { } error
            ? Svc(false, error) : Svc(true, $"{Fmt(dst)}:{port} bağlantısı açıldı.", dst);
    }

    /// <summary>Son işlemde bir ACL paketi düşürdüyse nedeni.</summary>
    public string? LastDropReason => _dropReason;

    /// <summary>Dışarıdan (CLI/değerlendirme) çağrı: topoloji değişmiş olabilir, indeks tazelenir.</summary>
    public bool IsInterfaceUp(Device dev, NetworkInterface i)
    {
        Index();
        return Up(dev, i);
    }

    private bool Up(Device dev, NetworkInterface i)
    {
        if (!dev.Powered || !i.AdminUp) return false;
        if (i.Media == PortMedia.Svi) return SviActive(dev, i);
        var port = i.ParentInterfaceName is { } p ? dev.FindInterface(p) : i;
        if (port is null || !port.AdminUp) return false;
        return _linkOf.TryGetValue(port.InterfaceId, out var link) && Forwarding(link);
    }

    // Performans: Project.FindLink/FindInterfaceOwner lineer tarar; her işlem başında bir kez indekslenir.
    private readonly Dictionary<Guid, Link> _linkOf = new();
    private readonly Dictionary<Guid, (Device Device, NetworkInterface Interface)> _ownerOf = new();
    private readonly Dictionary<Guid, bool> _linkForwarding = new();

    private void Index()
    {
        RackState.Layout(project);
        _linkOf.Clear(); _ownerOf.Clear(); _linkForwarding.Clear(); _dynamic = null;
        foreach (var d in project.Devices)
            foreach (var i in d.Interfaces) _ownerOf[i.InterfaceId] = (d, i);
        foreach (var l in project.Links) _linkOf[l.SourceInterfaceId] = _linkOf[l.TargetInterfaceId] = l;
        ResetBridges();
    }

    private bool Forwarding(Link link)
    {
        if (!_linkForwarding.TryGetValue(link.LinkId, out var up))
            _linkForwarding[link.LinkId] = up = link.CableType != CableType.Console // konsol kablosu veri taşımaz
                && CableCompatibility.IsForwarding(CableCompatibility.EvaluateLink(project, link));
        return up;
    }

    public static NetworkInterface? HostNic(Device d) => d.Interfaces.FirstOrDefault(i => i.Media == PortMedia.Copper);

    // ================= Çalıştırma =================

    private void Begin(Device source)
    {
        _events.Clear();
        _now = 0;
        Index();
        NextExchange(source);
    }

    /// <summary>Aynı kullanıcı işleminde yeni istek/yanıt (olaylar ve zaman sürer).</summary>
    private void NextExchange(Device source)
    {
        _pending6.Clear();
        _answer6 = null;
        _pending.Clear(); _seenL2.Clear(); _queue.Clear();
        _processed = 0;
        _answer = null;
        _dropReason = null;
        _awaiting = (source.DeviceId, ++_seq);
    }

    private PingResult Done(bool ok, string message, int? ttl = null) =>
        new(ok, message, ttl, _answer?.Src, _events.ToList());

    private ServiceResult Svc(bool ok, string message, uint? address = null, string? body = null) =>
        new(ok, message, _events.ToList(), address, body);

    private void Run()
    {
        while (_queue.TryDequeue(out var d, out var prio))
        {
            if (++_processed > Limits.MaxEventsPerSimulation)
            {
                _queue.Clear();
                _events.Add(new(_now, d.Device.Hostname, d.From.Hostname, ProtocolType.Icmp, "Olay limiti aşıldı; simülasyon durduruldu."));
                return;
            }
            _now = prio.Time;
            Log(d);
            Process(d);
        }
    }

    private void Process(Delivery d)
    {
        var dev = d.Device;
        if (!dev.Powered || !d.Ingress.AdminUp) return;
        if (dev.Type == DeviceType.Hub)
        {
            if (!_seenL2.Add((d.Frame.Id, dev.DeviceId))) return;
            foreach (var p in dev.Interfaces.Where(p => p != d.Ingress)) Transmit(dev, p, d.Frame);
        }
        else if (dev.IsSwitch) SwitchFrame(dev, d.Ingress, d.Frame);
        else ReceiveL3(dev, d.Ingress, d.Frame);
    }

    // ================= L2 =================

    private void SwitchFrame(Device dev, NetworkInterface ingress, Frame frame)
    {
        if (Incoming(ingress, frame.Vlan) is not int vlan || !OpenPort(ingress, vlan)) return;
        if (!_seenL2.Add((frame.Id, dev.DeviceId))) return;
        var table = TableOf(_mac, dev.DeviceId);
        table[(vlan, frame.SrcMac)] = ingress.InterfaceId;
        if (dev.Type == DeviceType.SwitchL3 && dev.Interfaces.FirstOrDefault(i =>
                i.Media == PortMedia.Svi && i.AccessVlanId == vlan && i.AdminUp) is { } svi
            && (frame.DstMac == svi.MacAddress || frame.DstMac == Frame.Broadcast) && SviActive(dev, svi))
        {
            ReceiveL3(dev, svi, frame with { Vlan = null });
            if (frame.DstMac == svi.MacAddress) return;
        }
        BridgeFrame(dev, ingress, vlan, frame);
    }

    private void BridgeFrame(Device dev, NetworkInterface? ingress, int vlan, Frame frame)
    {
        if (frame.DstMac != Frame.Broadcast && TableOf(_mac, dev.DeviceId).TryGetValue((vlan, frame.DstMac), out var outId)
            && _ownerOf.TryGetValue(outId, out var learned) && learned.Device == dev && OpenPort(learned.Interface, vlan))
        {
            if (learned.Interface != ingress) Transmit(dev, learned.Interface, frame with { Vlan = Tag(learned.Interface, vlan) });
            return;
        }
        foreach (var port in dev.Interfaces)
            if (port != ingress && OpenPort(port, vlan)) Transmit(dev, port, frame with { Vlan = Tag(port, vlan) });
    }

    // ================= L3 (host, sunucu, router) =================

    private void ReceiveL3(Device dev, NetworkInterface port, Frame frame)
    {
        var iface = frame.Vlan is int v
            ? dev.Interfaces.FirstOrDefault(i => i.ParentInterfaceName == port.Name && i.EncapsulationVlan == v)
            : port;
        if (iface is null || !iface.AdminUp) return;

        if (frame.Ip6 is { } ip6) { Receive6(dev, port, iface, frame, ip6); return; }
        if (!iface.TryGetIpv4(out var myIp, out _))
        {
            // IP'si olmayan DHCP istemcisi yalnız kendisine/broadcast gelen DHCP yanıtlarını kabul eder.
            if (frame.Ip is { App: DhcpMessage dhcp } p && (frame.DstMac == port.MacAddress || frame.DstMac == Frame.Broadcast))
                DhcpClient(dev, iface, p, dhcp);
            return;
        }
        string myMac = port.MacAddress;

        if (frame.Arp is { } arp)
        {
            if (arp.TargetIp != myIp) return; // ARP broadcast router sınırını geçmez
            TableOf(_arp, dev.DeviceId)[arp.SenderIp] = arp.SenderMac;
            if (arp.IsRequest)
                Transmit(dev, port, new Frame(Guid.NewGuid(), myMac, arp.SenderMac, frame.Vlan, new ArpMessage(false, myIp, myMac, arp.SenderIp), null));
            else
                Flush(dev, arp.SenderIp);
            return;
        }

        if (frame.Ip is not { } pkt) return;
        if (port.Media != PortMedia.Serial && frame.DstMac != myMac && frame.DstMac != Frame.Broadcast) return;
        if (dev.IsRouter && !AclAllows(dev, iface, iface.AclIn, "in", pkt)) return;
        var original = pkt;
        if (dev.IsRouter) pkt = NatIncoming(dev, iface, pkt);

        if (pkt.Dst == BroadcastIp || OwnsIp(dev, pkt.Dst))
        {
            if (pkt.App is DhcpMessage { Op: DhcpOp.Offer or DhcpOp.Ack } lease && Awaiting(dev, pkt))
                DhcpClient(dev, iface, pkt, lease);
            else if (pkt.App is { } app) HandleApp(dev, port, frame, myIp, pkt, app);
            else if (pkt.Kind == IcmpKind.EchoRequest)
                Originate(dev, new IpPacket(pkt.Dst, pkt.Src, Limits.DefaultTtl, IcmpKind.EchoReply, pkt.Seq));
            else if (Awaiting(dev, pkt))
                _answer ??= pkt;
            return;
        }

        if (!dev.IsRouter) return;
        if (pkt.Ttl - 1 <= 0) { IcmpError(dev, myIp, pkt, IcmpKind.TimeExceeded); return; }
        if (!TryRoute(dev, pkt.Dst, out var egress, out var nextHop)) { IcmpError(dev, myIp, pkt, IcmpKind.DestinationUnreachable); return; }
        if (pkt.Dst != original.Dst && egress.NatSide != NatSide.Inside) return;
        if (NatOutgoing(dev, iface, egress, pkt) is not { } outgoing) return;
        pkt = outgoing;
        if (!AclAllows(dev, egress, egress.AclOut, "out", pkt)) return; // out-ACL yalnız geçen trafiğe uygulanır
        Send(dev, egress, nextHop, pkt with { Ttl = pkt.Ttl - 1 });
    }

    /// <summary>Tanımsız ACL adı IOS'taki gibi her şeye izin verir. Düşürmede neden kaydedilir.</summary>
    // shortcut: ACL düşürmesi sessizdir (ICMP admin-prohibited üretilmez); istemci zaman aşımı görür
    private bool AclAllows(Device dev, NetworkInterface iface, string? aclName, string direction, IpPacket pkt)
    {
        if (aclName is null || dev.AccessLists.FirstOrDefault(a => a.Name.Equals(aclName, StringComparison.OrdinalIgnoreCase)) is not { } acl) return true;
        var (protocol, port) = pkt.App switch
        {
            null => ("icmp", (int?)null),
            { Transport: "TCP" } a => ("tcp", a.DstPort),
            var a => ("udp", a.DstPort),
        };
        if (acl.Permits(protocol, pkt.Src, pkt.Dst, port)) return true;
        _dropReason ??= $"{dev.Hostname} üzerinde ACL '{acl.Name}' ({iface.Name} {direction}) paketi engelledi.";
        return false;
    }

    private bool Awaiting(Device dev, IpPacket pkt) => dev.DeviceId == _awaiting.Device && pkt.Seq == _awaiting.Seq;

    private void IcmpError(Device dev, uint srcIp, IpPacket cause, IcmpKind kind)
    {
        // Hata için hata üretilmez; uygulama trafiği için ICMP hatası simüle edilmez (istemci zaman aşımı görür).
        if (cause.App is not null || cause.Kind is not (IcmpKind.EchoRequest or IcmpKind.EchoReply)) return;
        Originate(dev, new IpPacket(srcIp, cause.Src, Limits.DefaultTtl, kind, cause.Seq));
    }

    private void Originate(Device dev, IpPacket pkt)
    {
        if (TryRoute(dev, pkt.Dst, out var egress, out var nextHop)) Send(dev, egress, nextHop, pkt);
    }

    // ================= Uygulama katmanı =================

    private void HandleApp(Device dev, NetworkInterface port, Frame frame, uint myIp, IpPacket pkt, AppMessage app)
    {
        var services = dev.Services;
        var iface = dev.Interfaces.FirstOrDefault(i => i.TryGetIpv4(out var a, out _) && a == myIp);
        switch (app)
        {
            case ServiceMessage message:
                HandleService(dev, pkt, message);
                break;
            // Relay (ip helper-address): istemci yayını sunucuya tek yönlü (unicast) iletilir, giaddr = bu arayüz
            case DhcpMessage { Op: DhcpOp.Discover or DhcpOp.Request, RelayIp: 0 } d when dev.IsRouter && pkt.Dst == BroadcastIp
                    && IpMath.TryParseIpv4(iface?.HelperAddress, out var helper):
                Originate(dev, new IpPacket(myIp, helper, Limits.DefaultTtl, IcmpKind.EchoRequest, pkt.Seq, d with { RelayIp = myIp }));
                break;
            // Sunucunun relay'e döndürdüğü yanıt istemcinin ağına yayınlanır
            case DhcpMessage { Op: DhcpOp.Offer or DhcpOp.Ack, RelayIp: not 0 } d when dev.IsRouter
                    && dev.Interfaces.FirstOrDefault(i => i.TryGetIpv4(out var a, out _) && a == d.RelayIp) is { } down:
                var downPort = down.ParentInterfaceName is { } parent ? dev.FindInterface(parent) : down;
                if (downPort is not null)
                    Transmit(dev, downPort, new Frame(Guid.NewGuid(), downPort.MacAddress, d.ClientMac, down.EncapsulationVlan, null,
                        new IpPacket(d.RelayIp, BroadcastIp, Limits.DefaultTtl, IcmpKind.EchoRequest, pkt.Seq, d)));
                break;
            case DhcpMessage { Op: DhcpOp.Offer or DhcpOp.Ack } d:
                DhcpClient(dev, port, pkt, d);
                break;
            case DhcpMessage d when services is { DhcpEnabled: true }:
                DhcpServer(dev, port, frame, myIp, pkt, d, services);
                break;
            case DnsMessage { IsResponse: false } q when services is { DnsEnabled: true }:
                Originate(dev, new IpPacket(pkt.Dst, pkt.Src, Limits.DefaultTtl, IcmpKind.EchoReply, pkt.Seq,
                    (q.Query6 ? new DnsMessage(true, q.Name, Query6: true, Answer6: LookupAAAA(services, q.Name)) : new DnsMessage(true, q.Name, LookupDns(services, q.Name))) with { DstPort = q.SrcPort }));
                break;
            case TcpProbe { IsResponse: false } t:
                if (AcceptTcp(dev, pkt.Seq, t) is { } reply)
                    Originate(dev, new IpPacket(pkt.Dst, pkt.Src, Limits.DefaultTtl, IcmpKind.EchoReply, pkt.Seq, reply));
                break;
            case TcpProbe { IsResponse: true } when Awaiting(dev, pkt):
                _answer ??= pkt;
                break;
            case HttpMessage { IsResponse: false, DstPort: 80 } h when services is { HttpEnabled: true }:
                Originate(dev, new IpPacket(pkt.Dst, pkt.Src, Limits.DefaultTtl, IcmpKind.EchoReply, pkt.Seq,
                    new HttpMessage(true, h.Host, 200, services.HttpContent) { DstPort = h.SrcPort }));
                break;
            case DnsMessage { IsResponse: true } or HttpMessage { IsResponse: true } when Awaiting(dev, pkt):
                _answer ??= pkt;
                break;
        }
    }

    private void SendDhcp(Device dev, NetworkInterface nic, DhcpMessage msg) =>
        Transmit(dev, nic.ParentInterfaceName is { } parent ? dev.FindInterface(parent) ?? nic : nic,
            new Frame(Guid.NewGuid(), nic.MacAddress, Frame.Broadcast, nic.EncapsulationVlan, null,
            new IpPacket(0, BroadcastIp, Limits.DefaultTtl, IcmpKind.EchoRequest, _awaiting.Seq, msg)));

    private void DhcpClient(Device dev, NetworkInterface port, IpPacket pkt, DhcpMessage d)
    {
        if (!Awaiting(dev, pkt) || d.ClientMac != port.MacAddress || _answer is not null) return;
        if (d.Op == DhcpOp.Offer)
        {
            SendDhcp(dev, port, d with { Op = DhcpOp.Request, RelayIp = 0 });
            return;
        }
        if (d.Op != DhcpOp.Ack) return;
        port.IpAddress = Fmt(d.YourIp);
        port.SubnetMask = Fmt(d.Mask);
        port.DefaultGateway = d.Gateway == 0 ? null : Fmt(d.Gateway);
        dev.DnsServer = d.Dns == 0 ? null : Fmt(d.Dns);
        _answer = pkt;
    }

    private void DhcpServer(Device dev, NetworkInterface port, Frame frame, uint myIp, IpPacket pkt, DhcpMessage d, ServerServices s)
    {
        if (d.Op == DhcpOp.Request && d.ServerIp != myIp) return; // başka sunucunun teklifi seçilmiş
        uint scope = d.RelayIp != 0 ? d.RelayIp : myIp; // relay'den geldiyse havuz istemcinin ağından (giaddr) seçilir
        var pool = s.DhcpPools.FirstOrDefault(p => p.IsEnabled && TopologyValidator.CheckDhcpPool(p) is null
            && IpMath.TryParseIpv4(p.StartIp, out var st) && IpMath.TryParseIpv4(p.SubnetMask, out var m) && IpMath.SameSubnet(st, scope, m));
        if (pool is null) return;
        IpMath.TryParseIpv4(pool.SubnetMask, out var mask);
        IpMath.TryParseIpv4(pool.DefaultGateway, out var gw);
        IpMath.TryParseIpv4(pool.DnsServer, out var dns);

        uint ip;
        if (d.Op == DhcpOp.Discover)
        {
            if (AllocateDhcp(s, pool, d.ClientMac, myIp, gw) is not uint free) return; // havuz dolu
            ip = free;
        }
        else
        {
            ip = d.YourIp;
            s.Leases.RemoveAll(l => l.MacAddress == d.ClientMac);
            var client = project.Devices.FirstOrDefault(x => x.Interfaces.Any(i => i.MacAddress == d.ClientMac));
            s.Leases.Add(new DhcpLease { MacAddress = d.ClientMac, IpAddress = Fmt(ip), Hostname = client?.Hostname ?? "" });
        }

        var reply = new DhcpMessage(d.Op == DhcpOp.Discover ? DhcpOp.Offer : DhcpOp.Ack, d.ClientMac, ip, mask, gw, dns, myIp, d.RelayIp);
        if (d.RelayIp != 0) { Originate(dev, new IpPacket(myIp, d.RelayIp, Limits.DefaultTtl, IcmpKind.EchoRequest, pkt.Seq, reply)); return; }
        Transmit(dev, port, new Frame(Guid.NewGuid(), port.MacAddress, d.ClientMac, frame.Vlan, null,
            new IpPacket(myIp, BroadcastIp, Limits.DefaultTtl, IcmpKind.EchoRequest, pkt.Seq, reply)));
    }

    private uint? AllocateDhcp(ServerServices s, DhcpPool pool, string clientMac, uint serverIp, uint gateway)
    {
        IpMath.TryParseIpv4(pool.StartIp, out var start);
        uint last = start + (uint)pool.MaxUsers - 1;
        if (s.Leases.FirstOrDefault(l => l.MacAddress == clientMac) is { } lease
            && IpMath.TryParseIpv4(lease.IpAddress, out var leased) && leased >= start && leased <= last)
            return leased;

        var used = project.Devices.SelectMany(x => x.Interfaces)
            .Where(i => i.MacAddress != clientMac && i.TryGetIpv4(out _, out _))
            .Select(i => { i.TryGetIpv4(out var a, out _); return a; })
            .Concat(s.Leases.Where(l => l.MacAddress != clientMac).Select(l => { IpMath.TryParseIpv4(l.IpAddress, out var a); return a; }))
            .Append(serverIp).Append(gateway)
            .ToHashSet();
        bool Excluded(uint ip) => s.DhcpExcluded.Any(r =>
        {
            var p = r.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return IpMath.TryParseIpv4(p[0], out var lo) && ip >= lo && ip <= (p.Length > 1 && IpMath.TryParseIpv4(p[1], out var hi) ? hi : lo);
        });
        for (uint ip = start; ip <= last; ip++)
            if (!used.Contains(ip) && !Excluded(ip)) return ip;
        return null;
    }

    public ServiceResult Resolve6(Device client, string name)
    {
        Begin(client);
        if (!IpMath.TryParseIpv4(client.DnsServer, out var dns) || !SendApp(client, dns, new DnsMessage(false, name, Query6: true)))
            return Svc(false, "DNS sunucusuna ulaşılamıyor.");
        Run();
        return _answer?.App is DnsMessage { Answer6: { } address } ? Svc(true, $"{name} → {address}", body: address)
            : Svc(false, "AAAA yanıtı alınamadı.");
    }

    private static string? LookupAAAA(ServerServices s, string name)
    {
        for (int n = 0; n < 8; n++)
        {
            var record = s.DnsRecords.FirstOrDefault(r => r.RecordType is "AAAA" or "CNAME" && r.HostName.TrimEnd('.').Equals(name.TrimEnd('.'), StringComparison.OrdinalIgnoreCase));
            if (record == null) return null;
            if (record.RecordType == "AAAA") return Ipv6.Address(record.RecordValue);
            name = record.RecordValue;
        }
        return null;
    }

    private static uint? LookupDns(ServerServices s, string name)
    {
        for (int depth = 0; depth < 8; depth++)
        {
            var r = s.DnsRecords.FirstOrDefault(x => x.RecordType != "AAAA" && string.Equals(x.HostName.TrimEnd('.'), name, StringComparison.OrdinalIgnoreCase));
            if (r is null) return null;
            if (r.RecordType.Equals("A", StringComparison.OrdinalIgnoreCase)) return IpMath.TryParseIpv4(r.RecordValue, out var ip) ? ip : null;
            name = r.RecordValue.TrimEnd('.');
        }
        return null; // CNAME döngüsü
    }

    private ServiceResult ResolveInternal(Device client, string name)
    {
        name = name.Trim().TrimEnd('.').ToLowerInvariant();
        if (IpMath.TryParseIpv4(name, out var literal)) return Svc(true, name, literal);
        var cache = TableOf(_dnsCache, client.DeviceId);
        if (cache.TryGetValue(name, out var cached)) return Svc(true, $"{name} → {Fmt(cached)} (önbellek)", cached);
        if (!IpMath.TryParseIpv4(client.DnsServer, out var dns)) return Svc(false, "DNS sunucusu tanımlı değil");
        if (!SendApp(client, dns, new DnsMessage(false, name))) return Svc(false, "DNS sunucusuna rota yok");
        Run();
        switch (_answer?.App)
        {
            case DnsMessage { Answer: uint ip }:
                cache[name] = ip;
                return Svc(true, $"{name} → {Fmt(ip)}", ip);
            case DnsMessage:
                return Svc(false, $"{name}: Non-existent domain (NXDOMAIN)");
            default:
                return Svc(false, "DNS request timed out");
        }
    }

    private bool SendApp(Device client, uint dst, AppMessage msg)
    {
        if (!TryRoute(client, dst, out var egress, out var nextHop) || !egress.TryGetIpv4(out var src, out _)) return false;
        Send(client, egress, nextHop, new IpPacket(src, dst, Limits.DefaultTtl, IcmpKind.EchoRequest, _awaiting.Seq, msg));
        return true;
    }

    // ================= İletim =================

    private void Send(Device dev, NetworkInterface egress, uint nextHop, IpPacket pkt)
    {
        var port = egress.ParentInterfaceName is { } parent ? dev.FindInterface(parent) : egress;
        if (port is null) return;
        if (port.Media is PortMedia.Serial or PortMedia.DialUp) // noktadan noktaya: ARP yok
        {
            Transmit(dev, port, new Frame(Guid.NewGuid(), port.MacAddress, Frame.Broadcast, null, null, pkt));
            return;
        }
        if (TableOf(_arp, dev.DeviceId).TryGetValue(nextHop, out var mac))
        {
            Transmit(dev, port, new Frame(Guid.NewGuid(), port.MacAddress, mac, egress.EncapsulationVlan, null, pkt));
            return;
        }
        var key = (dev.DeviceId, nextHop);
        if (_pending.TryGetValue(key, out var waiting)) { waiting.Add((egress, pkt)); return; }
        _pending[key] = [(egress, pkt)];
        if (egress.TryGetIpv4(out var myIp, out _))
            Transmit(dev, port, new Frame(Guid.NewGuid(), port.MacAddress, Frame.Broadcast, egress.EncapsulationVlan,
                new ArpMessage(true, myIp, port.MacAddress, nextHop), null));
    }

    private void Flush(Device dev, uint ip)
    {
        if (_pending.Remove((dev.DeviceId, ip), out var list))
            foreach (var (egress, pkt) in list) Send(dev, egress, ip, pkt);
    }

    /// <summary>Host: aynı alt ağ ya da default gateway. Router: LPM → AD (Connected=0, Static=1).</summary>
    private bool TryRoute(Device dev, uint dst, out NetworkInterface egress, out uint nextHop, int depth = 0)
    {
        egress = null!;
        nextHop = 0;
        if (!dev.IsRouter)
        {
            var nic = dev.Interfaces.FirstOrDefault(i => Up(dev, i) && i.TryGetIpv4(out var a, out var m) && IpMath.SameSubnet(a, dst, m))
                ?? dev.Interfaces.FirstOrDefault(i => Up(dev, i) && i.TryGetIpv4(out _, out _));
            if (nic is null || !nic.TryGetIpv4(out var ip, out var mask)) return false;
            egress = nic;
            if (IpMath.SameSubnet(ip, dst, mask)) { nextHop = dst; return true; }
            return IpMath.TryParseIpv4(nic.DefaultGateway, out nextHop) && IpMath.SameSubnet(ip, nextHop, mask);
        }

        var (bestIf, bestDyn, bestRoute) = SelectRoute(dev, dst, 32);
        if (bestIf is not null) { egress = bestIf; nextHop = dst; return true; }
        if (bestDyn is not null) { egress = bestDyn.Egress; nextHop = bestDyn.NextHop; return true; }
        if (bestRoute is null)
        {
            foreach (var dhcp in dev.Interfaces.Where(i => i.DhcpEnabled && Up(dev, i)))
                if (dhcp.TryGetIpv4(out var ip, out var mask) && IpMath.TryParseIpv4(dhcp.DefaultGateway, out var gateway) && IpMath.SameSubnet(ip, gateway, mask))
                { egress = dhcp; nextHop = gateway; return true; }
            return false;
        }

        bool hasNextHop = IpMath.TryParseIpv4(bestRoute.NextHopIp, out var nh);
        if (!string.IsNullOrWhiteSpace(bestRoute.ExitInterfaceName))
        {
            var exit = dev.FindInterface(bestRoute.ExitInterfaceName);
            if (exit is null || !Up(dev, exit)) return false;
            egress = exit;
            nextHop = hasNextHop ? nh : dst;
            return true;
        }
        if (!hasNextHop || depth > 4 || !TryRoute(dev, nh, out egress, out _, depth + 1)) return false;
        nextHop = nh;
        return true;
    }

    // F8 bir alt ağın tamamına rota arar. Paket iletimi aynı seçimi tek hedef (/32) için yapar.
    internal RouteSource? RouteSourceFor(Device device, uint network, uint mask)
    {
        Index();
        var (direct, learned, configured) = SelectRoute(device, network, IpMath.GetPrefixLength(mask));
        if (direct != null) return RouteSource.Connected;
        if (learned != null) return learned.Source;
        return configured != null ? RouteSource.Static : null;
    }

    private (NetworkInterface? Direct, DynamicRoute? Learned, RouteEntry? Configured)
        SelectRoute(Device dev, uint dst, int maxPrefix)
    {
        NetworkInterface? direct = null;
        DynamicRoute? learned = null;
        RouteEntry? configured = null;
        int bestLen = -1, bestAd = int.MaxValue;

        bool Prefer(uint mask, int distance)
        {
            int len = IpMath.GetPrefixLength(mask);
            if (len > maxPrefix || len < bestLen || (len == bestLen && distance >= bestAd)) return false;
            bestLen = len;
            bestAd = distance;
            return true;
        }

        foreach (var i in dev.Interfaces)
            if (Up(dev, i) && i.TryGetIpv4(out var ip, out var mask) && IpMath.SameSubnet(ip, dst, mask)
                && Prefer(mask, (int)RouteSource.Connected)) direct = i;

        foreach (var r in DynamicRoutes(dev))
            if ((dst & r.Mask) == r.Network && Prefer(r.Mask, (int)r.Source))
            {
                direct = null;
                learned = r;
            }

        foreach (var r in dev.StaticRoutes)
            if (IpMath.TryParseIpv4(r.NetworkIp, out var net) && IpMath.TryParseIpv4(r.SubnetMask, out var mask)
                && IpMath.IsContiguousMask(mask, allowZero: true) && (dst & mask) == (net & mask)
                && Prefer(mask, r.AdminDistance))
            {
                direct = null;
                learned = null;
                configured = r;
            }

        return (direct, learned, configured);
    }

    // ================= Dinamik yönlendirme (RIP v2 / OSPF) =================

    private Dictionary<Guid, List<DynamicRoute>>? _dynamic;

    // Yakınsama anlıktır. Komşuluğun iki yönlü bir L2 yolu olmalıdır.
    private List<DynamicRoute> DynamicRoutes(Device dev)
    {
        if (!dev.IsRouter || (dev.Rip is null && dev.Ospf is null)) return [];
        _dynamic ??= ComputeDynamic();
        return _dynamic.TryGetValue(dev.DeviceId, out var list) ? list : [];
    }

    /// <summary>RIP: network satırı sınıflı (classful) eşleşir. OSPF: ağ + wildcard.</summary>
    public static bool RunsOn(Device d, RouteSource source, uint ip)
    {
        if (source == RouteSource.Rip)
            return d.Rip!.Networks.Any(n => IpMath.TryParseIpv4(n, out var net) && (ip & ClassfulMask(net)) == (net & ClassfulMask(net)));
        return OspfArea(d, ip) != null;
    }

    internal static uint? OspfArea(Device device, uint ip)
    {
        if (device.Ospf == null) return null;
        uint? match = null;
        int specificity = -1;
        foreach (var n in device.Ospf.Networks)
        {
            var p = n.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (p.Length == 4 && p[2] == "area" && IpMath.TryParseIpv4(p[0], out var net)
                && IpMath.TryParseIpv4(p[1], out var wc) && (ip & ~wc) == (net & ~wc) && uint.TryParse(p[3], out var area))
            {
                int bits = System.Numerics.BitOperations.PopCount(~wc);
                if (bits > specificity) { match = area; specificity = bits; }
            }
        }
        return match;
    }

    public static uint ClassfulMask(uint net) => (net >> 24) switch { < 128 => 0xFF000000, < 192 => 0xFFFF0000, _ => 0xFFFFFF00 };

    private static bool OwnsIp(Device dev, uint ip) =>
        dev.Interfaces.Any(i => i.AdminUp && i.TryGetIpv4(out var a, out _) && a == ip);

    private void Transmit(Device dev, NetworkInterface port, Frame frame)
    {
        if (port.Media == PortMedia.Svi)
        {
            if (SviActive(dev, port)) BridgeFrame(dev, null, port.AccessVlanId, frame);
            return;
        }
        if (!_linkOf.TryGetValue(port.InterfaceId, out var link) || !Forwarding(link)) return;
        if (!_ownerOf.TryGetValue(link.PeerOf(port.InterfaceId), out var peer)) return;
        _queue.Enqueue(new Delivery(peer.Device, peer.Interface, frame, dev), (_now + link.LatencyMs, _order++));
    }

    private void Log(Delivery d)
    {
        var f = d.Frame;
        var (proto, info) = Describe(f);
        if (f.Vlan is int v) info += $" [802.1Q VLAN {v}]";
        _events.Add(new SimulationEvent(_now, d.Device.Hostname, d.From.Hostname, proto, info, f, d.Ingress.Name));
    }

    public static (ProtocolType Protocol, string Info) Describe(Frame f) => f switch
    {
        { Ip6.App: TcpProbe t6 } => (ProtocolType.Tcp, $"IPv6 {t6.Summary}"),
        { Ip6.App: ServiceMessage s } => (s.Protocol, $"IPv6 {s.Protocol} {s.Operation} {s.Status}"),
        { Ip6.App: HttpMessage h6 } => (ProtocolType.Http, h6.IsResponse ? "IPv6 HTTP 200 OK" : $"GET http://[{h6.Host}]/"),
        { Ip6: { } v6 } => (v6.Protocol, $"{v6.Kind} {v6.Source} → {v6.Target} HL={v6.HopLimit}"),
        { Ip.App: ServiceMessage m } => (m.Protocol, $"{m.Protocol.ToString().ToUpperInvariant()} {m.Operation} {m.Status}"),
        { Arp: { } a } => (ProtocolType.Arp, a.IsRequest ? $"ARP Request: {Fmt(a.TargetIp)} kimde? ({Fmt(a.SenderIp)} soruyor)" : $"ARP Reply: {Fmt(a.SenderIp)} → {a.SenderMac}"),
        { Ip.App: DhcpMessage d } => (ProtocolType.Dhcp, $"DHCP {d.Op.ToString().ToUpperInvariant()}{(d.YourIp != 0 ? $" {Fmt(d.YourIp)}" : "")} (istemci {d.ClientMac})"),
        { Ip.App: DnsMessage { Query6: true } six } => (ProtocolType.Dns, $"DNS AAAA {six.Name} {(six.IsResponse ? six.Answer6 ?? "NXDOMAIN" : "?")}"),
        { Ip.App: DnsMessage { IsResponse: false } q } => (ProtocolType.Dns, $"DNS Query: A {q.Name}?"),
        { Ip.App: DnsMessage r } => (ProtocolType.Dns, $"DNS Response: {r.Name} → {(r.Answer is uint a ? Fmt(a) : "NXDOMAIN")}"),
        { Ip.App: HttpMessage { IsResponse: false } h } => (ProtocolType.Http, $"HTTP GET http://{h.Host}/"),
        { Ip.App: HttpMessage h } => (ProtocolType.Http, $"HTTP/1.1 {h.Status} OK"),
        { Ip.App: TcpProbe t } => (ProtocolType.Tcp, t.Summary),
        { Ip: { } p } => (ProtocolType.Icmp, $"ICMP {p.Kind}: {Fmt(p.Src)} → {Fmt(p.Dst)} TTL={p.Ttl}"),
        _ => (ProtocolType.Icmp, "?"),
    };

    private static Dictionary<TK, TV> TableOf<TK, TV>(Dictionary<Guid, Dictionary<TK, TV>> all, Guid id) where TK : notnull
    {
        if (!all.TryGetValue(id, out var t)) all[id] = t = new Dictionary<TK, TV>();
        return t;
    }

    private static string Fmt(uint ip) => IpMath.FormatIpv4(ip);
}
