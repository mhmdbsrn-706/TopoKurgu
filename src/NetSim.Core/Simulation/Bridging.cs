using NetSim.Core.Enums;
using NetSim.Core.Models;

namespace NetSim.Core.Simulation;

public sealed record TreePort(string Port, string Role, string State, string Root);

public sealed partial class SimulationEngine
{
    private sealed record SpanEdge(Device From, NetworkInterface Local, Device To, NetworkInterface Remote);
    private sealed class Tree
    {
        public Dictionary<Guid, string> Roots { get; } = [];
        public HashSet<Guid> RootPorts { get; } = [];
        public HashSet<Guid> Blocked { get; } = [];
    }
    private readonly Dictionary<int, Tree> _trees = [];
    private int? _bridgeSignature;

    private static bool Carries(NetworkInterface port, int vlan) =>
        port.Media is not (PortMedia.Console or PortMedia.Svi or PortMedia.Rs232)
        && (port.PortMode == SwitchPortMode.Trunk ? port.AllowsVlan(vlan) : port.AccessVlanId == vlan);

    private bool OpenPort(NetworkInterface port, int vlan) =>
        port.AdminUp && Carries(port, vlan) && _linkOf.TryGetValue(port.InterfaceId, out var link)
        && Forwarding(link) && !TreeFor(vlan).Blocked.Contains(port.InterfaceId);

    private static int? Incoming(NetworkInterface port, int? tag) =>
        port.PortMode == SwitchPortMode.Trunk ? tag ?? port.NativeVlanId : tag == null ? port.AccessVlanId : null;

    private static int? Tag(NetworkInterface port, int vlan) =>
        port.PortMode == SwitchPortMode.Trunk && vlan != port.NativeVlanId ? vlan : null;

    private bool SviActive(Device device, NetworkInterface svi) =>
        device.Type == DeviceType.SwitchL3 && svi.AdminUp && device.Powered &&
        (svi.AccessVlanId == 1 || project.Vlans.Any(v => v.VlanId == svi.AccessVlanId)) &&
        device.Interfaces.Any(port => OpenPort(port, svi.AccessVlanId));

    private IEnumerable<SpanEdge> BridgeLinks()
    {
        foreach (var link in project.Links)
        {
            if (!_ownerOf.TryGetValue(link.SourceInterfaceId, out var a) || !a.Device.IsSwitch ||
                !_ownerOf.TryGetValue(link.TargetInterfaceId, out var b) || !b.Device.IsSwitch || !Forwarding(link)) continue;
            yield return new(a.Device, a.Interface, b.Device, b.Interface);
        }
    }

    private void ResetBridges()
    {
        _trees.Clear();
        var signature = new HashCode();
        foreach (var link in BridgeLinks())
            foreach (var port in new[] { link.Local, link.Remote })
            {
                signature.Add(port.InterfaceId);
                signature.Add(port.BandwidthMbps);
                signature.Add(port.AccessVlanId);
                signature.Add(port.NativeVlanId);
                signature.Add(port.PortMode);
                foreach (int vlan in port.TrunkAllowedVlans) signature.Add(vlan);
            }
        int next = signature.ToHashCode();
        if (_bridgeSignature != next) _mac.Clear();
        _bridgeSignature = next;
    }

