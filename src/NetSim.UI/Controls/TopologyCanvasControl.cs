using System.Drawing.Drawing2D;
using NetSim.Core;
using NetSim.Core.Commands;
using NetSim.Core.Enums;
using NetSim.Core.Models;
using NetSim.Core.Validation;
using NetSim.UI.Theme;
using LinkState = NetSim.Core.Enums.LinkState;

namespace NetSim.UI.Controls;

public enum CanvasTool { Select, Delete, Place, Cable, Pdu, Inspect, Note, Area }

/// <summary>Logical tuval: yerleştirme, taşıma, kablolama, silme, zoom/pan, Simple PDU seçimi.</summary>
public sealed partial class TopologyCanvasControl : Control
{
    private const float DevW = 64, DevH = 44;
    private static readonly Font LabelFont = new("Segoe UI", 8.5f);
    private static readonly Font PortFont = new("Segoe UI", 7.5f);
    private static readonly StringFormat Centered = new() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

    private Project? _project;
    private DeviceType _placeType;
    private CableType _cableType;
    private Device? _first, _drag;
    private NetworkInterface? _firstPort;
    private PointF _dragOrigin;
    private Point _lastMouse;
    private bool _panning;
    private float _zoom = 1f;
    private PointF _pan;
    private bool _autoCable;
    private CanvasNote? _dragNote;
    private PointF? _areaStart;
    private RectangleF _areaPreview;
    private readonly List<RectangleF> _occupied = [];
    private readonly ToolTip _tip = new() { InitialDelay = 400, ReshowDelay = 100, AutoPopDelay = 15000 };
    private Device? _hover;
    private static readonly Color[] AreaColors =
        [Color.FromArgb(60, 59, 130, 246), Color.FromArgb(60, 34, 197, 94), Color.FromArgb(60, 249, 115, 22), Color.FromArgb(60, 168, 85, 247), Color.FromArgb(60, 234, 179, 8)];

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public UndoRedoManager? History { get; set; }
    public CanvasTool Tool { get; private set; } = CanvasTool.Select;
    public Device? Selected { get; private set; }

