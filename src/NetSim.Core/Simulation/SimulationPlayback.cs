using NetSim.Core.Enums;

namespace NetSim.Core.Simulation;

/// <summary>
/// Simulation modu oynatıcısı: aynı zamandaki olaylar bir "capture" adımıdır.
/// Step == -1 başlangıçtır (henüz paket yolda değil). Filtre gizli protokollerin adımlarını atlar.
/// </summary>
public sealed class SimulationPlayback
{
    private readonly IReadOnlyList<SimulationEvent> _all;
    private List<SimulationEvent> _visible = new();
    private List<double> _times = new();

    public SimulationPlayback(IReadOnlyList<SimulationEvent> events, IEnumerable<ProtocolType> visibleProtocols)
    {
        _all = events;
        SetFilter(visibleProtocols);
    }

    public int Step { get; private set; } = -1;
    public int StepCount => _times.Count;
    public bool IsFinished => Step >= StepCount - 1;
    public double? CurrentTime => Step >= 0 ? _times[Step] : null;

    public IReadOnlyList<SimulationEvent> CurrentEvents =>
        Step < 0 ? [] : _visible.Where(e => e.Time == _times[Step]).ToList();

    /// <summary>Şu ana kadar yakalanmış (Event List'te görünen) olaylar.</summary>
    public IReadOnlyList<SimulationEvent> Played =>
        Step < 0 ? [] : _visible.Where(e => e.Time <= _times[Step]).ToList();

    public bool Forward()
    {
        if (IsFinished) return false;
        Step++;
        return true;
    }

    public bool Back()
    {
        if (Step < 0) return false;
        Step--;
        return true;
    }

    public void Reset() => Step = -1;

    /// <summary>Filtre değişince oynatma konumu (zaman) korunur.</summary>
    public void SetFilter(IEnumerable<ProtocolType> visibleProtocols)
    {
        var current = CurrentTime;
        var set = visibleProtocols.ToHashSet();
        _visible = _all.Where(e => set.Contains(e.Protocol)).ToList();
        _times = _visible.Select(e => e.Time).Distinct().Order().ToList();
        Step = current is double t ? _times.Count(x => x <= t) - 1 : -1;
    }
}
