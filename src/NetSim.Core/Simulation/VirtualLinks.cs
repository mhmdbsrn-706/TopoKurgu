using NetSim.Core.Enums;
using NetSim.Core.Models;
using NetSim.Core.Validation;

namespace NetSim.Core.Simulation;

public sealed partial class SimulationEngine
{
    public ServiceResult Dial(Device client, string number, string user, string password)
    {
        Begin(client);
        var servers = project.Devices.Where(d => d.Powered && d != client && d.Services is { } s &&
            s.IsEnabled("PPP") && s.DialNumber == number).ToList();
        if (!client.Powered || !client.IsHost || string.IsNullOrWhiteSpace(number) || servers.Count != 1)
            return Svc(false, "Numaraya ulaşılamadı veya birden çok sunucu aynı numarayı kullanıyor.");
        if (client.Interfaces.Any(i => i.Media == PortMedia.DialUp && project.FindLink(i.InterfaceId) != null))
            return Svc(false, "Önce mevcut aramayı sonlandırın.");
        var server = servers[0];
        _events.Add(new(1, server.Hostname, client.Hostname, ProtocolType.Ppp, "LCP • Bağlantı isteği"));
        if (LabAccounts.Login(server.Services!, user, password) == null)
        {
            _events.Add(new(2, client.Hostname, server.Hostname, ProtocolType.Ppp, "Kimlik doğrulama reddedildi"));
            return Svc(false, "Kullanıcı veya parola hatalı.");
        }
        uint net = 0x64400000;
        var addresses = project.Devices.SelectMany(d => d.Interfaces).Select(i => i.IpAddress).ToHashSet();
        while (addresses.Contains(Fmt(net + 1)) || addresses.Contains(Fmt(net + 2))) net += 4;
        NetworkInterface Peer(Device owner, uint address)
        {
            var port = new NetworkInterface { Name = $"PPP-{address}", Media = PortMedia.DialUp,
                IpAddress = Fmt(address), SubnetMask = "255.255.255.252", BandwidthMbps = 1,
                MacAddress = DeviceFactory.NewMac() };
            owner.Interfaces.Add(port);
            return port;
        }
        var local = Peer(client, net + 2);
        var remote = Peer(server, net + 1);
        project.Connect(local, remote, CableType.DialUp).LatencyMs = 35;
        _events.Add(new(2, client.Hostname, server.Hostname, ProtocolType.Ppp, $"IPCP • {local.IpAddress} ↔ {remote.IpAddress}"));
        return Svc(true, $"PPP bağlı • istemci {local.IpAddress} • sunucu {remote.IpAddress}", net + 1);
    }

    public ServiceResult JoinWifi(Device client, string ssid, string key)
    {
        Begin(client);
        var ap = project.Devices.FirstOrDefault(d => d.Type == DeviceType.AccessPoint && d.Powered && d.Ssid == ssid &&
            (d.WifiKeyHash == "" ? key == "" : LabAccounts.Matches(key, d.WifiKeyHash)));
        if (!client.IsHost || !client.Powered || ap == null || string.IsNullOrWhiteSpace(ssid))
            return Svc(false, "Kablosuz ağ bulunamadı veya anahtar hatalı.");
        var nic = HostNic(client);
        if (nic == null || !nic.AdminUp || project.FindLink(nic.InterfaceId) != null)
            return Svc(false, "Önce mevcut bağlantıyı ayırıp ağ kartını açın.");
        var radio = new NetworkInterface { Name = $"WiFi-{client.DeviceId.ToString("N")[..8]}", Media = PortMedia.Wireless,
            PortMode = SwitchPortMode.Access, AccessVlanId = HostNic(ap)?.AccessVlanId ?? 1, MacAddress = DeviceFactory.NewMac() };
        ap.Interfaces.Add(radio);
        client.Ssid = ssid;
        client.WifiKeyHash = ap.WifiKeyHash;
        project.Connect(nic, radio, CableType.Wireless).LatencyMs = 3;
        return Svc(true, $"{ssid} • {ap.Hostname} ağına bağlandı.");
    }

    public ServiceResult Disconnect(Device client, CableType type)
    {
        Begin(client);
        if (type is not (CableType.Wireless or CableType.DialUp)) return Svc(false, "Geçersiz bağlantı.");
        var link = project.LinksOf(client).FirstOrDefault(l => l.CableType == type);
        if (link == null) return Svc(false, "Etkin bağlantı yok.");
        foreach (var id in new[] { link.SourceInterfaceId, link.TargetInterfaceId })
        {
            if (project.FindInterfaceOwner(id) is not { } peer) continue;
            if (peer.Interface.Media is PortMedia.DialUp or PortMedia.Wireless) peer.Device.Interfaces.Remove(peer.Interface);
            else { peer.Device.Ssid = ""; peer.Device.WifiKeyHash = ""; }
        }
        project.Links.Remove(link);
        ResetTables();
        return Svc(true, "Bağlantı sonlandırıldı.");
    }
}
