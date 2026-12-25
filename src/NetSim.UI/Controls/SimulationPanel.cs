using NetSim.Core.Enums;
using NetSim.Core.Models;
using NetSim.Core.Simulation;
using NetSim.UI.Theme;

namespace NetSim.UI.Controls;

/// <summary>
/// Simulation modu sağ paneli: Back, Capture/Forward, Auto Capture/Play, hız, protokol filtreleri ve Event List.
/// Motor PDU'nun tüm yolunu önceden hesaplar; panel bunu adım adım tuvalde canlandırır.
/// </summary>
public sealed class SimulationPanel : Panel
{
    private static readonly ProtocolType[] Supported = Enum.GetValues<ProtocolType>();
    public event Action? CloseRequested;

    private readonly TopologyCanvasControl _canvas;
    private readonly DataGridView _events = ThemePalette.StyleGrid(new DataGridView
    {
        Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false,
        AutoGenerateColumns = false, BackgroundColor = Color.White, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
    });
    private readonly Label _position = new() { Dock = DockStyle.Top, Height = Px(42), Padding = Space(2, 4, 0, 0) };
    private readonly Button _play;
    private readonly TrackBar _speed = new() { Minimum = 1, Maximum = 10, Value = 4, TickFrequency = 1, Width = Px(220) };
    private readonly List<(CheckBox Box, ProtocolType Protocol)> _filters = new();
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 30 };
    private SimulationPlayback? _playback;
    private Action? _onFinished;
    private IReadOnlyList<SimulationEvent> _all = [];

    /// <summary>Event List'te çift tıklanan olay: (tüm olaylar, indeks) → PDU Information.</summary>
    public event Action<IReadOnlyList<SimulationEvent>, int>? InspectRequested;
    private float _progress = 1f;
    private bool _playing;

    public SimulationPanel(TopologyCanvasControl canvas)
    {
        _canvas = canvas;
        Dock = DockStyle.Right;
        Width = Px(465);
        BackColor = Color.White;
        Padding = Space(14, 8, 12, 8);
        Paint += (_, e) => { using var pen = new Pen(ThemePalette.Border); e.Graphics.DrawLine(pen, 0, 0, 0, Height); };

        var controls = new FlowLayoutPanel { Dock = DockStyle.Top, Height = Px(48), WrapContents = false };
        _play = ThemePalette.PrimaryButton("▶ Oynat", UiSize(106, 36), (_, _) => TogglePlay());
        controls.Controls.AddRange(
        [
            ThemePalette.FlatButton("◀ Geri", UiSize(72, 36), (_, _) => Back()),
            ThemePalette.FlatButton("Yakala / İleri ▶", UiSize(126, 36), (_, _) => { _playing = false; Forward(); }),
            _play,
            ThemePalette.FlatButton("Sıfırla", UiSize(72, 36), (_, _) => Restart()),
        ]);

        var speedRow = new FlowLayoutPanel { Dock = DockStyle.Top, Height = Px(42) };
        speedRow.Controls.Add(new Label { Text = "Oynatma hızı", AutoSize = true, Margin = Space(3, 8, 3, 3) });
        _speed.TickStyle = TickStyle.None;
        speedRow.Controls.Add(_speed);
        var filterBox = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Visible = false };
        foreach (var p in Supported)
        {
            var box = new CheckBox { Text = p.ToString().ToUpperInvariant(), Checked = true, AutoSize = true, Padding = Space(2), Font = UiFont("Segoe UI", 8.5f, FontStyle.Bold) };
            box.CheckedChanged += (_, _) => ApplyFilter();
            _filters.Add((box, p));
            filterBox.Controls.Add(box);
        }

        _events.Columns.AddRange(
        [
            Column(nameof(SimulationEvent.Time), "ms"),
            Column(nameof(SimulationEvent.FromDevice), "Önceki"),
            Column(nameof(SimulationEvent.AtDevice), "Cihaz"),
            Column(nameof(SimulationEvent.Protocol), "Tür"),
            Column(nameof(SimulationEvent.Info), "Bilgi"),
        ]);
        foreach (var (index, weight) in new[] { (0, 60f), (1, 100f), (2, 100f), (3, 83f), (4, 125f) }) _events.Columns[index].FillWeight = weight;
        for (int i = 0; i < 4; i++) _events.Columns[i].MinimumWidth = Px(64);
        _events.Columns[3].MinimumWidth = Px(80);
        _events.DefaultCellStyle.Padding = Space(2, 0, 0, 0);
        _events.DefaultCellStyle.Font = UiFont("Segoe UI", 8.4f);
        _events.Columns[4].DefaultCellStyle.WrapMode = DataGridViewTriState.False;
        _events.CellPainting += (_, e) =>
        {
            if (e.RowIndex < 0 || e.Value is not ProtocolType p || e.Graphics == null) return;
            e.PaintBackground(e.CellBounds, (e.State & DataGridViewElementStates.Selected) != 0);
            var rect = Rectangle.Inflate(e.CellBounds, -3, -5);
            Ui.FillPill(e.Graphics, rect, ThemePalette.ForProtocol(p));
            using var font = UiFont("Segoe UI", 8f, FontStyle.Bold);
            TextRenderer.DrawText(e.Graphics, p.ToString().ToUpperInvariant(), font, rect, ThemePalette.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
            e.Handled = true;
        };

        // Dock: Fill önce, Top'lar ters sırada (son eklenen en üstte).
        AutoScroll = true;
        AutoScrollMinSize = UiSize(0, 390);
        filterBox.VisibleChanged += (_, _) => AutoScrollMinSize = new Size(0, Px(390) + (filterBox.Visible ? filterBox.Height : 0));
        Controls.Add(_events);
        Controls.Add(new Label { Text = "Olay Listesi", Dock = DockStyle.Top, Height = Px(30), Font = UiFont("Segoe UI", 11f, FontStyle.Bold), Padding = Space(0, 6, 0, 0) });
        Controls.Add(_position);
        Controls.Add(filterBox);
        var filters = ThemePalette.FlatButton("Protokol filtreleri  ⌄", UiSize(0, 30), (_, _) => filterBox.Visible = !filterBox.Visible);
        filters.Dock = DockStyle.Top;
        Controls.Add(filters);
        Controls.Add(speedRow);
        Controls.Add(controls);
        var header = new Panel { Dock = DockStyle.Top, Height = Px(43) };
        header.Controls.Add(ThemePalette.Heading("Simülasyon Paneli"));
        var close = ThemePalette.FlatButton("×", UiSize(36, 36), (_, _) => CloseRequested?.Invoke());
        close.Dock = DockStyle.Right;
        header.Controls.Add(close);
        Controls.Add(header);

        _events.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex < 0 || _playback is null || e.RowIndex >= _playback.Played.Count) return;
            var picked = _playback.Played[e.RowIndex];
            int index = _all.ToList().FindIndex(x => ReferenceEquals(x, picked));
            if (index >= 0) InspectRequested?.Invoke(_all, index);
        };
        _timer.Tick += (_, _) => Tick();
        UpdateView();
    }

    private static DataGridViewTextBoxColumn Column(string prop, string header) => new() { DataPropertyName = prop, HeaderText = header };

    private IEnumerable<ProtocolType> VisibleProtocols() => _filters.Where(f => f.Box.Checked).Select(f => f.Protocol);

    private float StepDurationMs => 1500f / _speed.Value;

    /// <summary>Yeni PDU'yu oynatmaya hazırlar. <paramref name="onFinished"/> son adım oynayınca (veya panel durdurulunca) bir kez çağrılır.</summary>
    public void Load(IReadOnlyList<SimulationEvent> events, Action onFinished)
    {
        Stop();
        _all = events;
        _playback = new SimulationPlayback(events, VisibleProtocols());
        _onFinished = onFinished;
        UpdateView();
    }

    public void Stop()
    {
        _timer.Stop();
        _playing = false;
        _progress = 1f;
        Finish();
        _playback = null;
        UpdateView();
    }

    private void Finish()
    {
        var callback = _onFinished;
        _onFinished = null;
        callback?.Invoke();
    }

    private void Forward()
    {
        if (_playback is null) return;
        if (!_playback.Forward())
        {
            _playing = false;
            Finish();
            UpdateView();
            return;
        }
        _progress = 0f;
        _timer.Start();
        UpdateView();
    }

    private void Back()
    {
        if (_playback?.Back() != true) return;
        _timer.Stop();
        _playing = false;
        _progress = 1f;
        UpdateView();
    }

    private void Restart()
    {
        if (_playback is null) return;
        _timer.Stop();
        _playing = false;
        _playback.Reset();
        _progress = 1f;
        UpdateView();
    }

    private void TogglePlay()
    {
        if (_playback is null) return;
        _playing = !_playing;
        if (_playing && !_timer.Enabled)
        {
            if (_playback.IsFinished) _playback.Reset();
            Forward();
        }
        UpdateView();
    }

    private void Tick()
    {
        _progress += _timer.Interval / StepDurationMs;
        if (_progress < 1f) { UpdateEnvelopes(); return; }

        _progress = 1f;
        _timer.Stop();
        if (_playback!.IsFinished) { _playing = false; Finish(); }
        else if (_playing) { Forward(); return; }
        UpdateView();
    }

    private void ApplyFilter()
    {
        if (_playback is null) return;
        _timer.Stop();
        _playing = false;
        _playback.SetFilter(VisibleProtocols());
        _progress = 1f;
        UpdateView();
    }

    private void UpdateEnvelopes()
    {
        var project = _canvas.Project;
        var envelopes = new List<(Device, Device, ProtocolType)>();
        if (_playback is not null && project is not null)
            foreach (var e in _playback.CurrentEvents)
                if (project.FindDevice(e.FromDevice) is { } from && project.FindDevice(e.AtDevice) is { } at)
                    envelopes.Add((from, at, e.Protocol));
        _canvas.SetEnvelopes(envelopes, _progress);
    }

    private void UpdateView()
    {
        UpdateEnvelopes();
        _play.Text = _playing ? "Ⅱ Duraklat" : "▶ Oynat";

        if (_playback is null)
        {
            _events.DataSource = null;
            _position.Text = "Basit PDU ile trafik oluşturun. Ayrıntılar için olaya çift tıklayın.";
            return;
        }
        var played = _playback.Played;
        _events.DataSource = played.ToList();
        if (played.Count > 0)
        {
            _events.ClearSelection();
            _events.Rows[^1].Selected = true;
            _events.FirstDisplayedScrollingRowIndex = played.Count - 1;
        }
        _position.Text = _playback.StepCount == 0
            ? "Filtreye uyan olay yok."
            : $"Adım {_playback.Step + 1} / {_playback.StepCount}{(_playback.IsFinished ? " — tamamlandı" : "")}";
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _timer.Dispose();
        base.Dispose(disposing);
    }
}
