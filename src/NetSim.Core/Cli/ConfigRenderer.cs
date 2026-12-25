using NetSim.Core.Enums;
using NetSim.Core.Models;

namespace NetSim.Core.Cli;

/// <summary>Model → IOS running-config. GUI önizlemesi ve (Faz 4) show running-config aynı çıktıyı kullanır.</summary>
public static class ConfigRenderer
{
    public static IReadOnlyList<string> InterfaceBlock(Device d, NetworkInterface i)
    {
        var lines = new List<string> { $"interface {i.Name}" };
        if (i.Description is { } description) lines.Add($" description {description}");
        if (i.EncapsulationVlan is int v) lines.Add($" encapsulation dot1Q {v}");

        if (d.IsSwitch && i.Media != PortMedia.Svi)
        {
            if (i.PortMode == SwitchPortMode.Trunk)
            {
                lines.Add(" switchport mode trunk");
                if (i.NativeVlanId != 1) lines.Add($" switchport trunk native vlan {i.NativeVlanId}");
                if (i.TrunkAllowedVlans.Count > 0) lines.Add($" switchport trunk allowed vlan {Validation.TopologyValidator.FormatVlanList(i.TrunkAllowedVlans)}");
            }
            else
            {
                lines.Add(" switchport mode access");
                if (i.AccessVlanId != 1) lines.Add($" switchport access vlan {i.AccessVlanId}");
            }
        }
        else if (d.Type != DeviceType.Hub)
        {
            lines.Add(i.DhcpEnabled ? " ip address dhcp" : string.IsNullOrWhiteSpace(i.IpAddress) ? " no ip address" : $" ip address {i.IpAddress} {i.SubnetMask}");
            if (i.Ipv6Auto) lines.Add(" ipv6 address autoconfig");
            else if (i.Ipv6Address is { } address) lines.Add($" ipv6 address {address}/{i.Ipv6Prefix}");
            if (!i.Ipv6Auto && i.Ipv6Gateway != null) lines.Add($" ipv6 gateway {i.Ipv6Gateway}");
            if (i.AclIn is { } aclIn) lines.Add($" ip access-group {aclIn} in");
            if (i.OspfCost is int cost) lines.Add($" ip ospf cost {cost}");
            if (i.AclOut is { } aclOut) lines.Add($" ip access-group {aclOut} out");
            if (i.NatSide != NatSide.None) lines.Add($" ip nat {i.NatSide.ToString().ToLowerInvariant()}");
            if (i.HelperAddress is { } helper) lines.Add($" ip helper-address {helper}");
        }

        if (i.ClockRate > 0) lines.Add($" clock rate {i.ClockRate}");
        if (i.AutoBandwidthMbps != null) lines.Add($" speed {i.BandwidthMbps}");
        if (i.Duplex != DuplexMode.Auto) lines.Add($" duplex {i.Duplex.ToString().ToLowerInvariant()}");
        lines.Add(i.AdminUp ? " no shutdown" : " shutdown");
        return lines;
    }

    public static string RouteLine(RouteEntry r)
    {
        var target = string.Join(" ", new[] { r.ExitInterfaceName, r.NextHopIp }.Where(s => !string.IsNullOrWhiteSpace(s)));
        return $"ip route {r.NetworkIp} {r.SubnetMask} {target}{(r.AdminDistance != (int)RouteSource.Static ? $" {r.AdminDistance}" : "")}";
    }

    public static IReadOnlyList<string> VlanLines(IEnumerable<Vlan> vlans) =>
        vlans.OrderBy(v => v.VlanId).SelectMany(v => new[] { $"vlan {v.VlanId}", $" name {v.VlanName}" }).ToList();