    // Her VLAN için eşit köprü önceliği, en düşük MAC ve yol maliyeti. Yakınsama anlıktır.
    private Tree TreeFor(int vlan)
    {
        if (_trees.TryGetValue(vlan, out var cached)) return cached;
        var tree = _trees[vlan] = new Tree();
        var edges = BridgeLinks().Where(e => Carries(e.Local, vlan) && Carries(e.Remote, vlan)
            && Incoming(e.Remote, Tag(e.Local, vlan)) == vlan && Incoming(e.Local, Tag(e.Remote, vlan)) == vlan).ToArray();
        if (edges.Length == 0) return tree;

        var adjacent = edges.SelectMany(e => new[] { e, new SpanEdge(e.To, e.Remote, e.From, e.Local) }).ToLookup(e => e.From);
        var order = adjacent.Select(group => group.Key)
            .OrderBy(d => d.Interfaces.Where(p => p.Media != PortMedia.Svi).Select(p => p.MacAddress).Min(), StringComparer.Ordinal)
            .ThenBy(d => d.DeviceId).ToArray();
        var rank = order.Select((d, n) => (d, n)).ToDictionary(x => x.d, x => x.n);
        var costs = new Dictionary<Device, int>();
        foreach (var root in order)
        {
            if (costs.ContainsKey(root)) continue;
            var queue = new PriorityQueue<(Device Node, NetworkInterface? Via), (int Cost, int Sender, int Port, int Receiver)>();
            queue.Enqueue((root, null), (0, -1, -1, -1));
            while (queue.TryDequeue(out var entry, out var priority))
            {
                if (!costs.TryAdd(entry.Node, priority.Cost)) continue;
                tree.Roots[entry.Node.DeviceId] = root.Hostname;
                if (entry.Via != null) tree.RootPorts.Add(entry.Via.InterfaceId);
                foreach (var e in adjacent[entry.Node])
                {
                    if (costs.ContainsKey(e.To)) continue;
                    int cost = Math.Max(1, 20_000_000 / Math.Max(1, Math.Min(e.Local.BandwidthMbps, e.Remote.BandwidthMbps)));
                    queue.Enqueue((e.To, e.Remote), (priority.Cost + cost, rank[e.From],
                        e.From.Interfaces.IndexOf(e.Local), e.To.Interfaces.IndexOf(e.Remote)));
                }
            }
        }
        foreach (var e in edges)
        {
            if (tree.RootPorts.Contains(e.Local.InterfaceId) || tree.RootPorts.Contains(e.Remote.InterfaceId)) continue;
            bool localWins = (costs[e.From], rank[e.From]).CompareTo((costs[e.To], rank[e.To])) <= 0;
            tree.Blocked.Add((localWins ? e.Remote : e.Local).InterfaceId);
        }
        return tree;
    }

    public IReadOnlyList<TreePort> SpanningTree(Device device, int vlan)
    {
        Index();
        var tree = TreeFor(vlan);
        var result = new List<TreePort>();
        foreach (var port in device.Interfaces.Where(p => Carries(p, vlan)))
        {
            bool blocked = tree.Blocked.Contains(port.InterfaceId);
            bool up = Up(device, port);
            string role = !up ? "Disabled" : blocked ? "Alternate" : tree.RootPorts.Contains(port.InterfaceId) ? "Root" : "Designated";
            result.Add(new(port.Name, role, !up ? "Down" : blocked ? "Blocking" : "Forwarding",
                tree.Roots.GetValueOrDefault(device.DeviceId, device.Hostname)));
        }
        return result;
    }

    // Bir yönlendirici yayınının gerçekten ulaşabildiği arayüzler. MAC tablosunu değiştirmez.
    private bool SharesSegment(Device source, NetworkInterface from, Device target, NetworkInterface to)
    {
        var visited = new HashSet<(Guid, int?)>();
        var queue = new Queue<(NetworkInterface Port, int? Tag)>();
        void Flood(Device bridge, int vlan, NetworkInterface? ingress)
        {
            foreach (var p in bridge.Interfaces)
                if (p != ingress && OpenPort(p, vlan)) queue.Enqueue((p, Tag(p, vlan)));
        }

        if (from.Media == PortMedia.Svi) Flood(source, from.AccessVlanId, null);
        else queue.Enqueue((from.ParentInterfaceName is { } name ? source.FindInterface(name)! : from, from.EncapsulationVlan));

        while (queue.TryDequeue(out var step))
        {
            if (!visited.Add((step.Port.InterfaceId, step.Tag)) ||
                !_linkOf.TryGetValue(step.Port.InterfaceId, out var link) || !Forwarding(link) ||
                !_ownerOf.TryGetValue(link.PeerOf(step.Port.InterfaceId), out var peer)) continue;
            var (device, port) = peer;
            if (device == target && to.Media != PortMedia.Svi &&
                (port == to || to.ParentInterfaceName == port.Name) && step.Tag == to.EncapsulationVlan) return true;
            if (device.Type == DeviceType.Hub)
            {
                foreach (var p in device.Interfaces.Where(p => p != port)) queue.Enqueue((p, step.Tag));
            }
            else if (device.IsSwitch && Incoming(port, step.Tag) is int vlan && OpenPort(port, vlan))
            {
                if (device == target && to.Media == PortMedia.Svi && to.AccessVlanId == vlan) return true;
                Flood(device, vlan, port);
            }
        }
        return false;
    }
}
