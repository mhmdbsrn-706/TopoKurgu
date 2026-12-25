using NetSim.Core.Enums;

namespace NetSim.Core.Models;

public sealed class Link
{
    public Guid LinkId { get; set; } = Guid.NewGuid();
    public CableType CableType { get; set; }
    /// <summary>SerialDCE kablosunda DCE (clock rate) tarafı kaynak arayüzdür.</summary>
    public Guid SourceInterfaceId { get; set; }
    public Guid TargetInterfaceId { get; set; }
    public double LatencyMs { get; set; } = 1.0;

    public bool Touches(Guid interfaceId) => SourceInterfaceId == interfaceId || TargetInterfaceId == interfaceId;
    public Guid PeerOf(Guid interfaceId) => interfaceId == SourceInterfaceId ? TargetInterfaceId : SourceInterfaceId;
}

public sealed class Vlan
{
    public int VlanId { get; set; }
    public string VlanName { get; set; } = "";
}

/// <summary>Tuval notu (IsArea=false) ya da renkli alan kutusu (IsArea=true). Yalnız görsel; simülasyonu etkilemez.</summary>
public sealed class CanvasNote
{
    public Guid NoteId { get; set; } = Guid.NewGuid();
    public string Text { get; set; } = "";
    public bool IsArea { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public float Width { get; set; }
    public float Height { get; set; }
    /// <summary>ARGB.</summary>
    public int Color { get; set; }
}

public sealed class Project
{
    public Guid ProjectId { get; set; } = Guid.NewGuid();
    public string ProjectName { get; set; } = "Adsız Proje";
    public string SchemaVersion { get; set; } = "1.0";
    public string TopologyType { get; set; } = "Custom";
    public string? Difficulty { get; set; }
    public Dictionary<int, RackState> RackStates { get; set; } = [];
    [System.Text.Json.Serialization.JsonRequired]
    public List<Device> Devices { get; set; } = new();
    public List<Link> Links { get; set; } = new();
    public List<Vlan> Vlans { get; set; } = new();
    public List<AssessmentRule> AssessmentRules { get; set; } = new();
    public List<Assessment.SavedReport> Reports { get; set; } = [];
    [System.Text.Json.Serialization.JsonIgnore] public Guid? LoadedVersion { get; set; }
    public List<CanvasNote> Notes { get; set; } = new();

    public (Device Device, NetworkInterface Interface)? FindInterfaceOwner(Guid interfaceId)
    {
        foreach (var d in Devices)
            foreach (var i in d.Interfaces)
                if (i.InterfaceId == interfaceId) return (d, i);
        return null;
    }

    public Link? FindLink(Guid interfaceId) => Links.FirstOrDefault(l => l.Touches(interfaceId));

    public Device? FindDevice(string hostname) =>
        Devices.FirstOrDefault(d => string.Equals(d.Hostname, hostname, StringComparison.OrdinalIgnoreCase));

    public IEnumerable<Link> LinksOf(Device device) =>
        Links.Where(l => device.Interfaces.Any(i => l.Touches(i.InterfaceId)));

    /// <summary>Bir porta tek kablo takılabilir (Bölüm 4.2).</summary>
    public Link Connect(NetworkInterface source, NetworkInterface target, CableType cable)
    {
        if (source == target) throw new InvalidOperationException("Bir port kendine bağlanamaz.");
        if (FindLink(source.InterfaceId) is not null) throw new InvalidOperationException($"{source.Name} portu dolu.");
        if (FindLink(target.InterfaceId) is not null) throw new InvalidOperationException($"{target.Name} portu dolu.");
        var link = new Link { CableType = cable, SourceInterfaceId = source.InterfaceId, TargetInterfaceId = target.InterfaceId };
        Links.Add(link);
        return link;
    }
}
