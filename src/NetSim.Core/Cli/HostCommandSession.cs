using System.Text;
using NetSim.Core.Models;
using NetSim.Core.Simulation;
using NetSim.Core.Validation;

namespace NetSim.Core.Cli;

/// <summary>PC/Server Command Prompt (Bölüm 4.4): ipconfig, ping, tracert, arp -a, nslookup.</summary>
public sealed class HostCommandSession(Device device, SimulationEngine engine)
{
    public string Prompt => "C:\\>";

    public CliResult Execute(string line)
    {
        var t = line.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (t.Length == 0) return new("");
        if (!device.Powered) return new("Cihaz kapalı.");
        var command = t[0].ToLowerInvariant();
        if (command is "ping" or "ping6" or "tracert" or "tracert6" && t.Length > 1 && t[^1].Contains(':'))
        {
            var r = command.StartsWith("ping") ? engine.Ping6(device, t[^1]) : engine.Trace6(device, t[^1]);
            return new(r.Message, Events: r.Events);
        }
        if (command == "nslookup" && t.Length == 3 && t[1].Equals("-type=AAAA", StringComparison.OrdinalIgnoreCase))
        {
            var answer = engine.Resolve6(device, t[2]);
            return new(answer.Message, Events: answer.Events);
        }
        if (command == "time") return new(DateTimeOffset.UtcNow.AddSeconds(device.ClockOffsetSeconds).ToString("u"));
        if (command == "ipconfig" && t.Length == 2 && t[1] == "/renew6" && Nic is { } nic)
        {
            var r = engine.AutoConfigure6(device, nic);
            return new(r.Message, r.Success, r.Events);
        }
        return command switch
        {
            "ipconfig" => IpConfig(t),
            "ping" when t.Length > 1 => Ping(t[1]),
            "tracert" when t.Length > 1 => Tracert(t[1]),
            "arp" when t.Length > 1 && t[1] == "-a" => Arp(),
            "nslookup" when t.Length > 1 => NsLookup(t[1]),
            "telnet" when t.Length > 1 => Telnet(t[1], t.Length > 2 && int.TryParse(t[2], out var port) && port is > 0 and < 65536 ? port : 23),
            "help" or "?" => new("Komutlar: ipconfig [/all | /renew | /renew6], time, ping6, tracert6, ping <ip|ad>, tracert <ip|ad>, arp -a, nslookup <ad>, telnet <ip|ad> [port]"),
            _ => new("Invalid Command."),
        };
    }

    private NetworkInterface? Nic => SimulationEngine.HostNic(device);

    private CliResult IpConfig(string[] t)
    {
        var nic = Nic;
        if (nic is null) return new("Ağ arayüzü yok.");
        if (t.Length > 1 && t[1].Equals("/renew", StringComparison.OrdinalIgnoreCase))
        {
            if (!nic.DhcpEnabled) return new("DHCP bu arayüzde etkin değil (IP Configuration'da DHCP seçin).");
            var r = engine.RenewDhcp(device);
            return new(r.Success ? Summary(nic, all: false) : r.Message, Changed: r.Success, Events: r.Events);
        }
        bool all = t.Length > 1 && t[1].Equals("/all", StringComparison.OrdinalIgnoreCase);
        return new(Summary(nic, all));
    }

    private string Summary(NetworkInterface nic, bool all)
    {
        var sb = new StringBuilder("\nFastEthernet0 Connection:(default port)\n\n");
        if (all)
        {
            sb.Append($"   Physical Address................: {nic.MacAddress}\n");
            sb.Append($"   DHCP Enabled....................: {(nic.DhcpEnabled ? "Yes" : "No")}\n");
        }
        if (nic.Ipv6Address != null) sb.Append($"   IPv6 Address....................: {nic.Ipv6Address}/{nic.Ipv6Prefix}\n   IPv6 Gateway....................: {nic.Ipv6Gateway ?? "—"}\n");
        foreach (var port in device.Interfaces.Where(i => i.Media == Enums.PortMedia.DialUp)) sb.Append($"   PPP.............................: {port.IpAddress}\n");
        sb.Append($"   IPv4 Address....................: {nic.IpAddress ?? "0.0.0.0"}\n");
        sb.Append($"   Subnet Mask.....................: {nic.SubnetMask ?? "0.0.0.0"}\n");
        sb.Append($"   Default Gateway.................: {nic.DefaultGateway ?? "0.0.0.0"}\n");
        if (all) sb.Append($"   DNS Servers.....................: {device.DnsServer ?? "0.0.0.0"}\n");
        return sb.ToString();
    }

