using NetSim.Core.Enums;
using NetSim.Core.Models;

namespace NetSim.Core.Simulation;

public enum TcpFlag { Syn, SynAck, Ack, Rst }

public sealed record TcpProbe : AppMessage
{
    public TcpProbe(TcpFlag flag, int port, int clientPort = 1025)
        : base(ProtocolType.Tcp, flag is TcpFlag.SynAck or TcpFlag.Rst ? port : clientPort,
            flag is TcpFlag.SynAck or TcpFlag.Rst ? clientPort : port) => Flag = flag;

    public TcpFlag Flag { get; }
    public int Port => IsResponse ? SrcPort : DstPort;
    public int ClientPort => IsResponse ? DstPort : SrcPort;
    public bool IsResponse => Flag is TcpFlag.SynAck or TcpFlag.Rst;
    public string Summary => $"TCP {(Flag == TcpFlag.SynAck ? "SYN-ACK" : Flag.ToString().ToUpperInvariant())} {SrcPort} → {DstPort}";
}

public sealed partial class SimulationEngine
{
    private (Guid Server, int Seq, int Port, int ClientPort)? _halfOpen;
    private bool _established;
    internal Guid? ConnectedDevice { get; private set; }

    private static bool Listening(Device device, int port)
    {
        if (device.Type == DeviceType.Printer) return port == 9100;
        if (device.IsRouter && port == 23) return device.RemoteAccount != null;
        if (device.Type != DeviceType.Server || device.Services is not { } s) return false;
        return port switch
        {
            80 or 443 => s.HttpEnabled,
            21 => s.IsEnabled("FTP"),
            25 or 110 => s.IsEnabled("EMAIL"),
            _ => s.TcpListeners.Contains(port)
        };
    }

    // Aynı kullanıcı işlemi boyunca tek bekleyen bağlantı vardır.
    private TcpProbe? AcceptTcp(Device server, int seq, TcpProbe tcp)
    {
        if (seq != _awaiting.Seq) return null;
        var key = (server.DeviceId, seq, tcp.DstPort, tcp.SrcPort);
        if (tcp.Flag == TcpFlag.Syn)
        {
            bool open = Listening(server, tcp.DstPort);
            if (open) _halfOpen = key;
            return new(open ? TcpFlag.SynAck : TcpFlag.Rst, tcp.DstPort, tcp.SrcPort);
        }
        if (tcp.Flag == TcpFlag.Ack && _halfOpen == key)
        {
            _established = true;
            ConnectedDevice = server.DeviceId;
            _halfOpen = null;
        }
        return null;
    }

    private string? Handshake(Device client, uint dst, string? ip6, int port, int local = 1025)
    {
        ConnectedDevice = null;
        if (!client.Powered) return "Cihaz kapalı.";
        if (port is < 1 or > 65535) return "Geçersiz TCP portu.";
        bool SendFlag(TcpFlag flag)
        {
            var msg = new TcpProbe(flag, port, local);
            if (ip6 != null) return SendApp6(client, ip6, msg);
            if (!SendApp(client, dst, msg)) return false;
            Run();
            return true;
        }
        _halfOpen = null;
        _established = false;
        if (!SendFlag(TcpFlag.Syn)) return "Hedefe rota yok.";
        var answer = (ip6 != null ? _answer6?.App : _answer?.App) as TcpProbe;
        if (answer != null && (answer.DstPort != local || answer.SrcPort != port)) return "TCP yanıt portları eşleşmedi.";
        if (answer?.Flag == TcpFlag.Rst) return $"TCP {port} bağlantısı reddedildi (RST).";
        if (answer?.Flag == TcpFlag.SynAck && SendFlag(TcpFlag.Ack) && _established) return null;
        return _dropReason ?? $"TCP {port} bağlantı zaman aşımı.";
    }
}
