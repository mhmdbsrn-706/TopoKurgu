using System.Security.Cryptography;
using NetSim.Core.Enums;
using NetSim.Core.Models;

namespace NetSim.Core.Simulation;

// Deneme hesapları ve kablosuz ağ anahtarları proje dosyasına açık metin olarak yazılmaz.
public static class LabAccounts
{
    public static string Hash(string secret)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(16);
        return Convert.ToBase64String(salt) + "." + Convert.ToBase64String(Derive(secret, salt));
    }

    private static byte[] Derive(string value, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(value, salt, 100_000, HashAlgorithmName.SHA256, 32);

    public static bool Matches(string secret, string hash)
    {
        if (string.IsNullOrEmpty(secret) || string.IsNullOrEmpty(hash)) return false;
        var parts = hash.Split('.');
        if (parts.Length != 2) return false;
        try
        {
            return CryptographicOperations.FixedTimeEquals(Derive(secret, Convert.FromBase64String(parts[0])), Convert.FromBase64String(parts[1]));
        }
        catch (FormatException) { return false; }
    }

    public static bool Save(ServerServices server, string user, string password, bool write)
    {
        if (string.IsNullOrWhiteSpace(user) || user.Any(char.IsWhiteSpace) || user.Contains('@') || string.IsNullOrEmpty(password)) return false;
        server.Accounts.RemoveAll(a => a.Name.Equals(user, StringComparison.OrdinalIgnoreCase));
        server.Accounts.Add(new(user, Hash(password), write));
        return true;
    }

    public static ServiceAccount? Login(ServerServices s, string user, string password) =>
        s.Accounts.FirstOrDefault(a => a.Name.Equals(user, StringComparison.OrdinalIgnoreCase) && Matches(password, a.PasswordHash));
}

public sealed record ServiceMessage(ProtocolType Type, int Port, string Operation, string? Status = null)
    : AppMessage(Type, Status == null ? 1030 : Port, Status == null ? Port : 1030);

public sealed record LabRequest(ProtocolType Protocol, string Operation = "", string User = "", string Password = "",
    string Name = "", string Data = "", string Subject = "");

public sealed partial class SimulationEngine
{
    // İstek içeriği sadece bu değiş tokuş boyunca bellekte kalır. Olay listesi parola taşımaz.
    private LabRequest? _request;
    private (bool Ok, string Text)? _serviceReply;

    private static (string Name, int Port) Endpoint(ProtocolType p) => p switch
    {
        ProtocolType.Ftp => ("FTP", 21), ProtocolType.Tftp => ("TFTP", 69),
        ProtocolType.Syslog => ("SYSLOG", 514), ProtocolType.Aaa => ("AAA", 1812),
        ProtocolType.Ntp => ("NTP", 123), ProtocolType.Smtp => ("EMAIL", 25),
        ProtocolType.Pop3 => ("EMAIL", 110), ProtocolType.Print => ("PRINT", 9100),
        _ => ("", 0)
    };

    public ServiceResult Request(Device client, string host, LabRequest request)
    {
        Begin(client);
        var (name, port) = Endpoint(request.Protocol);
        if (port == 0 || !client.Powered) return Svc(false, "Hizmet geçersiz veya cihaz kapalı.");
        var ip6 = Ipv6.Address(host);
        uint dst = 0;
        if (ip6 == null)
        {
            var resolved = ResolveInternal(client, host);
            if (!resolved.Success || resolved.Address == null) return resolved;
            dst = resolved.Address.Value;
        }
        NextExchange(client);
        _request = request;
        _serviceReply = null;
        try
        {
            var msg = new ServiceMessage(request.Protocol, port, request.Operation.ToUpperInvariant());
            if (msg.Transport == "TCP" && !(ip6 == null ? OwnsIp(client, dst) : Owns6(client, ip6)))
            {
                if (Handshake(client, dst, ip6, port, msg.SrcPort) is { } error) return Svc(false, error);
                NextExchange(client);
            }
            if (ip6 != null)
            {
                if (Owns6(client, ip6)) _serviceReply = ExecuteService(client, ip6, request, name);
                else if (!SendApp6(client, ip6, msg)) return Svc(false, "IPv6 rotası bulunamadı.");
                else if (_answer6?.App is not ServiceMessage && request.Protocol != ProtocolType.Syslog)
                    return Svc(false, $"{name} yanıt vermedi.");
            }
            else if (OwnsIp(client, dst))
            {
                _serviceReply = ExecuteService(client, Fmt(dst), request, name);
            }
            else
            {
                if (!SendApp(client, dst, msg)) return Svc(false, "Sunucuya rota yok.");
                Run();
                if (_answer?.App is not ServiceMessage && request.Protocol != ProtocolType.Syslog)
                    return Svc(false, _dropReason ?? $"{name} yanıt vermedi.");
            }
            if (_serviceReply is not { } reply) return Svc(false, _dropReason ?? $"{name} yanıt vermedi.");
            if (reply.Ok && request.Protocol == ProtocolType.Ntp && long.TryParse(reply.Text, out var time))
            {
                client.ClockOffsetSeconds = time - DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                return Svc(true, $"Saat eşitlendi • {DateTimeOffset.FromUnixTimeSeconds(time):u}");
            }
            return Svc(reply.Ok, reply.Text, ip6 == null ? dst : null, reply.Text);
        }
        finally { _request = null; _serviceReply = null; }
    }