    public event Action<Device>? DeviceActivated;
    public event Action<Device, Device>? PduRequested;
    public event Action<Device>? InspectRequested;
    /// <summary>Bilgi balonu metni (çalışma alanı motoru doldurur: rota/ARP özeti).</summary>
    [System.ComponentModel.Browsable(false), System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Func<Device, string>? DeviceSummary { get; set; }
    public event Action<string>? StatusChanged;
    public event Action? TopologyChanged;

    internal const string DeviceFormat = "NetSimStudio.DeviceType";

    private bool AcceptDevice(DragEventArgs e, out DeviceType type)
    {
        type = default;
        bool valid = Project != null && e.AllowedEffect.HasFlag(DragDropEffects.Copy)
            && e.Data is DataObject data && data.TryGetData<string>(DeviceFormat, out var name)
            && Enum.TryParse(name, out type) && Enum.IsDefined(type);
        e.Effect = valid ? DragDropEffects.Copy : DragDropEffects.None;
        return valid;
    }

    public TopologyCanvasControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        DoubleBuffered = true;
        TabStop = true;
        AccessibleName = "Mantıksal ağ tuvali";
        AccessibleDescription = "Ok tuşları ile cihaz seçin. Enter ile yapılandırmayı, F6 ile tuvali açın.";
        AllowDrop = true;
        DragEnter += (sender, e) => AcceptDevice(e, out _);
        DragDrop += (sender, e) =>
        {
            if (!AcceptDevice(e, out var type)) return;
            _placeType = type;
            AddDevice(ToWorld(PointToClient(new Point(e.X, e.Y))));
        };
        BackColor = ThemePalette.Canvas;
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Project? Project
    {
        get => _project;
        set { _project = value; Selected = null; _drag = null; _moving.Clear(); _hover = null; _pan = default; _zoom = 1; SetTool(CanvasTool.Select); }
    }

    public void BeginPlace(DeviceType type) { SetTool(CanvasTool.Place); _placeType = type; Status($"{ThemePalette.DeviceName(type)}: yerleştirmek için tuvale tıklayın (sağ tık iptal)."); }
    public void BeginCable(CableType cable) { SetTool(CanvasTool.Cable); _cableType = cable; Status($"{ThemePalette.CableName(cable)}: ilk cihazı seçin."); }
    /// <summary>Packet Tracer "Automatically Choose Connection Type": kablo tipi ve portlar cihazlara göre seçilir.</summary>
    public void BeginAutoCable() { SetTool(CanvasTool.Cable); _autoCable = true; Status("Otomatik kablo: ilk cihazı seçin."); }

    public void SetTool(CanvasTool tool)
    {
        Tool = tool;
        _first = null;
        _autoCable = false;
        _areaStart = null;
        Cursor = tool == CanvasTool.Select ? Cursors.Default : Cursors.Cross;
        Status(tool switch
        {
            CanvasTool.Delete => "Silmek için cihaz veya kabloya tıklayın.",
            CanvasTool.Pdu => "Basit PDU: kaynak cihazı seçin.",
            CanvasTool.Inspect => "İncele: tablolarını görmek için cihaza tıklayın (ARP, MAC, yönlendirme).",
            CanvasTool.Note => "Not: tuvalde not eklenecek yere tıklayın.",
            CanvasTool.Area => "Alan: dikdörtgeni sürükleyerek çizin.",
            _ => "Hazır.",
        });
        Invalidate();
    }

    public void DeleteSelected() { if (Selected is not null && _project!.Devices.Contains(Selected)) DeleteDevice(Selected); }

    public void Fit()
    {
        if (_project is null || _project.Devices.Count == 0) return;
        var bounds = _project.Devices.Select(d => new RectangleF(d.PosX - 74, d.PosY - 54, 148, 124))
            .Concat(_project.Notes.Select(n => new RectangleF(n.X, n.Y, n.Width, n.Height))).Aggregate(RectangleF.Union);
        bounds.Inflate(20, 12);
        _zoom = Math.Clamp(Math.Min(Width / bounds.Width, Height / bounds.Height), 0.3f, 1.45f);
        _pan = new PointF((Width - bounds.Width * _zoom) / 2 - bounds.Left * _zoom, (Height - bounds.Height * _zoom) / 2 - bounds.Top * _zoom);
        Invalidate();
    }

    // Kabin ve tuval aynı komut geçmişini ve port seçim kurallarını kullanır.
    public void RackClick(Device d, Control host, Point location)
    {
        if (Tool == CanvasTool.Cable) PickCable(d, location, host);
        else { Selected = d; Invalidate(); }
    }

    public void RackAdd(DeviceType type)
    {
        var p = _project!;
        int slot = 0;
        PointF point;
        do { point = new PointF(110 + slot % 7 * 150, 90 + slot / 7 * 125); slot++; }
        while (p.Devices.Any(d => Math.Abs(d.PosX - point.X) < 96 && Math.Abs(d.PosY - point.Y) < 86));
        _placeType = type;
        AddDevice(point);
    }

    public void SetRackState(int rack, RackState state)
    {
        var project = Project!;
        var before = project.RackStates.GetValueOrDefault(rack) ?? new RackState();
        void Apply(RackState value)
        {
            project.RackStates[rack] = value;
            RackState.Layout(project);
        }
        Run("Kabin durumu", () => Apply(state), () => Apply(before));
    }

    public void TogglePower(Device d)
    {
        bool before = d.PowerOn;
        Run("Güç", () => d.PowerOn = !before, () => d.PowerOn = before);
    }

    private void Status(string text) => StatusChanged?.Invoke(text);

    private void Run(string name, Action execute, Action undo)
    {
        if (History is null) execute(); else History.Execute(new DelegateCommand(name, execute, undo));
        TopologyChanged?.Invoke();
        Invalidate();
    }

    private PointF ToWorld(Point p) => new((p.X - _pan.X) / _zoom, (p.Y - _pan.Y) / _zoom);

    private Device? HitDevice(PointF w) =>
        _project?.Devices.LastOrDefault(d => Math.Abs(w.X - d.PosX) <= DevW / 2 && Math.Abs(w.Y - d.PosY) <= DevH / 2 + 14);

    private Link? HitLink(PointF w)
    {
        if (_project is null) return null;
        foreach (var l in _project.Links)
        {
            if (Ends(l) is { } ends && DistanceToSegment(w, Center(ends.A), Center(ends.B)) < 6 / _zoom) return l;
        }
        return null;
    }

    private (Device A, Device B)? Ends(Link l)
    {
        var a = _project!.FindInterfaceOwner(l.SourceInterfaceId);
        var b = _project.FindInterfaceOwner(l.TargetInterfaceId);
        return a is null || b is null ? null : (a.Value.Device, b.Value.Device);
    }

    private static PointF Center(Device d) => new(d.PosX, d.PosY);

    /// <summary>Önce notlar (üstte çizilir), sonra alanların kenar/etiket bölgesi; alan içi cihaz seçimini engellemez.</summary>
    private CanvasNote? HitNote(PointF w)
    {
        if (_project is null) return null;
        var note = _project.Notes.LastOrDefault(n => !n.IsArea && new RectangleF(n.X, n.Y, n.Width, n.Height).Contains(w));
        return note ?? _project.Notes.LastOrDefault(n => n.IsArea && new RectangleF(n.X, n.Y, n.Width, 26).Contains(w));
    }

    private static float DistanceToSegment(PointF p, PointF a, PointF b)
    {
        float dx = b.X - a.X, dy = b.Y - a.Y, len2 = dx * dx + dy * dy;
        float t = len2 == 0 ? 0 : Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2, 0, 1);
        float x = a.X + t * dx - p.X, y = a.Y + t * dy - p.Y;
        return MathF.Sqrt(x * x + y * y);
    }

