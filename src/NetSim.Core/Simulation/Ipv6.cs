using System.Net;
using AddressFamily = System.Net.Sockets.AddressFamily;
using NetSim.Core.Enums;
using NetSim.Core.Models;

namespace NetSim.Core.Simulation;

public enum Ipv6Kind { EchoRequest, EchoReply, TimeExceeded, Unreachable, Data, NS, NA, RS, RA }
public sealed record Ipv6Packet(string Source, string Target, int HopLimit, Ipv6Kind Kind, int Seq)
{
    public AppMessage? App { get; init; }
    public ProtocolType Protocol => App?.Protocol ?? (Kind >= Ipv6Kind.NS ? ProtocolType.Ndp : ProtocolType.IcmpV6);
}

public static class Ipv6
{
    public static string? Address(string? value) =>
        IPAddress.TryParse(value, out var a) && a.AddressFamily == AddressFamily.InterNetworkV6 &&
        !a.IsIPv4MappedToIPv6 && !a.IsIPv6Multicast && !a.Equals(IPAddress.IPv6Any) &&
        !a.Equals(IPAddress.IPv6Loopback) && !value!.Contains('%') ? a.ToString() : null;

    public static bool Contains(string? address, int length, string? target) =>
        length is >= 0 and <= 128 && IPAddress.TryParse(address, out var a) && IPAddress.TryParse(target, out var t) &&
        a.AddressFamily == AddressFamily.InterNetworkV6 && t.AddressFamily == a.AddressFamily &&
        new IPNetwork(a, length).Contains(t);

    public static string? Configure(NetworkInterface nic, string cidr, string? gateway = null)
    {
        var parts = cidr.Trim().Split('/');
        if (parts.Length != 2 || Address(parts[0]) is not { } ip || !int.TryParse(parts[1], out int len) || len is < 1 or > 128)
            return "IPv6 adresini önekle birlikte girin (ör. 2001:db8:1::10/64).";
        var gw = Address(gateway);
        if (!string.IsNullOrWhiteSpace(gateway) && (gw == null || gw == ip || !Contains(ip, len, gw)))
            return "Ağ geçidi aynı IPv6 ağında farklı bir adres olmalı.";
        nic.Ipv6Address = ip;
        nic.Ipv6Prefix = len;
        nic.Ipv6Gateway = gw;
        nic.Ipv6Auto = false;
        return null;
    }

    public static void Clear(NetworkInterface nic)
    {
        nic.Ipv6Address = nic.Ipv6Gateway = null;
        nic.Ipv6Auto = false;
        nic.Ipv6Prefix = 64;
    }

    public static string? SetRoute(Device d, string cidr, string hop, bool remove = false)
    {
        if (!d.IsRouter || !IPNetwork.TryParse(cidr, out var network) ||
            network.BaseAddress.AddressFamily != AddressFamily.InterNetworkV6 ||
            Address(hop) is not { } next || !IPAddress.TryParse(cidr.Split('/')[0], out var address) || !network.BaseAddress.Equals(address))
            return "Geçersiz IPv6 ağı veya sonraki atlama.";
        var route = new Ipv6Route(network.ToString(), next);
        d.Ipv6Routes.RemoveAll(r => r.Prefix == route.Prefix && (!remove || r.NextHop == next));
        if (!remove) d.Ipv6Routes.Add(route);
        return null;
    }

    public static string AutoAddress(string prefix, NetworkInterface nic)
    {
        var bytes = IPAddress.Parse(prefix).GetAddressBytes();
        var mac = nic.MacAddress.Replace(":", "").Replace("-", "");
        if (mac.Length == 12 && mac.All(Uri.IsHexDigit))
        {
            var m = Convert.FromHexString(mac);
            byte[] id = [(byte)(m[0] ^ 2), m[1], m[2], 255, 254, m[3], m[4], m[5]];
            id.CopyTo(bytes, 8);
        }
        else nic.InterfaceId.ToByteArray().AsSpan(0, 8).CopyTo(bytes.AsSpan(8));
        return new IPAddress(bytes).ToString();
    }
}

public sealed partial class SimulationEngine
{
    private readonly Dictionary<(Guid, string), Ipv6Packet> _pending6 = [];
    private Ipv6Packet? _answer6;