    private void HandleService(Device dev, IpPacket pkt, ServiceMessage msg)
    {
        if (msg.Status != null)
        {
            if (Awaiting(dev, pkt)) _answer ??= pkt;
            return;
        }
        if (pkt.Seq != _awaiting.Seq || ServiceResponse(dev, Fmt(pkt.Src), msg) is not { } response) return;
        Originate(dev, new IpPacket(pkt.Dst, pkt.Src, Limits.DefaultTtl, IcmpKind.EchoReply, pkt.Seq, response with { DstPort = msg.SrcPort }));
    }

    private ServiceMessage? ServiceResponse(Device dev, string source, ServiceMessage msg)
    {
        if (_request is not { } request || _serviceReply != null) return null;
        _serviceReply = ExecuteService(dev, source, request, Endpoint(request.Protocol).Name);
        if (_serviceReply is not { } reply || request.Protocol == ProtocolType.Syslog) return null;
        return new ServiceMessage(msg.Type, msg.Port, msg.Operation, reply.Ok ? "OK" : "ERROR");
    }

    private static (bool Ok, string Text)? ExecuteService(Device dev, string source, LabRequest q, string name)
    {
        if (q.Protocol == ProtocolType.Print && dev.Type == DeviceType.Printer)
        {
            if (string.IsNullOrWhiteSpace(q.Data)) return (false, "Boş baskı işi.");
            dev.PrintQueue.Add($"{source} • {q.Data}");
            return (true, $"Yazdırma kuyruğu • {dev.PrintQueue.Count} iş");
        }
        if (dev.Services is not { } s || !s.IsEnabled(name)) return null;
        void Log(string text)
        {
            s.Logs.Add($"{DateTimeOffset.UtcNow.AddSeconds(dev.ClockOffsetSeconds):u} {source} • {text}");
            if (s.Logs.Count > 500) s.Logs.RemoveAt(0);
        }
        if (q.Protocol == ProtocolType.Syslog)
        {
            if (string.IsNullOrWhiteSpace(q.Data)) return (false, "İleti boş.");
            Log(q.Data);
            return (true, "Günlük kaydı alındı.");
        }
        if (q.Protocol == ProtocolType.Ntp)
            return (true, (DateTimeOffset.UtcNow.ToUnixTimeSeconds() + dev.ClockOffsetSeconds).ToString());

        ServiceAccount? account = null;
        if (q.Protocol != ProtocolType.Tftp)
        {
            account = LabAccounts.Login(s, q.User, q.Password);
            if (q.Protocol == ProtocolType.Aaa)
                Log($"AAA {q.User} • {(account == null ? "Access-Reject" : "Access-Accept")}");
            if (account == null) return (false, "Access-Reject • Kullanıcı veya parola hatalı.");
        }
        switch (q.Protocol)
        {
            case ProtocolType.Aaa:
                return (true, $"Access-Accept • {(account!.AllowWrite ? "Okuma ve yazma" : "Salt okuma")}");
            case ProtocolType.Smtp:
                var recipient = s.Accounts.FirstOrDefault(a => $"{a.Name}@{s.MailDomain}".Equals(q.Name, StringComparison.OrdinalIgnoreCase));
                if (recipient == null) return (false, "550 • Bu sunucuda alıcı bulunamadı.");
                s.Mail.Add(new($"{account!.Name}@{s.MailDomain}", $"{recipient.Name}@{s.MailDomain}", q.Subject, q.Data));
                return (true, "250 • İleti teslim edildi.");
            case ProtocolType.Pop3:
                var inbox = s.Mail.Where(m => m.Recipient.Equals($"{account!.Name}@{s.MailDomain}", StringComparison.OrdinalIgnoreCase));
                return (true, string.Join("\n\n", inbox.Select(m => $"{m.Sender} • {m.Subject}\n{m.Body}").DefaultIfEmpty("Gelen kutusu boş.")));
            case ProtocolType.Tftp:
            case ProtocolType.Ftp:
                if (q.Operation.Equals("LIST", StringComparison.OrdinalIgnoreCase) && q.Protocol == ProtocolType.Ftp)
                    return (true, string.Join("\n", s.Files.Keys.DefaultIfEmpty("Dosya yok.")));
                if (string.IsNullOrWhiteSpace(q.Name) || q.Name.IndexOfAny(['/', '\\', ':']) >= 0) return (false, "Geçersiz sanal dosya adı.");
                if (q.Operation.Equals("GET", StringComparison.OrdinalIgnoreCase))
                    return s.Files.TryGetValue(q.Name, out var content) ? (true, content) : (false, "Dosya bulunamadı.");
                if (!q.Operation.Equals("PUT", StringComparison.OrdinalIgnoreCase)) return (false, "GET veya PUT seçin.");
                if (account is { AllowWrite: false }) return (false, "Yazma yetkisi yok.");
                s.Files[q.Name] = q.Data;
                return (true, $"{q.Name} kaydedildi.");
            default: return null;
        }
    }
}