    // ---------- Fare ----------
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (_project is null) return;
        if (e.Button == MouseButtons.Right) { SetTool(CanvasTool.Select); return; }

        var w = ToWorld(e.Location);
        var dev = HitDevice(w);
        if (e.Button == MouseButtons.Left && Tool == CanvasTool.Area) { _areaStart = w; _areaPreview = RectangleF.Empty; return; }
        if (e.Button == MouseButtons.Left && dev is null && HitNote(w) is { } note && Tool is CanvasTool.Select or CanvasTool.Delete)
        {
            if (Tool == CanvasTool.Delete) { DeleteNote(note); return; }
            _dragNote = note;
            _dragOrigin = new PointF(note.X, note.Y);
            _lastMouse = e.Location;
            return;
        }
        if (e.Button == MouseButtons.Middle || (e.Button == MouseButtons.Left && dev is null && Tool == CanvasTool.Select))
        {
            Selected = null;
            _panning = true;
            _lastMouse = e.Location;
            Invalidate();
            return;
        }
        if (e.Button != MouseButtons.Left) return;

        switch (Tool)
        {
            case CanvasTool.Place: AddDevice(w); break;
            case CanvasTool.Delete:
                if (dev is not null) DeleteDevice(dev);
                else if (HitLink(w) is { } link) DeleteLink(link);
                break;
            case CanvasTool.Cable when dev is not null && _autoCable: AutoCable(dev); break;
            case CanvasTool.Cable when dev is not null: PickCable(dev, e.Location); break;
            case CanvasTool.Inspect when dev is not null: InspectRequested?.Invoke(dev); break;
            case CanvasTool.Note: AddNote(w); break;
            case CanvasTool.Pdu when dev is not null: PickPdu(dev); break;
            case CanvasTool.Select when dev is not null:
                Selected = _drag = dev;
                _moving = Members(dev).ToDictionary(member => member, Center);
                _dragOrigin = Center(dev);
                _lastMouse = e.Location;
                Invalidate();
                break;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        float dx = e.X - _lastMouse.X, dy = e.Y - _lastMouse.Y;
        if (_panning) { _pan = new PointF(_pan.X + dx, _pan.Y + dy); }
        else if (_drag is not null)
        {
            foreach (var member in _moving.Keys) { member.PosX += dx / _zoom; member.PosY += dy / _zoom; }
        }
        else if (_dragNote is not null) { _dragNote.X += dx / _zoom; _dragNote.Y += dy / _zoom; }
        else if (_areaStart is { } start)
        {
            var w = ToWorld(e.Location);
            _areaPreview = RectangleF.FromLTRB(Math.Min(start.X, w.X), Math.Min(start.Y, w.Y), Math.Max(start.X, w.X), Math.Max(start.Y, w.Y));
        }
        else { UpdateHover(e.Location); return; }
        _lastMouse = e.Location;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _panning = false;
        if (_areaStart is not null)
        {
            _areaStart = null;
            if (_areaPreview.Width > 40 && _areaPreview.Height > 30) AddArea(_areaPreview);
            _areaPreview = RectangleF.Empty;
            Invalidate();
            return;
        }
        if (_dragNote is { } note)
        {
            _dragNote = null;
            PointF nf = _dragOrigin, nt = new(note.X, note.Y);
            if (nf != nt) Run("Notu taşı", () => { note.X = nt.X; note.Y = nt.Y; }, () => { note.X = nf.X; note.Y = nf.Y; });
            return;
        }
        if (_drag is not { } d) return;
        _drag = null;
        var before = _moving;
        _moving = [];
        if (_dragOrigin != Center(d)) RecordMovement(before);
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        var w = ToWorld(e.Location);
        if (Tool != CanvasTool.Select) return;
        if (HitDevice(w) is { } d) DeviceActivated?.Invoke(d);
        else if (HitNote(w) is { } note && Prompt(note.IsArea ? "Alan etiketi:" : "Not metni:", note.Text) is { } text)
        {
            var old = note.Text;
            Run("Notu düzenle", () => note.Text = text, () => note.Text = old);
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        ZoomAt(e.Location, e.Delta > 0 ? 1.1f : 1 / 1.1f);
    }

    public float Zoom => _zoom;

    /// <summary>Araç çubuğu: görünüm merkezine göre yakınlaştır; factor 0 → %100.</summary>
    public void ZoomBy(float factor) => ZoomAt(new Point(Width / 2, Height / 2), factor == 0 ? 1 / _zoom : factor);

    private void ZoomAt(Point anchor, float factor)
    {
        var w = ToWorld(anchor);
        _zoom = Math.Clamp(_zoom * factor, 0.3f, 3f);
        _pan = new PointF(anchor.X - w.X * _zoom, anchor.Y - w.Y * _zoom);
        Invalidate();
    }

    private void UpdateHover(Point location)
    {
        var dev = Tool is CanvasTool.Select or CanvasTool.Inspect ? HitDevice(ToWorld(location)) : null;
        if (dev == _hover) return;
        _hover = dev;
        _tip.SetToolTip(this, dev is null ? null : DeviceSummary?.Invoke(dev) ?? dev.Hostname);
    }

    // ---------- İşlemler (geri alınabilir) ----------
    private static string? Prompt(string label, string value)
    {
        var text = Microsoft.VisualBasic.Interaction.InputBox(label, "TopoKurgu", value);
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim(); // boş = iptal
    }

    private void AddNote(PointF w)
    {
        if (Prompt("Not metni:", "") is not { } text) { SetTool(CanvasTool.Select); return; }
        var p = _project!;
        var note = new CanvasNote { Text = text, X = w.X, Y = w.Y, Width = Px(180), Height = Px(70), Color = Color.FromArgb(254, 243, 199).ToArgb() };
        Run("Not ekle", () => p.Notes.Add(note), () => p.Notes.Remove(note));
        SetTool(CanvasTool.Select);
    }

    private void AddArea(RectangleF r)
    {
        var p = _project!;
        var label = Prompt("Alan etiketi (ör. HQ LAN 10.10.1.0/24):", "") ?? "Alan";
        var area = new CanvasNote { Text = label, IsArea = true, X = r.X, Y = r.Y, Width = r.Width, Height = r.Height, Color = AreaColors[p.Notes.Count(n => n.IsArea) % AreaColors.Length].ToArgb() };
        Run("Alan ekle", () => p.Notes.Insert(0, area), () => p.Notes.Remove(area));
        SetTool(CanvasTool.Select);
    }

    private void DeleteNote(CanvasNote note)
    {
        var p = _project!;
        int index = p.Notes.IndexOf(note);
        Run("Not sil", () => p.Notes.Remove(note), () => p.Notes.Insert(Math.Min(index, p.Notes.Count), note));
    }

    /// <summary>Kablo tipi ve portlar otomatik: önce bakır (düz/çapraz kurala göre), yoksa fiber, yoksa seri (DCE).</summary>
    private void AutoCable(Device dev)
    {
        if (_first is null) { _first = dev; Status($"{dev.Hostname} seçildi; ikinci cihazı seçin."); Invalidate(); return; }
        if (dev == _first) return;
        var a = _first;
        foreach (var cable in new[] { CableCompatibility.ExpectedCopperCable(a.Type, dev.Type), CableType.Fiber, CableType.SerialDCE })
        {
            _cableType = cable;
            if (FreePorts(a).FirstOrDefault() is not { } pa || FreePorts(dev).FirstOrDefault() is not { } pb) continue;
            _first = a;
            _firstPort = pa;
            PortChosen(dev, pb);
            return;
        }
        Status($"{a.Hostname} ile {dev.Hostname} arasında uygun boş port çifti yok.");
        SetTool(CanvasTool.Select);
    }

    private void AddDevice(PointF w)
    {
        var p = _project!;
        if (p.Devices.Count >= Limits.MaxDevices) { Status($"En fazla {Limits.MaxDevices} cihaz eklenebilir."); return; }
        var d = DeviceFactory.Create(_placeType, p, w.X, w.Y);
        Run($"{d.Hostname} ekle", () => p.Devices.Add(d), () => p.Devices.Remove(d));
        SetTool(CanvasTool.Select);
        Status($"{d.Hostname} eklendi. Yapılandırmak için çift tıklayın.");
    }

    private void DeleteDevice(Device d)
    {
        var p = _project!;
        var links = p.LinksOf(d).ToList();
        var group = Members(d).ToArray();
        var remaining = group.Length == 2 ? group.Single(x => x != d) : null;
        var oldName = d.ClusterName;
        int index = p.Devices.IndexOf(d);
        if (Selected == d) Selected = null;
        if (_first == d) SetTool(CanvasTool.Select);
        Run($"{d.Hostname} sil",
            () => { p.Devices.Remove(d); foreach (var l in links) p.Links.Remove(l); if (remaining != null) remaining.ClusterName = null; },
            () => { p.Devices.Insert(Math.Min(index, p.Devices.Count), d); p.Links.AddRange(links); if (remaining != null) remaining.ClusterName = oldName; });
        Status($"{d.Hostname} ve {links.Count} kablo silindi (Ctrl+Z ile geri alınabilir).");
    }

    private void DeleteLink(Link l)
    {
        var p = _project!;
        Run("Kablo sil", () => p.Links.Remove(l), () => p.Links.Add(l));
    }

    private ContextMenuStrip? _portMenu;

    /// <summary>Tıklanan cihazın kabloya uygun boş portları menüyle sorulur (Packet Tracer davranışı).</summary>
    private void PickCable(Device dev, Point at, Control? host = null)
    {
        if (dev == _first) return;
        var ports = FreePorts(dev).ToList();
        if (ports.Count == 0) { Status($"{dev.Hostname} üzerinde bu kablo için boş port yok."); return; }
        // Closed içinde yok edilemez: WinForms menüyü tıklama olayından önce kapatır ve seçim kaybolur.
        _portMenu?.Dispose();
        var menu = _portMenu = new ContextMenuStrip();
        foreach (var port in ports) menu.Items.Add(port.Name, null, (_, _) => PortChosen(dev, port));
        StudioLook.StyleStrip(menu);
        menu.Show(host ?? this, at);
    }

    private void PortChosen(Device dev, NetworkInterface port)
    {
        if (_first is null || _firstPort is null)
        {
            _first = dev;
            _firstPort = port;
            Status($"{dev.Hostname} {port.Name} seçildi; ikinci cihazı seçin.");
            Invalidate();
            return;
        }
        var (fromDev, a, p) = (_first, _firstPort, _project!);
        if (!p.Devices.Contains(fromDev) || !p.Devices.Contains(dev) || p.FindLink(a.InterfaceId) != null || p.FindLink(port.InterfaceId) != null)
        {
            SetTool(CanvasTool.Select);
            Status("Portlar değişti. Kabloyu yeniden seçin.");
            return;
        }
        Link? link = null;
        Run("Kablo ekle",
            () => { if (link is null) link = p.Connect(a, port, _cableType); else p.Links.Add(link); },
            () => p.Links.Remove(link!));
        Status($"{fromDev.Hostname} {a.Name} ↔ {dev.Hostname} {port.Name}: {ThemePalette.LinkName(CableCompatibility.EvaluateLink(p, link!))}");
        SetTool(CanvasTool.Select);
    }

    private IEnumerable<NetworkInterface> FreePorts(Device d)
    {
        var media = _cableType switch
        {
            CableType.Fiber => PortMedia.Fiber,
            CableType.SerialDCE or CableType.SerialDTE => PortMedia.Serial,
            CableType.Console => d.IsHost ? PortMedia.Rs232 : PortMedia.Console,
            CableType.Wireless => PortMedia.Wireless,
            _ => PortMedia.Copper,
        };
        return d.Interfaces.Where(i => i.Media == media && i.ParentInterfaceName is null && _project!.FindLink(i.InterfaceId) is null);
    }

    private void PickPdu(Device dev)
    {
        if (_first is null) { _first = dev; Status($"Kaynak {dev.Hostname}; hedef cihazı seçin."); Invalidate(); return; }
        var src = _first;
        _first = null;
        Invalidate();
        PduRequested?.Invoke(src, dev);
    }

    // ---------- Çizim ----------
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (_project is null) return;

        // Noktalı ızgara zemin (tasarım): görünür alanda 24px aralık
        float step = 17 * _zoom, ox = ((_pan.X % step) + step) % step, oy = ((_pan.Y % step) + step) % step;
        using (var dot = new SolidBrush(DarkCanvas ? Color.FromArgb(53, 70, 96) : Color.FromArgb(203, 213, 225)))
            for (float x = ox; x < Width; x += step)
                for (float y = oy; y < Height; y += step)
                    g.FillRectangle(dot, x, y, 1.6f, 1.6f);

        g.TranslateTransform(_pan.X, _pan.Y);
        g.ScaleTransform(_zoom, _zoom);

        foreach (var n in _project.Notes.Where(n => n.IsArea)) DrawArea(g, n);
        if (_areaStart is not null && !_areaPreview.IsEmpty)
        {
            using var pen = new Pen(ThemePalette.Accent, 1.5f) { DashStyle = DashStyle.Dash };
            g.DrawRectangle(pen, _areaPreview.X, _areaPreview.Y, _areaPreview.Width, _areaPreview.Height);
        }
        _occupied.Clear();
        _captions.Clear();
        DrawClusters(g);
        foreach (var d in _project.Devices)
        {
            var label = g.MeasureString(d.Hostname, LabelFont);
            _occupied.Add(new RectangleF(d.PosX - 33, d.PosY - 23, 66, 47));
            _occupied.Add(new RectangleF(d.PosX - label.Width / 2 - 4, d.PosY + 24, label.Width + 8, label.Height + 2));
        }
        foreach (var l in _project.Links) DrawLink(g, l);
        DrawClusterTitles(g);
        foreach (var d in _project.Devices) DrawDevice(g, d);
        foreach (var n in _project.Notes.Where(n => !n.IsArea)) DrawNote(g, n);
        foreach (var (from, to, protocol) in _envelopes)
        {
            PointF a = Center(from), b = Center(to);
            DrawEnvelope(g, new PointF(a.X + (b.X - a.X) * _envelopeProgress, a.Y + (b.Y - a.Y) * _envelopeProgress), ThemePalette.ForProtocol(protocol));
        }
    }