    public ServiceResult AutoConfigure6(Device device, NetworkInterface nic)
    {
        Begin(device);
        if (!device.Interfaces.Contains(nic) || !Up(device, nic)) return Svc(false, "IPv6 için etkin bağlantı gerekiyor.");
        var local = Ipv6.AutoAddress("fe80::", nic);
        Emit6(device, nic, Frame.Broadcast, new(local, "ff02::2", 255, Ipv6Kind.RS, _awaiting.Seq));
        Run();
        if (_answer6 is not { Kind: Ipv6Kind.RA } advert) return Svc(false, "Bu ağda /64 öneki duyuran yönlendirici yok.");
        var ip = Ipv6.AutoAddress(advert.Source, nic);
        var error = Configure6(device, nic, ip + "/64", advert.Source);
        if (error != null) return Svc(false, error);
        nic.Ipv6Auto = true;
        return Svc(true, $"SLAAC • {ip}/64 • {advert.Source}");
    }

    public string? Configure6(Device device, NetworkInterface nic, string cidr, string? gateway)
    {
        if (!device.Interfaces.Contains(nic)) return "Arayüz bulunamadı.";
        var candidate = new NetworkInterface();
        if (Ipv6.Configure(candidate, cidr, gateway) is { } error) return error;
        if (project.Devices.SelectMany(d => d.Interfaces).Any(i => i != nic && Ipv6.Address(i.Ipv6Address) == candidate.Ipv6Address))
            return "IPv6 adresi kullanımda.";
        return Ipv6.Configure(nic, cidr, gateway);
    }

    private bool SendApp6(Device device, string dst, AppMessage app)
    {
        if (Route6(device, dst) is not { } route) return false;
        Send6(device, route, new Ipv6Packet(route.Nic.Ipv6Address!, dst, 64, Ipv6Kind.Data, _awaiting.Seq) { App = app });
        Run();
        return true;
    }

    private void ReceiveApp6(Device dev, Ipv6Packet packet, AppMessage msg)
    {
        if (packet.Seq != _awaiting.Seq) return;
        if (msg is HttpMessage { IsResponse: true } or ServiceMessage { Status: not null } or TcpProbe { IsResponse: true })
        {
            if (dev.DeviceId == _awaiting.Device) _answer6 ??= packet;
            return;
        }
        AppMessage? response = msg switch
        {
            HttpMessage http when dev.Services is { HttpEnabled: true } services => new HttpMessage(true, http.Host, 200, services.HttpContent),
            ServiceMessage service => ServiceResponse(dev, packet.Source, service),
            TcpProbe tcp => AcceptTcp(dev, packet.Seq, tcp),
            _ => null
        };
        if (response != null && Route6(dev, packet.Source) is { } back)
            Send6(dev, back, new Ipv6Packet(packet.Target, packet.Source, 64, Ipv6Kind.Data, packet.Seq) { App = response });
    }

    public ServiceResult Ping6(Device source, string address, int limit = 64)
    {
        Begin(source);
        if (Ipv6.Address(address) is not { } dst || limit is < 1 or > 255) return Svc(false, "Geçersiz IPv6 adresi veya atlama sınırı.");
        if (!source.Powered) return Svc(false, "Cihaz kapalı.");
        if (Owns6(source, dst)) return Svc(true, $"Reply from {dst}", body: dst);
        if (Route6(source, dst) is not { } route) return Svc(false, "IPv6 rotası bulunamadı.");
        Send6(source, route, new(route.Nic.Ipv6Address!, dst, limit, Ipv6Kind.EchoRequest, _awaiting.Seq));
        Run();
        return _answer6 switch
        {
            { Kind: Ipv6Kind.EchoReply } r => Svc(true, $"Reply from {r.Source}: Hop Limit={r.HopLimit}", body: r.Source),
            { } r => Svc(false, $"{r.Kind}: {r.Source}", body: r.Source),
            _ => Svc(false, "IPv6 yanıt zaman aşımı.")
        };
    }

    public ServiceResult Trace6(Device source, string target)
    {
        var hops = new List<string>();
        var events = new List<SimulationEvent>();
        for (int n = 1; n <= 30; n++)
        {
            var r = Ping6(source, target, n);
            double offset = events.LastOrDefault()?.Time ?? 0;
            events.AddRange(r.Events.Select(e => e with { Time = offset + e.Time }));
            hops.Add($"{n}   {r.Body ?? r.Message}");
            if (_answer6?.Kind != Ipv6Kind.TimeExceeded)
                return new(r.Success, string.Join("\n", hops), events);
        }
        return new(false, string.Join("\n", hops), events);
    }

    private static bool Owns6(Device d, string dst) => d.Interfaces.Any(i => i.AdminUp && i.Ipv6Address == dst);