    /// <summary>Ad ya da IP → adres. Ad için DNS trafiği olaylara eklenir.</summary>
    private uint? Lookup(string target, List<SimulationEvent> events, out string error)
    {
        error = "";
        if (IpMath.TryParseIpv4(target, out var ip)) return ip;
        var r = engine.Resolve(device, target);
        events.AddRange(r.Events);
        if (!r.Success) error = r.Message;
        return r.Success ? r.Address : null;
    }

    private CliResult Ping(string target)
    {
        var events = new List<SimulationEvent>();
        if (Lookup(target, events, out _) is not uint dst)
            return new($"Ping request could not find host {target}. Please check the name and try again.", Events: events);

        string shown = IpMath.FormatIpv4(dst);
        var sb = new StringBuilder($"\nPinging {(shown == target ? shown : $"{target} [{shown}]")} with 32 bytes of data:\n\n");
        int received = 0;
        double offset = events.Count > 0 ? events[^1].Time : 0;
        for (int n = 0; n < 4; n++)
        {
            var r = engine.Ping(device, dst);
            events.AddRange(r.Events.Select(e => e with { Time = e.Time + offset + n * 1000 }));
            if (r.Success) received++;
            sb.Append(r.Success ? $"Reply from {shown}: bytes=32 time<1ms TTL={r.ReplyTtl}\n" : r.Message + "\n");
        }
        sb.Append($"\nPing statistics for {shown}:\n    Packets: Sent = 4, Received = {received}, Lost = {4 - received} ({(4 - received) * 25}% loss),\n");
        return new(sb.ToString(), Events: events);
    }

    private CliResult Tracert(string target)
    {
        var events = new List<SimulationEvent>();
        if (Lookup(target, events, out _) is not uint dst)
            return new($"Unable to resolve target system name {target}.", Events: events);
        var sb = new StringBuilder($"\nTracing route to {IpMath.FormatIpv4(dst)} over a maximum of 30 hops:\n\n");
        foreach (var h in engine.Traceroute(device, dst))
            sb.Append(h.Address is null ? $"  {h.Hop,-3}   *        *        *     Request timed out.\n" : $"  {h.Hop,-3}   0 ms     0 ms     0 ms     {h.Address}\n");
        sb.Append("\nTrace complete.\n");
        return new(sb.ToString(), Events: events);
    }

    /// <summary>TCP port yoklaması; ACL testleri için (ör. telnet 172.20.10.20 1433).</summary>
    private CliResult Telnet(string target, int port)
    {
        var events = new List<SimulationEvent>();
        if (Lookup(target, events, out var error) is not uint dst) return new($"Host name lookup failure: {target} ({error})", Events: events);
        var r = engine.TcpConnect(device, dst, port);
        events.AddRange(r.Events);
        if (!r.Success && r.Events.Any(e => e.AtDevice == device.Hostname && e.Frame?.Ip?.App is TcpProbe { Flag: TcpFlag.Rst }))
            return new($"Trying {IpMath.FormatIpv4(dst)} {port} ...\n% Connection refused ({r.Message})", Events: events);
        return new(r.Success ? $"Trying {IpMath.FormatIpv4(dst)} {port} ...Open" : $"Trying {IpMath.FormatIpv4(dst)} {port} ...\n% Connection timed out; remote host not responding\n({r.Message})", Events: events);
    }

    private CliResult Arp()
    {
        var table = engine.GetArpTable(device);
        if (table.Count == 0) return new("No ARP Entries Found");
        var sb = new StringBuilder($"  {"Internet Address",-22}{"Physical Address",-22}Type\n");
        foreach (var (ip, mac) in table) sb.Append($"  {IpMath.FormatIpv4(ip),-22}{mac,-22}dynamic\n");
        return new(sb.ToString());
    }

    private CliResult NsLookup(string name)
    {
        var r = engine.Resolve(device, name);
        string server = device.DnsServer ?? "Unknown";
        return new(r.Success
            ? $"Server: {server}\nAddress: {server}\n\nNon-authoritative answer:\nName:\t{name}\nAddress:  {IpMath.FormatIpv4(r.Address!.Value)}"
            : $"Server: {server}\nAddress: {server}\n\n*** {server} can't find {name}: {r.Message}", Events: r.Events);
    }
}