    // ---------- Simulation modu: PDU zarfları ----------
    private IReadOnlyList<(Device From, Device To, ProtocolType Protocol)> _envelopes = [];
    private float _envelopeProgress;

    /// <summary>Zarfları From→To hattında <paramref name="progress"/> (0..1) konumunda çizer.</summary>
    public void SetEnvelopes(IReadOnlyList<(Device From, Device To, ProtocolType Protocol)> envelopes, float progress)
    {
        _envelopes = envelopes;
        _envelopeProgress = Math.Clamp(progress, 0f, 1f);
        Invalidate();
    }

    private static void DrawEnvelope(Graphics g, PointF c, Color color)
    {
        var r = new RectangleF(c.X - 11, c.Y - 8, 22, 15);
        using var fill = new SolidBrush(color);
        using var pen = new Pen(Color.FromArgb(60, 60, 60), 1.2f);
        g.FillRectangle(fill, r);
        g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
        g.DrawLines(pen, [new PointF(r.Left, r.Top), new PointF(c.X, c.Y + 1), new PointF(r.Right, r.Top)]);
    }

    private void DrawLink(Graphics g, Link l)
    {
        var src = _project!.FindInterfaceOwner(l.SourceInterfaceId);
        var dst = _project.FindInterfaceOwner(l.TargetInterfaceId);
        if (src is null || dst is null) return;
        PointF a = Center(src.Value.Device), b = Center(dst.Value.Device);

        using var pen = l.CableType switch
        {
            CableType.CopperCrossOver => new Pen(CableColor, 1.8f) { DashStyle = DashStyle.Dash },
            CableType.SerialDCE or CableType.SerialDTE => new Pen(ThemePalette.LinkDown, 2f),
            CableType.Wireless => new Pen(ThemePalette.Accent, 2f) { DashStyle = DashStyle.Dot },
            CableType.DialUp => new Pen(Color.MediumPurple, 2f) { DashStyle = DashStyle.Dash },
            CableType.Console => new Pen(Color.SkyBlue, 1.6f) { DashStyle = DashStyle.Dot },
            CableType.Fiber => new Pen(Color.DarkOrange, 2f),
            _ => new Pen(CableColor, 1.8f),
        };
        if (l.CableType is CableType.SerialDCE or CableType.SerialDTE)
        {
            float x = (a.X + b.X) / 2, y = (a.Y + b.Y) / 2;
            g.DrawLines(pen, new PointF[] { a, new(x + 7, y - 6), new(x - 7, y + 6), b });
            if (_zoom >= .7f && Math.Abs(b.X - a.X) > 300 &&
                src.Value.Interface.TryGetIpv4(out var ip, out var mask) &&
                dst.Value.Interface.TryGetIpv4(out var other, out var otherMask) &&
                mask == otherMask && (ip & mask) == (other & mask))
            {
                var caption = $"Seri WAN • {IpMath.FormatIpv4(ip & mask)}/{IpMath.GetPrefixLength(mask)}";
                var size = g.MeasureString(caption, PortFont);
                var bounds = new RectangleF(x - size.Width / 2, y + 38, size.Width, size.Height);
                if (!_occupied.Any(bounds.IntersectsWith))
                {
                    _occupied.Add(bounds);
                    using var bg = new SolidBrush(BackColor);
                    g.FillRectangle(bg, bounds);
                    g.DrawString(caption, PortFont, Ink, bounds.Location);
                }
            }
        }
        else g.DrawLine(pen, a, b);

        var state = CableCompatibility.EvaluateLink(_project, l);
        var color = state switch
        {
            LinkState.Up => ThemePalette.LinkUp,
            LinkState.Down => ThemePalette.LinkDown,
            _ => ThemePalette.LinkWarn,
        };
        using var brush = new SolidBrush(color);
        float dx = b.X - a.X, dy = b.Y - a.Y;
        float length = MathF.Max(1, MathF.Sqrt(dx * dx + dy * dy));
        float offset = Math.Min(.39f, 54 / length);
        foreach (var (t, name) in new[] { (offset, src.Value.Interface.Name), (1 - offset, dst.Value.Interface.Name) })
        {
            var p = new PointF(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
            g.FillEllipse(brush, p.X - 4.5f, p.Y - 4.5f, 9, 9);
            if (_zoom >= .7f && Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) > 125)
            {
                var text = ThemePalette.ShortPort(name);
                var size = g.MeasureString(text, PortFont);
                float half = size.Width / 2, h = size.Height;
                PointF[] options = [new(-half, -h - 5), new(7, -h / 2), new(-size.Width - 7, -h / 2), new(-half, 5)];
                foreach (var pos in options.OrderByDescending(pos => Math.Abs((pos.X + half) * dy - (pos.Y + h / 2) * dx)))
                {
                    var box = new RectangleF(p.X + pos.X, p.Y + pos.Y, size.Width, h);
                    if (_occupied.Any(box.IntersectsWith)) continue;
                    _occupied.Add(box);
                    using var backing = new SolidBrush(Color.FromArgb(220, BackColor));
                    g.FillRectangle(backing, box);
                    g.DrawString(text, PortFont, Ink, box.Location);
                    break;
                }
            }
        }
    }