    private (NetworkInterface Nic, string Hop)? Route6(Device dev, string dst)
    {
        var ports = dev.Interfaces.Where(i => i.Ipv6Address != null && Up(dev, i)).OrderByDescending(i => i.Ipv6Prefix).ToList();
        NetworkInterface? Direct(string address) => ports.FirstOrDefault(i => Ipv6.Contains(i.Ipv6Address, i.Ipv6Prefix, address));
        var direct = Direct(dst);
        int length = direct?.Ipv6Prefix ?? -1;
        (NetworkInterface, string)? best = direct == null ? null : (direct, dst);
        if (dev.IsRouter)
        {
            foreach (var r in dev.Ipv6Routes)
            {
                if (!IPNetwork.TryParse(r.Prefix, out var network) || network.PrefixLength <= length ||
                    !network.Contains(IPAddress.Parse(dst)) || Direct(r.NextHop) is not { } egress) continue;
                best = (egress, r.NextHop);
                length = network.PrefixLength;
            }
        }
        if (best != null) return best;
        foreach (var i in ports)
            if (i.Ipv6Gateway is { } gateway && Ipv6.Contains(i.Ipv6Address, i.Ipv6Prefix, gateway)) return (i, gateway);
        return null;
    }

    private void Emit6(Device dev, NetworkInterface nic, string mac, Ipv6Packet packet)
    {
        var physical = nic.ParentInterfaceName == null ? nic : dev.FindInterface(nic.ParentInterfaceName);
        if (physical != null)
            Transmit(dev, physical, new Frame(Guid.NewGuid(), physical.MacAddress, mac, nic.EncapsulationVlan, null, null) { Ip6 = packet });
    }

    private void Send6(Device dev, (NetworkInterface Nic, string Hop) route, Ipv6Packet packet)
    {
        var (nic, hop) = route;
        if (nic.Media == PortMedia.Serial) { Emit6(dev, nic, Frame.Broadcast, packet); return; }
        _pending6[(nic.InterfaceId, hop)] = packet;
        Emit6(dev, nic, Frame.Broadcast, new(nic.Ipv6Address!, hop, 255, Ipv6Kind.NS, packet.Seq));
    }

    private void Receive6(Device dev, NetworkInterface physical, NetworkInterface nic, Frame frame, Ipv6Packet p)
    {
        if (frame.DstMac != physical.MacAddress && frame.DstMac != Frame.Broadcast) return;
        var ip = nic.Ipv6Address;
        if (p.Kind == Ipv6Kind.RA)
        {
            if (dev.DeviceId == _awaiting.Device && p.Seq == _awaiting.Seq && p.Target == Ipv6.AutoAddress("fe80::", nic))
                _answer6 ??= p;
            return;
        }
        if (ip == null) return;
        switch (p.Kind)
        {
            case Ipv6Kind.RS:
                if (dev.IsRouter && nic.Ipv6Prefix == 64 && !nic.Ipv6Auto)
                    Emit6(dev, nic, frame.SrcMac, new(ip, p.Source, 255, Ipv6Kind.RA, p.Seq));
                return;
            case Ipv6Kind.NS:
                if (ip == p.Target) Emit6(dev, nic, frame.SrcMac, new(ip, p.Source, 255, Ipv6Kind.NA, p.Seq));
                return;
            case Ipv6Kind.NA:
                if (ip == p.Target && _pending6.Remove((nic.InterfaceId, p.Source), out var pending))
                    Emit6(dev, nic, frame.SrcMac, pending);
                return;
        }
        if (Owns6(dev, p.Target))
        {
            if (p.App != null) { ReceiveApp6(dev, p, p.App); return; }
            if (p.Kind == Ipv6Kind.EchoRequest)
            {
                if (Route6(dev, p.Source) is { } back)
                    Send6(dev, back, new(p.Target, p.Source, 64, Ipv6Kind.EchoReply, p.Seq));
            }
            else if (dev.DeviceId == _awaiting.Device && p.Seq == _awaiting.Seq) _answer6 ??= p;
            return;
        }
        if (!dev.IsRouter) return;
        if (p.HopLimit > 1 && Route6(dev, p.Target) is { } forward)
            Send6(dev, forward, p with { HopLimit = p.HopLimit - 1 });
        else if (p.Kind == Ipv6Kind.EchoRequest && Route6(dev, p.Source) is { } reverse)
            Send6(dev, reverse, new(ip, p.Source, 64, p.HopLimit <= 1 ? Ipv6Kind.TimeExceeded : Ipv6Kind.Unreachable, p.Seq));
    }
}
