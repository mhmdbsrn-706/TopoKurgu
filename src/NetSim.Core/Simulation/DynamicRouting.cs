using NetSim.Core.Enums;
using NetSim.Core.Models;
using NetSim.Core.Validation;

namespace NetSim.Core.Simulation;

public sealed partial class SimulationEngine
{
    private sealed record EndpointInfo(Device Router, NetworkInterface Port, uint Ip, uint Mask, uint Area)
    {
        public (uint Net, uint Mask) Prefix => (Ip & Mask, Mask);
        public int Cost => Port.OspfCost ?? Math.Clamp(Router.Ospf!.ReferenceBandwidth / Math.Max(1, Port.BandwidthMbps), 1, 65535);
    }

    private sealed record Adjacency(EndpointInfo Local, EndpointInfo Peer);
    private readonly Dictionary<Guid, List<Adjacency>> _ospfNeighbors = [];

    public string OspfNeighbors(Device router)
    {
        Index();
        _dynamic = ComputeDynamic();
        var lines = new List<string> { "Neighbor ID       State    Area    Address           Interface" };
        if (_ospfNeighbors.TryGetValue(router.DeviceId, out var adjacencies))
            lines.AddRange(adjacencies.Select(link =>
                $"{RouterId(link.Peer.Router),-17} FULL     {link.Local.Area,-7} {Fmt(link.Peer.Ip),-17} {link.Local.Port.Name}"));
        return string.Join("\n", lines);
    }

    public static string RouterId(Device device)
    {
        if (device.Ospf?.RouterId is { } configured) return configured;
        return Fmt(device.Interfaces.Select(n => n.TryGetIpv4(out uint addr, out _) ? addr : 0u).DefaultIfEmpty().Max());
    }

    private bool AdvertisesDefault(Device d, RoutingProcess process) =>
        process.OriginateDefault && (process.AlwaysDefault || d.StaticRoutes.Any(r =>
            r.NetworkIp == "0.0.0.0" && r.SubnetMask == "0.0.0.0" &&
            d.Interfaces.Any(nic => Up(d, nic) && (r.ExitInterfaceName != null
                ? nic.Name == r.ExitInterfaceName
                : nic.TryGetIpv4(out uint addr, out uint mask) && IpMath.TryParseIpv4(r.NextHopIp, out uint gw)
                    && IpMath.SameSubnet(addr, gw, mask)))));

