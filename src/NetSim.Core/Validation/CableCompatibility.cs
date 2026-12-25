using NetSim.Core.Enums;
using NetSim.Core.Models;

namespace NetSim.Core.Validation;

/// <summary>Bölüm 4.2 kablo–cihaz uyumluluk matrisi. Auto-MDIX kapalı kabul edilir.</summary>
public static class CableCompatibility
{
    // Aynı sınıf (DTE–DTE veya anahtarlama–anahtarlama) çapraz, farklı sınıf düz kablo ister.
    private static bool IsSwitchClass(DeviceType t) =>
        t is DeviceType.SwitchL2 or DeviceType.SwitchL3 or DeviceType.Hub or DeviceType.AccessPoint;

    public static CableType ExpectedCopperCable(DeviceType a, DeviceType b) =>
        IsSwitchClass(a) == IsSwitchClass(b) ? CableType.CopperCrossOver : CableType.CopperStraightThrough;

    public static LinkState Evaluate(Device a, NetworkInterface ia, Device b, NetworkInterface ib, CableType cable)
    {
        bool mediaOk = cable switch
        {
            CableType.CopperStraightThrough or CableType.CopperCrossOver => ia.Media == PortMedia.Copper && ib.Media == PortMedia.Copper,
            CableType.Fiber => ia.Media == PortMedia.Fiber && ib.Media == PortMedia.Fiber,
            CableType.SerialDCE or CableType.SerialDTE => ia.Media == PortMedia.Serial && ib.Media == PortMedia.Serial,
            CableType.Console => (ia.Media, ib.Media) is (PortMedia.Console, PortMedia.Rs232) or (PortMedia.Rs232, PortMedia.Console),
            CableType.DialUp => ia.Media == PortMedia.DialUp && ib.Media == PortMedia.DialUp,
            CableType.Wireless => (ia.Media, ib.Media) is (PortMedia.Copper, PortMedia.Wireless) or (PortMedia.Wireless, PortMedia.Copper),
            _ => false,
        };
        if (!mediaOk) return LinkState.MediaMismatch;
        if (cable == CableType.Wireless && (a.Ssid.Length == 0 || a.Ssid != b.Ssid || a.WifiKeyHash != b.WifiKeyHash)) return LinkState.Down;
        if (cable == CableType.DialUp && a.Services?.IsEnabled("PPP") != true && b.Services?.IsEnabled("PPP") != true) return LinkState.Down;
        if (cable is CableType.CopperStraightThrough or CableType.CopperCrossOver && cable != ExpectedCopperCable(a.Type, b.Type))
            return LinkState.Down;
        if (cable == CableType.Fiber && ia.BandwidthMbps != ib.BandwidthMbps) return LinkState.MediaMismatch;
        return LinkState.Up;
    }

    public static LinkState EvaluateLink(Project project, Link link)
    {
        var a = project.FindInterfaceOwner(link.SourceInterfaceId);
        var b = project.FindInterfaceOwner(link.TargetInterfaceId);
        if (a is null || b is null) return LinkState.Down;
        var (da, ia) = a.Value;
        var (db, ib) = b.Value;
        if (da.RackNumber != db.RackNumber && link.CableType is CableType.Fiber or CableType.CopperStraightThrough or CableType.CopperCrossOver)
        {
            bool Patched(Device d) => !project.RackStates.TryGetValue(d.RackNumber, out var state) ||
                (link.CableType == CableType.Fiber ? state.Fiber : state.Copper);
            if (!Patched(da) || !Patched(db)) return LinkState.Down;
        }
        if (!da.Powered || !db.Powered || !ia.AdminUp || !ib.AdminUp) return LinkState.Down;

        var state = Evaluate(da, ia, db, ib, link.CableType);
        if (state != LinkState.Up) return state;

        if (link.CableType is CableType.SerialDCE or CableType.SerialDTE)
        {
            var dce = link.CableType == CableType.SerialDCE ? ia : ib;
            if (dce.ClockRate <= 0) return LinkState.Down; // clock rate yoksa line protocol down
        }
        if (ia.PortMode == SwitchPortMode.Trunk && ib.PortMode == SwitchPortMode.Trunk && ia.NativeVlanId != ib.NativeVlanId)
            return LinkState.NativeVlanMismatch;
        return LinkState.Up;
    }

    /// <summary>Native VLAN uyuşmazlığı uyarıdır; trafik yine akar.</summary>
    public static bool IsForwarding(LinkState state) => state is LinkState.Up or LinkState.NativeVlanMismatch;
}