    private void DrawArea(Graphics g, CanvasNote n)
    {
        var r = new RectangleF(n.X, n.Y, n.Width, n.Height);
        var c = Color.FromArgb(n.Color);
        using (var path = Ui.Rounded(r, 10))
        {
            using var fill = new SolidBrush(Color.FromArgb(16, c));
            using var pen = new Pen(Color.FromArgb(177, 191, 206), 1.5f);
            g.FillPath(fill, path);
            g.DrawPath(pen, path);
        }
        using var text = new SolidBrush(DarkCanvas ? Color.WhiteSmoke : ThemePalette.Text);
        using var font = UiFont("Segoe UI", 9.5f, FontStyle.Bold);
        g.DrawString(n.Text, font, text, n.X + 10, n.Y + 6);
    }

    private static void DrawNote(Graphics g, CanvasNote n)
    {
        using var font = UiFont("Segoe UI", 9f);
        var size = g.MeasureString(n.Text, font, 220);
        n.Width = Math.Max(60, size.Width + 16);
        n.Height = size.Height + 12;
        var r = new RectangleF(n.X, n.Y, n.Width, n.Height);
        using (var shadow = new SolidBrush(Color.FromArgb(30, 0, 0, 0))) g.FillRectangle(shadow, r.X + 2, r.Y + 2, r.Width, r.Height);
        using (var fill = new SolidBrush(Color.FromArgb(n.Color))) g.FillRectangle(fill, r);
        using (var pen = new Pen(Color.FromArgb(217, 119, 6))) g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
        g.DrawString(n.Text, font, Brushes.Black, new RectangleF(r.X + 8, r.Y + 6, 220, r.Height));
    }

    private void DrawDevice(Graphics g, Device d)
    {
        var rect = new RectangleF(d.PosX - DevW / 2, d.PosY - DevH / 2, DevW, DevH);
        if (d == Selected || d == _first)
        {
            using var glow = new SolidBrush(Color.FromArgb(70, ThemePalette.Accent));
            g.FillEllipse(glow, RectangleF.Inflate(rect, 10, 14));
        }
        Ui.DrawDevice(g, rect, d.Type, d.Powered);
        // Etiket zemini: kablo ve port etiketleri ad üstünden geçince okunur kalır
        var size = g.MeasureString(d.Hostname, LabelFont);
        var label = new RectangleF(d.PosX - size.Width / 2 - 3, rect.Bottom + 3, size.Width + 6, size.Height);
        using (var backdrop = new SolidBrush(Color.FromArgb(225, BackColor))) g.FillRectangle(backdrop, label);
        g.DrawString(d.Hostname, LabelFont, Ink, label, Centered);
    }
}
