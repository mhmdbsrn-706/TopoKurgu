namespace NetSim.Core.Models;

public sealed class DhcpPool
{
    public string PoolName { get; set; } = "serverPool";
    public bool IsEnabled { get; set; } = true;
    public string DefaultGateway { get; set; } = "";
    public string? DnsServer { get; set; }
    public string StartIp { get; set; } = "";
    public string SubnetMask { get; set; } = "";
    public int MaxUsers { get; set; } = 50;
    public int LeaseSeconds { get; set; } = 86400;
}

public sealed class DhcpLease
{
    public string MacAddress { get; set; } = "";
    public string IpAddress { get; set; } = "";
    public string Hostname { get; set; } = "";
}

public sealed class DnsRecord
{
    public string HostName { get; set; } = "";
    /// <summary>"A", "AAAA" veya "CNAME".</summary>
    public string RecordType { get; set; } = "A";
    public string RecordValue { get; set; } = "";
}

public sealed record MailItem(string Sender, string Recipient, string Subject, string Body);
public sealed record ServiceAccount(string Name, string PasswordHash, bool AllowWrite);

public sealed class ServerServices
{
    public List<string> EnabledServices { get; set; } = [];
    public List<ServiceAccount> Accounts { get; set; } = [];
    public List<MailItem> Mail { get; set; } = [];
    public Dictionary<string, string> Files { get; set; } = new();
    public List<string> Logs { get; set; } = [];
    public string MailDomain { get; set; } = "lab.local";
    public string DialNumber { get; set; } = "";
    public bool IsEnabled(string name) => EnabledServices.Contains(name.ToUpperInvariant());
    public void Enable(string name, bool on)
    {
        name = name.ToUpperInvariant();
        EnabledServices.RemoveAll(s => s == name);
        if (on) EnabledServices.Add(name);
    }

    public bool HttpEnabled { get; set; } = true;
    public List<int> TcpListeners { get; set; } = [];
    public static bool IsCustomPort(int port) => port is >= 1 and <= 65535 and not (21 or 25 or 80 or 110 or 443);
    public string HttpContent { get; set; } = "<h1>TopoKurgu</h1><p>Web sunucusu çalışıyor.</p>";
    public bool DhcpEnabled { get; set; }
    public List<DhcpPool> DhcpPools { get; set; } = new();
    public List<DhcpLease> Leases { get; set; } = new();
    /// <summary>ip dhcp excluded-address "A.B.C.D [A.B.C.D]" (router DHCP).</summary>
    public List<string> DhcpExcluded { get; set; } = new();
    public bool DnsEnabled { get; set; }
    public List<DnsRecord> DnsRecords { get; set; } = new();
}