    public static string RunningConfig(Device d, Project project)
    {
        var lines = new List<string> { "!", $"hostname {d.Hostname}", "!" };
        if (d.IsSwitch && project.Vlans.Count > 0) { lines.AddRange(VlanLines(project.Vlans)); lines.Add("!"); }
        if (d.Type == DeviceType.SwitchL3 && d.IpRoutingEnabled) lines.Add("ip routing");
        if (d.RemoteAccount is { } user)
            lines.Add($"! TopoKurgu terminal {user.User} {(user.CanConfigure ? "admin" : "viewer")}");
        if ((d.IsRouter || d.Type == DeviceType.SwitchL3) && d.Services is { } dhcp)
        {
            lines.AddRange(dhcp.DhcpExcluded.Select(r => $"ip dhcp excluded-address {r}"));
            foreach (var p in dhcp.DhcpPools)
            {
                lines.Add($"ip dhcp pool {p.PoolName}");
                if (Validation.IpMath.TryParseIpv4(p.StartIp, out var st) && Validation.IpMath.TryParseIpv4(p.SubnetMask, out var m))
                    lines.Add($" network {Validation.IpMath.FormatIpv4(st & m)} {p.SubnetMask}");
                if (!string.IsNullOrEmpty(p.DefaultGateway)) lines.Add($" default-router {p.DefaultGateway}");
                if (!string.IsNullOrEmpty(p.DnsServer)) lines.Add($" dns-server {p.DnsServer}");
            }
            lines.Add("!");
        }
        foreach (var i in d.Interfaces.Where(i => i.Media is not (PortMedia.Console or PortMedia.Rs232)))
        {
            lines.AddRange(InterfaceBlock(d, i));
            lines.Add("!");
        }
        foreach (var nic in d.Interfaces.Where(i => i.NatOverloadAcl != null))
            lines.Add($"ip nat inside source list {nic.NatOverloadAcl} interface {nic.Name} overload");
        foreach (var mapping in d.PortForwards)
            lines.Add($"ip nat inside source static tcp {mapping.InsideIp} {mapping.LocalPort} interface {mapping.Outside} {mapping.PublicPort}");
        lines.AddRange(d.Ipv6Routes.Select(r => $"ipv6 route {r.Prefix} {r.NextHop}"));
        if (d.Rip is { } rip) { lines.AddRange(RoutingLines(rip, false)); lines.Add("!"); }
        if (d.Ospf is { } ospf) { lines.AddRange(RoutingLines(ospf, true)); lines.Add("!"); }
        lines.AddRange(d.StaticRoutes.Select(RouteLine));
        lines.Add("!");
        foreach (var acl in d.AccessLists)
        {
            lines.AddRange(AclLines(acl));
            lines.Add("!");
        }
        lines.Add("end");
        return string.Join(Environment.NewLine, lines);
    }

    public static IEnumerable<string> RoutingLines(RoutingProcess process, bool ospf)
    {
        yield return ospf ? $"router ospf {process.ProcessId}" : "router rip";
        if (!ospf) yield return " version 2";
        if (ospf && process.RouterId != null) yield return $" router-id {process.RouterId}";
        if (ospf && process.ReferenceBandwidth != 100) yield return $" auto-cost reference-bandwidth {process.ReferenceBandwidth}";
        foreach (string network in process.Networks) yield return $" network {network}";
        if (!ospf) yield return process.AutoSummary ? " auto-summary" : " no auto-summary";
        foreach (string port in process.PassiveInterfaces) yield return $" passive-interface {port}";
        if (process.OriginateDefault) yield return " default-information originate" + (ospf && process.AlwaysDefault ? " always" : "");
    }

    public static IEnumerable<string> AclLines(AccessList acl)
    {
        if (int.TryParse(acl.Name, out var n) && (n < 100 || acl.Entries.Count > 0))
            return acl.Entries.Select(e => n < 100 ? $"access-list {n} {(e.Permit ? "permit" : "deny")} {e.Source}" : $"access-list {n} {e}");
        return acl.Entries.Select(e => $" {e}").Prepend($"ip access-list extended {acl.Name}");
    }

    /// <summary>Konfigürasyon satırlarını IOS istemleriyle konsol çıktısına çevirir.</summary>
    public static IEnumerable<string> WithPrompts(string hostname, IEnumerable<string> lines)
    {
        string mode = "config";
        foreach (var raw in lines)
        {
            if (raw.StartsWith(' ')) { yield return $"{hostname}({mode})#{raw.Trim()}"; continue; }
            mode = "config";
            yield return $"{hostname}(config)#{raw}";
            if (raw.StartsWith("interface ")) mode = "config-if";
            else if (raw.StartsWith("vlan ")) mode = "config-vlan";
            else if (raw.StartsWith("ip access-list ")) mode = "config-ext-nacl";
            else if (raw.StartsWith("router ")) mode = "config-router";
            else if (raw.StartsWith("ip dhcp pool ")) mode = "dhcp-config";
        }
    }

    public static void SaveStartup(Device device, Project project)
    {
        device.StartupConfigText = RunningConfig(device, project);
        device.StartupAccount = device.RemoteAccount;
    }

    public static bool IsNvramDirty(Device d, Project project) =>
        d.StartupAccount != d.RemoteAccount || d.StartupConfigText != RunningConfig(d, project);
}