    private Dictionary<Guid, List<DynamicRoute>> ComputeDynamic()
    {
        var result = new Dictionary<Guid, List<DynamicRoute>>();
        foreach (var source in new[] { RouteSource.Rip, RouteSource.Ospf })
        {
            bool ospf = source == RouteSource.Ospf;
            var enabled = new Dictionary<Device, List<EndpointInfo>>();
            var connected = new Dictionary<Device, HashSet<(uint, uint)>>();
            foreach (var d in project.Devices.Where(d => d.Powered && d.IsRouter && (ospf ? d.Ospf : d.Rip) != null))
            {
                enabled[d] = [];
                connected[d] = [];
                result.TryAdd(d.DeviceId, []);
                foreach (var nic in d.Interfaces)
                {
                    if (!Up(d, nic) || !nic.TryGetIpv4(out var addr, out var mask)) continue;
                    connected[d].Add((addr & mask, mask));
                    if (RunsOn(d, source, addr))
                        enabled[d].Add(new(d, nic, addr, mask, ospf ? OspfArea(d, addr)!.Value : 0));
                }
            }
            var graph = enabled.Keys.ToDictionary(d => d, _ => new List<Adjacency>());
            foreach (var segment in enabled.Values.SelectMany(x => x).GroupBy(n => (n.Prefix, n.Area)))
            {
                foreach (var a in segment)
                foreach (var b in segment)
                {
                    if (a.Router == b.Router || a.Ip == b.Ip) continue;
                    // Pasif RIP arayüzü alabilir, duyuru göndermez. OSPF iki yönde de komşuluk ister.
                    if (ospf ? a.Router.Ospf!.Passive(a.Port) || b.Router.Ospf!.Passive(b.Port)
                        || RouterId(a.Router) == RouterId(b.Router) : b.Router.Rip!.Passive(b.Port)) continue;
                    if (SharesSegment(a.Router, a.Port, b.Router, b.Port) && SharesSegment(b.Router, b.Port, a.Router, a.Port))
                        graph[a.Router].Add(new(a, b));
                }
            }
            var tables = enabled.Keys.ToDictionary(d => d, _ => new Dictionary<(uint, uint), DynamicRoute>());
            if (ospf)
            {
                _ospfNeighbors.Clear();
                foreach (var (d, links) in graph) _ospfNeighbors[d.DeviceId] = links;
                foreach (var root in enabled.Keys)
                {
                    var localAreas = enabled[root].Select(n => n.Area).ToHashSet();
                    var visited = new HashSet<(Device, uint, bool)>();
                    var queue = new PriorityQueue<(Device Node, uint Area, bool Crossed, Adjacency First), int>();
                    foreach (var link in graph[root])
                        queue.Enqueue((link.Peer.Router, link.Local.Area, false, link), link.Local.Cost);
                    while (queue.TryDequeue(out var path, out int cost))
                    {
                        var (node, area, crossed, first) = path;
                        if (node == root || !visited.Add((node, area, crossed))) continue;
                        // ABR geçişi 0 alanına girer veya oradan çıkar. Omurgadan çıktıktan sonra geri dönülmez.
                        bool CanReach(uint next) => area == next || area == 0 ||
                            (!crossed && next == 0 && !localAreas.Contains(0));
                        void Offer((uint, uint) prefix, int metric, bool inter)
                        {
                            if (connected[root].Contains(prefix)) return;
                            if (tables[root].TryGetValue(prefix, out var old) &&
                                (old.InterArea == inter ? old.Metric <= metric : !old.InterArea)) return;
                            tables[root][prefix] = new(source, prefix.Item1, prefix.Item2, first.Peer.Ip, first.Local.Port, metric, inter);
                        }
                        foreach (var network in enabled[node])
                        {
                            if (!CanReach(network.Area)) continue;
                            bool inter = crossed || area != network.Area;
                            if (inter && localAreas.Contains(network.Area)) continue;
                            Offer(network.Prefix, cost + network.Cost, inter);
                        }
                        if (AdvertisesDefault(node, node.Ospf!)) Offer((0, 0), cost + 1, crossed);
                        foreach (var edge in graph[node])
                        {
                            if (!CanReach(edge.Local.Area)) continue;
                            queue.Enqueue((edge.Peer.Router, edge.Local.Area, crossed || area != edge.Local.Area, first),
                                cost + edge.Local.Cost);
                        }
                    }
                }
            }
            else
            {
                // RIP v2 güncellemeleri birer atlama ilerler. Alınan arayüze geri duyuru yapılmaz.
                for (int hop = 1; hop <= 15; hop++)
                {
                    bool changed = false;
                    foreach (var (local, neighbors) in graph)
                    foreach (var link in neighbors)
                    {
                        var peer = link.Peer.Router;
                        var rip = peer.Rip!;
                        void Learn(uint net, uint mask)
                        {
                            uint major = ClassfulMask(net);
                            if (rip.AutoSummary && mask > major && (link.Peer.Ip & major) != (net & major))
                            {
                                mask = major;
                                net &= mask;
                            }
                            if (connected[local].Contains((net, mask)) || tables[local].ContainsKey((net, mask))) return;
                            tables[local][(net, mask)] = new(source, net, mask, link.Peer.Ip, link.Local.Port, hop);
                            changed = true;
                        }
                        if (hop == 1)
                        {
                            foreach (var n in enabled[peer]) Learn(n.Prefix.Net, n.Mask);
                            if (AdvertisesDefault(peer, rip)) Learn(0, 0);
                        }
                        else foreach (var learned in tables[peer].Values)
                            if (learned.Metric == hop - 1 && learned.Egress != link.Peer.Port) Learn(learned.Network, learned.Mask);
                    }
                    if (!changed) break;
                }
            }
            foreach (var (router, routes) in tables) result[router.DeviceId].AddRange(routes.Values);
        }
        return result;
    }
}
