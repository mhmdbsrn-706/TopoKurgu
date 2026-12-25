using NetSim.Core.Enums;
using NetSim.Core.Models;
using NetSim.Core.Validation;

namespace NetSim.Core.Simulation;

public sealed partial class SimulationEngine
{
    private sealed record Translation(Guid Port, uint PublicIp, int PublicPort, uint LocalIp, int LocalPort,
        string Protocol, uint Peer, int PeerPort);
    private readonly Dictionary<Guid, List<Translation>> _pat = [];

    public void ClearTranslations(Device router) => _pat.Remove(router.DeviceId);

    public string NatTable(Device router)
    {
        var lines = new List<string> { "Pro  Inside global          Inside local           Outside" };
        foreach (var f in router.PortForwards)
            lines.Add($"TCP  {router.FindInterface(f.Outside)?.IpAddress}:{f.PublicPort}   {f.InsideIp}:{f.LocalPort}   static");
        if (_pat.TryGetValue(router.DeviceId, out var entries))
            foreach (var t in entries)
                lines.Add($"{t.Protocol}  {Fmt(t.PublicIp)}:{t.PublicPort}   {Fmt(t.LocalIp)}:{t.LocalPort}   {Fmt(t.Peer)}:{t.PeerPort}");
        return string.Join("\n", lines);
    }

    private IpPacket NatIncoming(Device router, NetworkInterface outside, IpPacket p)
    {
        if (outside.NatSide != NatSide.Outside || !outside.TryGetIpv4(out uint ip, out _) || p.Dst != ip
            || p.App is not { } app || app is DhcpMessage) return p;
        if (app.Transport == "TCP" && router.PortForwards.FirstOrDefault(f => f.Outside == outside.Name &&
                f.PublicPort == app.DstPort) is { } fwd && IpMath.TryParseIpv4(fwd.InsideIp, out uint target))
            return Translated(router, p, p with { Dst = target, App = app with { DstPort = fwd.LocalPort } });
        if (outside.NatOverloadAcl != null && _pat.TryGetValue(router.DeviceId, out var entries)
            && entries.FirstOrDefault(t => t.Port == outside.InterfaceId && t.PublicIp == ip && t.PublicPort == app.DstPort
                && t.Protocol == app.Transport && t.Peer == p.Src && t.PeerPort == app.SrcPort) is { } match)
            return Translated(router, p, p with { Dst = match.LocalIp, App = app with { DstPort = match.LocalPort } });
        return p;
    }

    private IpPacket? NatOutgoing(Device router, NetworkInterface inside, NetworkInterface outside, IpPacket p)
    {
        if (inside.NatSide != NatSide.Inside || outside.NatSide != NatSide.Outside ||
            !outside.TryGetIpv4(out uint ip, out _) || p.App is not { } app || app is DhcpMessage) return p;
        if (app.Transport == "TCP" && router.PortForwards.FirstOrDefault(f => f.Outside == outside.Name &&
                f.InsideIp == Fmt(p.Src) && f.LocalPort == app.SrcPort) is { } fwd)
            return Translated(router, p, p with { Src = ip, App = app with { SrcPort = fwd.PublicPort } });

        var acl = router.AccessLists.FirstOrDefault(a => a.Name.Equals(outside.NatOverloadAcl, StringComparison.OrdinalIgnoreCase));
        if (acl == null || !acl.Permits(app.Transport.ToLowerInvariant(), p.Src, p.Dst, app.DstPort)) return p;
        if (!_pat.TryGetValue(router.DeviceId, out var entries)) _pat[router.DeviceId] = entries = [];
        var entry = entries.FirstOrDefault(t => t.Port == outside.InterfaceId && t.PublicIp == ip && t.LocalIp == p.Src
            && t.LocalPort == app.SrcPort && t.Protocol == app.Transport && t.Peer == p.Dst && t.PeerPort == app.DstPort);
        if (entry == null)
        {
            if (entries.Count >= 4096) entries.RemoveAt(0);
            var used = entries.Where(t => t.Port == outside.InterfaceId && t.Protocol == app.Transport)
                .Select(t => t.PublicPort).ToHashSet();
            if (app.Transport == "TCP") used.UnionWith(router.PortForwards.Where(f => f.Outside == outside.Name).Select(f => f.PublicPort));
            int port = Enumerable.Range(49152, 16384).FirstOrDefault(n => !used.Contains(n));
            if (port == 0)
            {
                _events.Add(new SimulationEvent(_now, router.Hostname, router.Hostname, app.Protocol, "Kullanılabilir PAT portu kalmadı."));
                return null;
            }
            entry = new(outside.InterfaceId, ip, port, p.Src, app.SrcPort, app.Transport, p.Dst, app.DstPort);
            entries.Add(entry);
        }
        return Translated(router, p, p with { Src = ip, App = app with { SrcPort = entry.PublicPort } });
    }

    private IpPacket Translated(Device router, IpPacket before, IpPacket after)
    {
        bool source = before.Src != after.Src;
        string Pair(IpPacket p) => source ? $"{Fmt(p.Src)}:{p.App!.SrcPort}" : $"{Fmt(p.Dst)}:{p.App!.DstPort}";
        _events.Add(new SimulationEvent(_now, router.Hostname, router.Hostname, before.App!.Protocol,
            $"NAT {before.App.Transport} {Pair(before)} → {Pair(after)}"));
        return after;
    }
}
